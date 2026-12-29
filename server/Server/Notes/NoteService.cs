using Server.Accounts;
using Server.Files;
using Server.GitSync;
using Server.Live;
using Server.ShareLinks;
using Server.Shared;
using Server.Spaces;

namespace Server.Notes;

/// <summary>Problems in the text don't prevent the page from being saved.</summary>
public sealed record SavedNote(string Path, int Version, string Title, PageProblem[] Problems);

/// <summary>
/// Reads, saves, moves and deletes pages. A save needs the newest version as its base, so
/// that changes by other users aren't overwritten unnoticed.
/// </summary>
public sealed class NoteService(
    NoteRepository noteRepository,
    FileRepository fileRepository,
    SpaceRepository spaceRepository,
    GitConnectionRepository gitConnectionRepository,
    GitBranchRules gitBranchRules,
    ShareLinkRepository shareLinkRepository,
    SpaceAccess spaceAccess,
    Engine engine,
    NoteChangePublisher noteChangePublisher,
    Database database)
{
    public const int MaxTextLength = 2_000_000;

    private const int NoVersion = 0;
    private const int FirstVersion = 1;

    private const int DeletedVersion = 0;

    public async Task<List<NoteSummary>> GetNotesAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);

        return await noteRepository.GetNotesAsync(space.Id);
    }

    /// <summary>The folder is empty for the space itself.</summary>
    public async Task<FolderContent> GetFolderContentAsync(Caller caller, string slug, string folder)
    {
        var allNotes = await GetNotesAsync(caller, slug);
        var pathStart = folder == "" ? "" : folder + "/";
        var notes = allNotes.FindAll(note => note.Path.StartsWith(pathStart, StringComparison.Ordinal));
        if (folder != "" && notes.Count == 0)
        {
            throw new NotFoundException($"There is no folder {folder}.");
        }

        var pages = notes.FindAll(note => !note.Path[pathStart.Length..].Contains('/'));
        var subfolders = notes.Except(pages)
            .GroupBy(note => note.Path[..note.Path.IndexOf('/', pathStart.Length)])
            .Select(group => new Subfolder(group.Key, group.Count()))
            .OrderBy(subfolder => subfolder.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new FolderContent(subfolders, pages);
    }

    public async Task<Note> GetNoteAsync(Caller caller, string slug, string path)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
        var note = await noteRepository.FindNoteAsync(space.Id, path);

        return note ?? throw PathNotFound(path);
    }

    /// <summary>
    /// The text is based on <paramref name="baseVersion"/>, which is 0 for a new page. A save is refused when there
    /// is a newer version. <paramref name="reason"/> is shown in the history, and empty for an ordinary edit.
    /// </summary>
    public async Task<SavedNote> SaveNoteAsync(Caller caller, string slug, string path, string text, int baseVersion, string reason = "")
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        PagePath.CheckPage(path);
        await gitBranchRules.CheckCanChangeAsync(space, path);
        if (text.Length > MaxTextLength)
        {
            throw new InvalidRequestException("This page is too long. Split it into several.");
        }

        // Postgres can't store this character.
        text = text.Replace("\0", "");

        // Before the transaction, so that no locks are held while the engine runs.
        var page = await engine.ReadPageAsync(path, text);

        await using var transaction = await database.BeginTransactionAsync();
        await noteRepository.LockSpaceForSaveAsync(space.Id);
        var currentNote = await noteRepository.FindNoteForUpdateAsync(space.Id, path);
        CheckBaseVersion(path, currentNote, baseVersion);

        if (currentNote is not null && currentNote.Text == text)
        {
            return new SavedNote(path, currentNote.Version, currentNote.Title, page.Problems);
        }

        int newVersion;
        if (currentNote is null)
        {
            await AddNoteAsync(space.Id, path, text, page, caller, reason);
            newVersion = FirstVersion;
        }
        else
        {
            newVersion = await noteRepository.UpdateNoteAsync(currentNote.Id, path, text, page, NoteAuthor.FromCaller(caller), reason);
        }

        await noteChangePublisher.PublishAsync(new NoteChangedEvent(space.Id, path, newVersion, caller.UserId));
        await gitConnectionRepository.RequestCommitAsync(space.Id, [path]);
        await transaction.CommitAsync();

        return new SavedNote(path, newVersion, page.Title, page.Problems);
    }

    private static void CheckBaseVersion(string path, Note? currentNote, int baseVersion)
    {
        if (currentNote is null && baseVersion != NoVersion)
        {
            throw new ConflictException($"{path} was moved or deleted.");
        }

        if (currentNote is not null && currentNote.Version != baseVersion)
        {
            throw new ConflictException($"{path} has changed since version {baseVersion}. It is at version {currentNote.Version} now.");
        }
    }

    private async Task AddNoteAsync(Guid spaceId, string path, string text, PageInfo page, Caller savedBy, string reason)
    {
        try
        {
            await noteRepository.AddNoteAsync(Guid.CreateVersion7(), spaceId, path, text, page, NoteAuthor.FromCaller(savedBy), reason);
        }
        catch (DuplicateKeyException)
        {
            // Another request added it at the same time, or a path differs only in case.
            throw PathTaken(path);
        }
    }

    /// <summary>
    /// Moves or renames a page, or a folder with everything in it. Links to and from the
    /// moved pages and files are updated.
    /// </summary>
    public async Task MoveAsync(Caller caller, string slug, string from, string to)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        if (from == to)
        {
            return;
        }

        CheckMoveTarget(from, to);
        await gitBranchRules.CheckCanChangeAsync(space, from);
        await gitBranchRules.CheckCanChangeAsync(space, to);

        await using var transaction = await database.BeginTransactionAsync();
        await noteRepository.LockSpaceForMoveAsync(space.Id);
        var movedNotes = await GetNotesToMoveAsync(space.Id, from);
        await CheckMovesNoBranchOntoPagesAsync(space.Id, movedNotes, from, to);
        await MoveNotesAsync(caller, space.Id, movedNotes, from, to);
        await MoveConnectionsAsync(caller, space.Id, from, to);
        await shareLinkRepository.MoveLinksAsync(space.Id, from, to);
        await shareLinkRepository.DeleteLinksWithoutPagesAsync(space.Id);
        await transaction.CommitAsync();
    }

    /// <summary>Pages that are already at the new place of a protected branch would be committed to it.</summary>
    private async Task CheckMovesNoBranchOntoPagesAsync(Guid spaceId, List<Note> movedNotes, string from, string to)
    {
        var movedIds = movedNotes.Select(note => note.Id).ToHashSet();
        var movedConnections = await gitConnectionRepository.GetConnectionsInFolderAsync(spaceId, from);
        foreach (var connection in movedConnections.Where(connection => connection.IsMainReadOnly))
        {
            var newFolder = to + connection.Folder[from.Length..];
            var notesThere = await noteRepository.GetNotesAtPathForUpdateAsync(spaceId, newFolder);
            if (notesThere.Exists(note => !movedIds.Contains(note.Id)))
            {
                throw new InvalidRequestException($"The folder {newFolder} already has pages, and the git branch of {connection.Folder} is protected.");
            }
        }
    }

    /// <summary>A connected git folder moves together with its connection and all of its branches.</summary>
    private async Task MoveConnectionsAsync(Caller caller, Guid spaceId, string from, string to)
    {
        var movedConnections = await gitConnectionRepository.GetConnectionsInFolderAsync(spaceId, from);
        if (movedConnections.Count == 0)
        {
            return;
        }

        var allConnections = await gitConnectionRepository.GetConnectionsAsync(spaceId);
        var isIntoAnother = allConnections.Except(movedConnections)
            .Any(connection => to.StartsWith(connection.Folder + "/", StringComparison.OrdinalIgnoreCase));
        if (isIntoAnother)
        {
            throw new InvalidRequestException("A folder with a git repository can't move into one with another repository.");
        }

        await gitConnectionRepository.MoveConnectionsAsync(spaceId, from, to);
        foreach (var hiddenSpaceId in await spaceRepository.GetHiddenSpaceIdsAsync(spaceId))
        {
            var notesOfBranch = await noteRepository.GetNotesAtPathForUpdateAsync(hiddenSpaceId, from);
            await MoveNotesAsync(caller, hiddenSpaceId, notesOfBranch, from, to);
        }
    }

    private async Task MoveNotesAsync(Caller caller, Guid spaceId, List<Note> movedNotes, string from, string to)
    {
        var movedFiles = PagePath.IsPage(from) ? [] : await fileRepository.GetPathsInFolderAsync(spaceId, from);
        var newPaths = GetNewPaths(movedNotes, movedFiles, from, to);

        var linkingNotes = await noteRepository.GetNotesLinkingToForUpdateAsync(spaceId, [.. newPaths.Keys]);
        var readOnlyBranches = (await gitConnectionRepository.GetBranchesInSpaceAsync(spaceId)).FindAll(branch => branch.IsReadOnly);
        CheckMovesIntoNoBranch(newPaths.Values, readOnlyBranches);
        var isReadOnly = (Note note) => readOnlyBranches.Exists(branch => branch.FindPathInFolder(note.Path) is not null);
        linkingNotes.RemoveAll(note => isReadOnly(note));
        var affectedNotes = movedNotes.Concat(linkingNotes).DistinctBy(note => note.Id).ToList();
        var relinkedTexts = await RelinkAsync(affectedNotes.FindAll(note => !isReadOnly(note)), newPaths);

        foreach (var file in movedFiles)
        {
            await MoveFileAsync(spaceId, file, newPaths[file]);
        }

        foreach (var note in affectedNotes)
        {
            var newPath = newPaths.GetValueOrDefault(note.Path, note.Path);
            var newText = relinkedTexts.GetValueOrDefault(note.Path, note.Text);
            if (newPath == note.Path && newText == note.Text)
            {
                continue;
            }

            var reason = newPath == note.Path ? $"Links to {to} updated" : $"Moved from {note.Path}";
            await UpdateMovedNoteAsync(spaceId, note, newPath, newText, caller, reason);
        }

        var changedPaths = affectedNotes.Select(note => note.Path).Concat(newPaths.Values);
        await gitConnectionRepository.RequestCommitAsync(spaceId, changedPaths.ToArray());
    }

    /// <summary>A folder can move to the place of a connected one, and bring pages into it.</summary>
    private static void CheckMovesIntoNoBranch(IEnumerable<string> newPaths, List<GitBranch> readOnlyBranches)
    {
        var pathInBranch = newPaths.FirstOrDefault(path => readOnlyBranches.Exists(branch => branch.FindPathInFolder(path) is not null));
        if (pathInBranch is not null)
        {
            throw new InvalidRequestException($"{pathInBranch} would be in a folder that is read-only, because its git branch is protected.");
        }
    }

    private static void CheckMoveTarget(string from, string to)
    {
        if (PagePath.IsPage(from))
        {
            PagePath.CheckPage(to);
            return;
        }

        PagePath.CheckNames(to);
        var isIntoItself = to.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase);
        if (PagePath.IsPage(to) || isIntoItself)
        {
            throw new InvalidRequestException("A folder can't be moved there.");
        }
    }

    private async Task<List<Note>> GetNotesToMoveAsync(Guid spaceId, string from)
    {
        if (PagePath.IsPage(from))
        {
            var note = await noteRepository.FindNoteAsync(spaceId, from);
            if (note is null)
            {
                throw PathNotFound(from);
            }

            return [note];
        }

        var notes = await noteRepository.GetNotesAtPathForUpdateAsync(spaceId, from);
        if (notes.Count == 0)
        {
            throw PathNotFound(from);
        }

        return notes;
    }

    /// <summary>The new path of every moved page and file, by its old path.</summary>
    private static Dictionary<string, string> GetNewPaths(List<Note> notes, List<string> files, string from, string to)
    {
        var newPaths = new Dictionary<string, string>();

        foreach (var note in notes)
        {
            var newPath = GetNewPath(note.Path, from, to);
            PagePath.CheckPage(newPath);
            newPaths[note.Path] = newPath;
        }

        foreach (var file in files)
        {
            var newPath = GetNewPath(file, from, to);
            PagePath.CheckNames(newPath);
            newPaths[file] = newPath;
        }

        return newPaths;
    }

    /// <summary>Replaces <paramref name="from"/> at the beginning of the path.</summary>
    private static string GetNewPath(string path, string from, string to)
    {
        return to + path[from.Length..];
    }

    /// <summary>The texts whose links changed, by the old paths of the notes.</summary>
    private async Task<Dictionary<string, string>> RelinkAsync(List<Note> notes, Dictionary<string, string> newPaths)
    {
        var pages = notes.Select(note => new PageText(note.Path, note.Text));
        var relinkedPages = await engine.RelinkAsync(newPaths, pages);

        return relinkedPages.ToDictionary(page => page.Path, page => page.Text);
    }

    private async Task MoveFileAsync(Guid spaceId, string oldPath, string newPath)
    {
        try
        {
            await fileRepository.SetPathAsync(spaceId, oldPath, newPath);
        }
        catch (DuplicateKeyException)
        {
            throw PathTaken(newPath);
        }
    }

    private async Task UpdateMovedNoteAsync(Guid spaceId, Note note, string newPath, string newText, Caller caller, string reason)
    {
        var page = await engine.ReadPageAsync(newPath, newText);

        int newVersion;
        try
        {
            newVersion = await noteRepository.UpdateNoteAsync(note.Id, newPath, newText, page, NoteAuthor.FromCaller(caller), reason);
        }
        catch (DuplicateKeyException)
        {
            throw PathTaken(newPath);
        }

        await noteChangePublisher.PublishAsync(new NoteChangedEvent(spaceId, newPath, newVersion, caller.UserId));
    }

    // ---- trash ----

    public async Task DeleteAsync(Caller caller, string slug, string path)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        await gitBranchRules.CheckCanChangeAsync(space, path);
        var connections = await gitConnectionRepository.GetConnectionsInFolderAsync(space.Id, path);
        if (connections.Count > 0)
        {
            throw new InvalidRequestException(
                $"The folder {connections[0].Folder} is connected to a git repository. An owner can disconnect it in the space settings.");
        }

        await using var transaction = await database.BeginTransactionAsync();
        var notes = await noteRepository.GetNotesAtPathForUpdateAsync(space.Id, path);
        if (notes.Count == 0)
        {
            throw PathNotFound(path);
        }

        var ids = notes.Select(note => note.Id).ToArray();
        await noteRepository.MoveToTrashAsync(ids, caller.UserId);
        await shareLinkRepository.DeleteLinksWithoutPagesAsync(space.Id);
        foreach (var note in notes)
        {
            await noteChangePublisher.PublishAsync(new NoteChangedEvent(space.Id, note.Path, DeletedVersion, caller.UserId));
        }

        await gitConnectionRepository.RequestCommitAsync(space.Id, notes.Select(note => note.Path).ToArray());
        await transaction.CommitAsync();
    }

    public async Task<List<DeletedNote>> GetDeletedNotesAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);

        return await noteRepository.GetDeletedNotesAsync(space.Id);
    }

    /// <summary>Returns the path of the restored page.</summary>
    public async Task<string> RestoreNoteAsync(Caller caller, string slug, Guid id)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);

        await using var transaction = await database.BeginTransactionAsync();
        RestoredNote? note;
        try
        {
            note = await noteRepository.RestoreNoteAsync(space.Id, id);
        }
        catch (DuplicateKeyException)
        {
            throw PathTaken("its old place");
        }

        if (note is null)
        {
            throw new NotFoundException("This page isn't in the trash.");
        }

        await gitBranchRules.CheckCanChangeAsync(space, note.Path);
        await noteChangePublisher.PublishAsync(new NoteChangedEvent(space.Id, note.Path, note.Version, caller.UserId));
        await gitConnectionRepository.RequestCommitAsync(space.Id, [note.Path]);
        await transaction.CommitAsync();

        return note.Path;
    }

    // ---- history ----

    public async Task<List<NoteVersion>> GetVersionsAsync(Caller caller, string slug, string path)
    {
        var note = await GetNoteAsync(caller, slug, path);

        return await noteRepository.GetVersionsAsync(note.Id);
    }

    public async Task<string> GetVersionTextAsync(Caller caller, string slug, string path, int version)
    {
        var note = await GetNoteAsync(caller, slug, path);
        var text = await noteRepository.FindVersionTextAsync(note.Id, version);

        return text ?? throw new NotFoundException($"{path} has no version {version}.");
    }

    private static NotFoundException PathNotFound(string path)
    {
        return new NotFoundException($"There is nothing at {path}.");
    }

    private static ConflictException PathTaken(string path)
    {
        return new ConflictException($"There is already something at {path}.");
    }
}
