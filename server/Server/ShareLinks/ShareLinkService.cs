using Server.Accounts;
using Server.Files;
using Server.Notes;
using Server.Shared;
using Server.Spaces;

namespace Server.ShareLinks;

/// <summary>IsWorking is false when the author can no longer write in the space.</summary>
public sealed record ShareLinkOverview(
    Guid Id, string Path, string Secret, string Author, DateTime CreatedAt, DateTime? ExpiresAt, bool IsWorking);

/// <summary>
/// What a link shows. Path is empty for a whole space, and Name is that of the space, folder or page.
/// The paths are those of <see cref="SharedPaths"/>.
/// </summary>
public sealed record SharedContent(string Path, string Name, List<NoteSummary> Notes);

public sealed record SharedNote(string Path, string Text, string Title, DateTime UpdatedAt);

/// <summary>
/// Links that show a page, a folder or a space to anyone who has them. Users who can write in a space can manage
/// its links, but no access tokens can. A link stops working when its author can no longer write in the space.
/// </summary>
public sealed class ShareLinkService(
    ShareLinkRepository shareLinkRepository,
    SpaceRepository spaceRepository,
    SpaceAccess spaceAccess,
    NoteRepository noteRepository,
    FileRepository fileRepository,
    AuditLog auditLog)
{
    private const int MaxHours = 10 * 366 * 24;

    // ---- managing links ----

    public async Task<List<ShareLinkOverview>> GetLinksAsync(Caller caller, string slug)
    {
        var space = await RequireWriterAsync(caller, slug);
        var overviews = new List<ShareLinkOverview>();
        foreach (var link in await shareLinkRepository.GetLinksAsync(space.Id))
        {
            var isWorking = await FindSharedSpaceAsync(link) is not null;
            overviews.Add(CreateOverview(link, isWorking));
        }

        return overviews;
    }

    /// <summary>The path is that of a page or folder, or empty for the whole space. Without <paramref name="hours"/> the link never expires.</summary>
    public async Task<ShareLinkOverview> AddLinkAsync(Caller caller, string slug, string path, int? hours)
    {
        var space = await RequireWriterAsync(caller, slug);
        if (space.ParentId is not null)
        {
            throw new InvalidRequestException("A git branch can't be shared. Share the page from the main branch.");
        }

        if (hours is < 1 or > MaxHours)
        {
            throw new InvalidRequestException("A link must expire after 1 hour to 10 years.");
        }

        var notes = await noteRepository.GetNotesAsync(space.Id);
        if (path != "" && !notes.Exists(note => IsShared(path, note.Path)))
        {
            throw new NotFoundException($"There is no page or folder at {path}.");
        }

        var now = DateTime.UtcNow;
        DateTime? expiresAt = hours is null ? null : now.AddHours(hours.Value);
        var link = new ShareLink(Guid.CreateVersion7(), space.Id, path, Secrets.Create(), caller.UserId, caller.Name, IsAuthorDisabled: false, now, expiresAt);
        await shareLinkRepository.AddLinkAsync(link);
        auditLog.Write(caller, $"shared {DescribePlace(slug, path)} with a link {(expiresAt is null ? "that never expires" : $"until {expiresAt:u}")}");

        return CreateOverview(link, isWorking: true);
    }

    public async Task DeleteLinkAsync(Caller caller, string slug, Guid id)
    {
        var space = await RequireWriterAsync(caller, slug);
        await shareLinkRepository.DeleteLinkAsync(space.Id, id);
        auditLog.Write(caller, $"removed a share link of the space {slug}");
    }

    private Task<Space> RequireWriterAsync(Caller caller, string slug)
    {
        caller.RequirePerson();

        return spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
    }

    private static string DescribePlace(string slug, string path)
    {
        return path == "" ? $"the space {slug}" : $"{path} in the space {slug}";
    }

    private static ShareLinkOverview CreateOverview(ShareLink link, bool isWorking)
    {
        return new ShareLinkOverview(link.Id, link.Path, link.Secret, link.Author, link.CreatedAt, link.ExpiresAt, isWorking);
    }

    // ---- for visitors ----

    public async Task<SharedContent> GetContentAsync(string secret)
    {
        var (link, space) = await RequireWorkingLinkAsync(secret);
        var paths = new SharedPaths(link.Path);
        var notes = (await noteRepository.GetNotesAsync(link.SpaceId)).FindAll(note => IsShared(link.Path, note.Path));
        var name = link.Path == "" ? space.Name : Path.GetFileName(link.Path);

        return new SharedContent(paths.Hide(link.Path), name, notes.ConvertAll(note => note with { Path = paths.Hide(note.Path) }));
    }

    public async Task<SharedNote> GetNoteAsync(string secret, string path)
    {
        var (link, _) = await RequireWorkingLinkAsync(secret);
        var paths = new SharedPaths(link.Path);
        var realPath = paths.Reveal(path);
        var note = IsShared(link.Path, realPath) ? await noteRepository.FindNoteAsync(link.SpaceId, realPath) : null;
        if (note is null)
        {
            throw new NotFoundException("This page isn't shared.");
        }

        return new SharedNote(paths.Hide(note.Path), note.Text, note.Title, note.UpdatedAt);
    }

    /// <summary>A file in the shared folder, or one that a shared page links to.</summary>
    public async Task<StoredFile> GetFileAsync(string secret, string path)
    {
        var (link, _) = await RequireWorkingLinkAsync(secret);
        var realPath = new SharedPaths(link.Path).Reveal(path);
        var file = await fileRepository.FindFileUsedAtAsync(link.SpaceId, realPath, usedAt: link.Path);

        return file ?? throw new NotFoundException("This file isn't shared.");
    }

    private async Task<(ShareLink Link, Space Space)> RequireWorkingLinkAsync(string secret)
    {
        var link = await shareLinkRepository.FindLinkAsync(secret);
        var space = link is null ? null : await FindSharedSpaceAsync(link);

        return link is not null && space is not null
            ? (link, space)
            : throw new NotFoundException("This link has expired or was removed.");
    }

    /// <summary>Null when the author can no longer write in the space.</summary>
    private async Task<Space?> FindSharedSpaceAsync(ShareLink link)
    {
        var space = await spaceRepository.FindSpaceAsync(link.SpaceId, link.CreatedBy);
        var canAuthorWrite = !link.IsAuthorDisabled && space?.Role >= Role.Writer;

        return canAuthorWrite ? space : null;
    }

    private static bool IsShared(string sharedPath, string notePath)
    {
        return sharedPath == "" || notePath == sharedPath || notePath.StartsWith(sharedPath + "/", StringComparison.Ordinal);
    }
}
