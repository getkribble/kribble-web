using Server.Shared;

namespace Server.GitSync;

/// <summary>TokenName is set when an access token saved for the user.</summary>
public sealed record SaveAuthor(string Name, string Email, string? TokenName)
{
    /// <summary>For changes by a deleted account.</summary>
    public static readonly SaveAuthor Unknown = new(Product.Current.Name, Email: "", TokenName: null);

    public static SaveAuthor Create(string? name, string? email, string? tokenName)
    {
        return name is null ? Unknown : new SaveAuthor(name, email ?? "", tokenName);
    }
}

/// <summary>
/// What one save did to one page. Path is relative to the connected folder, or null when
/// the page was deleted or moved out of it.
/// </summary>
public sealed record PageSave(UncommittedPage Page, int Version, string? Path, string Text, string[] Links, SaveAuthor Author, DateTime SavedAt);

public static class PageSaves
{
    /// <summary>
    /// Saves with shorter pauses count as one action, such as reordering pages or importing a folder.
    /// </summary>
    private static readonly TimeSpan MaxPauseInCommit = TimeSpan.FromSeconds(2);

    public static List<PageSave> Create(GitBranch branch, List<UncommittedPage> pages, List<UncommittedVersion> versions)
    {
        var versionsByNote = versions.ToLookup(version => (Guid?)version.NoteId);
        var saves = new List<PageSave>();
        foreach (var page in pages)
        {
            var versionsOfPage = versionsByNote[page.NoteId];
            saves.AddRange(page.NotePath is null
                ? CreateForGonePage(branch, page, versionsOfPage)
                : versionsOfPage.Select(version => CreateSave(branch, page, version)));
        }

        return saves.OrderBy(save => save.SavedAt).ToList();
    }

    private static PageSave CreateSave(GitBranch branch, UncommittedPage page, UncommittedVersion version)
    {
        // An old version has another path when the whole connected folder was moved since.
        var path = branch.FindPathInFolder(version.Path) ?? branch.FindPathInFolder(page.NotePath ?? version.Path);
        var author = SaveAuthor.Create(version.AuthorName, version.AuthorEmail, version.TokenName);

        return new PageSave(page, version.Version, path, version.Text, version.Links, author, version.CreatedAt);
    }

    /// <summary>
    /// The versions up to the page's removal from the folder. Later versions must not get into the repository.
    /// </summary>
    private static IEnumerable<PageSave> CreateForGonePage(GitBranch branch, UncommittedPage page, IEnumerable<UncommittedVersion> versions)
    {
        foreach (var version in versions)
        {
            var save = CreateSave(branch, page, version);

            yield return save;
            if (save.Path is null)
            {
                yield break;
            }
        }

        var deletedBy = SaveAuthor.Create(page.DeletedByName, page.DeletedByEmail, tokenName: null);

        yield return new PageSave(page, Version: 0, Path: null, Text: "", Links: [], deletedBy, page.DeletedAt ?? DateTime.UtcNow);
    }

    /// <summary>The saves for each commit. If a page was saved twice in one, only the last save counts.</summary>
    public static List<List<PageSave>> GroupByCommit(List<PageSave> saves)
    {
        var groups = new List<List<PageSave>>();
        foreach (var save in saves)
        {
            var lastSave = groups.LastOrDefault()?.Last();
            var belongsToLast = lastSave is not null && lastSave.Author == save.Author && save.SavedAt - lastSave.SavedAt <= MaxPauseInCommit;
            if (!belongsToLast)
            {
                groups.Add([]);
            }

            groups[^1].Add(save);
        }

        return groups.ConvertAll(group => group.GroupBy(save => save.Page).Select(savesOfPage => savesOfPage.Last()).ToList());
    }
}
