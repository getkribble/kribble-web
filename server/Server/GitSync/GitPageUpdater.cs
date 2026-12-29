using Server.Live;
using Server.Notes;
using Server.Shared;
using Server.ShareLinks;

namespace Server.GitSync;

/// <summary>
/// ChangedPages are new in git, or have another text there. Renames has the old path of each renamed
/// page by its new one, and Commits the last commit of each file by its path in the repository.
/// </summary>
public sealed record RepositoryChanges(
    RepositoryTree Tree, List<RepositoryPage> ChangedPages, Dictionary<string, string> Renames, Dictionary<string, GitCommitInfo> Commits);

/// <summary>
/// Updates the pages of a space after a fetch. Unchanged pages get the text of git, and pages with uncommitted
/// changes are merged. If the merge fails, the page keeps its text until a user resolves the conflict.
/// </summary>
public sealed class GitPageUpdater(
    GitConnectionRepository gitConnectionRepository,
    NoteRepository noteRepository,
    ShareLinkRepository shareLinkRepository,
    NoteChangePublisher noteChangePublisher,
    Engine engine)
{
    /// <summary>The <see cref="NoteChangedEvent.Version"/> of a deleted page.</summary>
    private const int DeletedVersion = 0;

    /// <summary>
    /// Must be called in a transaction that has the lock of the space. Returns the pages
    /// that couldn't be placed at their path in git.
    /// </summary>
    public async Task<List<SkippedFile>> UpdatePagesAsync(GitBranch branch, RepositoryChanges changes)
    {
        var syncedFiles = await gitConnectionRepository.GetSyncedFilesAsync(branch.Id);
        var syncedPages = syncedFiles.Where(file => file.IsPage).ToDictionary(file => file.Path);
        var noteIds = syncedPages.Values.Where(page => page.NoteId is not null).Select(page => page.NoteId!.Value).ToArray();
        var notes = (await noteRepository.GetNotesByIdAsync(noteIds))
            .Where(note => branch.FindPathInFolder(note.Path) is not null)
            .ToDictionary(note => note.Id);
        var sources = await FindRenamedPagesAsync(branch, changes, syncedPages, notes);

        // Deletions come first, because other pages may need their paths.
        var renamedPages = sources.Values.Select(page => page.Path).ToHashSet();
        foreach (var syncedPage in syncedPages.Values)
        {
            var isGone = !changes.Tree.Pages.ContainsKey(syncedPage.Path) && !renamedPages.Contains(syncedPage.Path);
            if (isGone)
            {
                await DeletePageAsync(branch, syncedPage, FindNote(syncedPage, notes));
            }
        }

        var skippedFiles = new List<SkippedFile>();
        var movedPaths = new Dictionary<string, string>();
        foreach (var page in changes.ChangedPages)
        {
            var syncedPage = syncedPages.GetValueOrDefault(page.Path) ?? sources.GetValueOrDefault(page.Path);
            var commit = changes.Commits.GetValueOrDefault(branch.GetRepositoryPath(page.Path));
            var update = new PageUpdate(branch, page, syncedPage, commit);
            var oldNote = syncedPage is null ? null : FindNote(syncedPage, notes);
            var wasUpdated = await UpdatePageAsync(update, oldNote, notes);
            if (!wasUpdated)
            {
                skippedFiles.Add(new SkippedFile(page.Path, "The space already has another page with this name. Rename it, then fetch again."));
                continue;
            }

            if (syncedPage is not null && syncedPage.Path != page.Path)
            {
                await gitConnectionRepository.DeleteSyncedFilesAsync(branch.Id, [syncedPage.Path]);
                movedPaths[branch.GetSpacePath(syncedPage.Path)] = branch.GetSpacePath(page.Path);
            }
        }

        await RelinkOtherPagesAsync(branch, movedPaths);
        await shareLinkRepository.MoveLinksToPagesAsync(branch.SpaceId, movedPaths);
        await shareLinkRepository.DeleteLinksWithoutPagesAsync(branch.SpaceId);

        return skippedFiles;
    }

    private static Note? FindNote(SyncedFile syncedPage, Dictionary<Guid, Note> notes)
    {
        return syncedPage.NoteId is null ? null : notes.GetValueOrDefault(syncedPage.NoteId.Value);
    }

    /// <summary>
    /// The previous synced page of each renamed page, by the new path. The page may already have been
    /// moved in the same way in the space. If another page is at the new path, the page counts as new.
    /// </summary>
    private async Task<Dictionary<string, SyncedFile>> FindRenamedPagesAsync(
        GitBranch branch, RepositoryChanges changes, Dictionary<string, SyncedFile> syncedPages, Dictionary<Guid, Note> notes)
    {
        // Each of them can become only one page.
        var goneSyncedPages = syncedPages.Values.Where(page => !changes.Tree.Pages.ContainsKey(page.Path)).ToDictionary(page => page.Path);
        var newPages = changes.ChangedPages.Where(page => !syncedPages.ContainsKey(page.Path)).ToList();
        var sources = new Dictionary<string, SyncedFile>();

        foreach (var page in newPages)
        {
            var source = goneSyncedPages.Values.FirstOrDefault(gone => FindNote(gone, notes)?.Path == branch.GetSpacePath(page.Path));
            if (source is not null)
            {
                sources[page.Path] = source;
                goneSyncedPages.Remove(source.Path);
            }
        }

        foreach (var page in newPages.Where(page => !sources.ContainsKey(page.Path)))
        {
            var oldPath = changes.Renames.GetValueOrDefault(page.Path);
            if (oldPath is null || !goneSyncedPages.TryGetValue(oldPath, out var source))
            {
                continue;
            }

            var noteAtPath = await noteRepository.FindNoteIgnoringCaseAsync(branch.SpaceId, branch.GetSpacePath(page.Path));
            var isFree = noteAtPath is null || noteAtPath.Id == source.NoteId;
            if (isFree)
            {
                sources[page.Path] = source;
                goneSyncedPages.Remove(source.Path);
            }
        }

        return sources;
    }

    /// <summary>
    /// Moves a page that was deleted in git to the trash. A page with uncommitted changes
    /// stays, and counts as a new page.
    /// </summary>
    private async Task DeletePageAsync(GitBranch branch, SyncedFile syncedPage, Note? note)
    {
        await gitConnectionRepository.DeleteSyncedFilesAsync(branch.Id, [syncedPage.Path]);
        if (note is null || note.Text != await GetCommittedTextAsync(syncedPage))
        {
            return;
        }

        await noteRepository.MoveToTrashAsync([note.Id], deletedBy: null);
        await PublishAsync(branch, note.Path, DeletedVersion);
    }

    /// <summary>The text of a page in the last synced commit. Empty when git didn't have the page.</summary>
    public async Task<string> GetCommittedTextAsync(SyncedFile syncedPage)
    {
        if (syncedPage.NoteId is null)
        {
            return "";
        }

        return await noteRepository.FindVersionTextAsync(syncedPage.NoteId.Value, syncedPage.NoteVersion) ?? "";
    }

    /// <summary>SyncedPage is the previous state of the page, or null for a new one.</summary>
    private sealed record PageUpdate(GitBranch Branch, RepositoryPage Page, SyncedFile? SyncedPage, GitCommitInfo? Commit)
    {
        public string SpacePath => Branch.GetSpacePath(Page.Path);

        /// <summary>The commit is unknown when it is older than the clone.</summary>
        public NoteAuthor Author => Commit is null ? NoteAuthor.Git : new NoteAuthor(UserId: null, GitAuthor: Commit.Author);

        public string Reason => Commit?.Subject ?? "";
    }

    /// <summary>Returns false when another page is at the path.</summary>
    private async Task<bool> UpdatePageAsync(PageUpdate update, Note? oldNote, Dictionary<Guid, Note> syncedNotes)
    {
        if (oldNote is not null)
        {
            await UpdateNoteAsync(update, oldNote);

            return true;
        }

        var noteAtPath = await noteRepository.FindNoteIgnoringCaseAsync(update.Branch.SpaceId, update.SpacePath);
        if (noteAtPath is null)
        {
            await AddPageAsync(update);

            return true;
        }

        var isOtherPage = syncedNotes.ContainsKey(noteAtPath.Id) || noteAtPath.Path != update.SpacePath;
        if (isOtherPage)
        {
            return false;
        }

        // A page with the same name was added in the space, and isn't in git yet.
        await UpdateNoteAsync(update, noteAtPath);

        return true;
    }

    /// <summary>Adds a page, or restores it from the trash with its comments.</summary>
    private async Task AddPageAsync(PageUpdate update)
    {
        var (branch, page, syncedPage, _) = update;
        if (syncedPage is not null && syncedPage.BlobHash == page.BlobHash)
        {
            // Renamed in git, and deleted in the space. It stays deleted.
            await gitConnectionRepository.SaveSyncedFileAsync(branch.Id, syncedPage with { Path = page.Path });

            return;
        }

        var isInTrash = syncedPage?.NoteId is not null && await noteRepository.IsInTrashAsync(syncedPage.NoteId.Value);
        var deletedNoteId = isInTrash ? syncedPage!.NoteId : await noteRepository.FindDeletedNoteIdAsync(branch.SpaceId, update.SpacePath);
        if (deletedNoteId is null)
        {
            var noteId = Guid.CreateVersion7();
            await noteRepository.AddNoteAsync(
                noteId, branch.SpaceId, update.SpacePath, page.Text, page.Info, update.Author, update.Reason);
            await PublishAsync(branch, update.SpacePath, version: 1);
            await SaveAsSyncedAsync(update, noteId, version: 1);
        }
        else
        {
            await noteRepository.RestoreNoteAtAsync(deletedNoteId.Value, update.SpacePath);
            var version = await SaveNoteAsync(update, deletedNoteId.Value, update.SpacePath, page.Text, update.Reason);
            await SaveAsSyncedAsync(update, deletedNoteId.Value, version);
        }
    }

    private async Task UpdateNoteAsync(PageUpdate update, Note note)
    {
        var (branch, page, syncedPage, _) = update;
        var wasMovedHere = syncedPage is not null && note.Path != branch.GetSpacePath(syncedPage.Path);
        var newPath = wasMovedHere ? note.Path : update.SpacePath;
        if (note.Text == page.Text && note.Path == newPath)
        {
            await SaveAsSyncedAsync(update, note.Id, note.Version);

            return;
        }

        var committedText = syncedPage is null ? "" : await GetCommittedTextAsync(syncedPage);
        var hasNoChanges = note.Text == page.Text || (syncedPage is not null && note.Text == committedText);
        var mergedText = hasNoChanges ? page.Text : await engine.MergeAsync(committedText, note.Text, page.Text);
        if (mergedText is null)
        {
            if (note.Path != newPath)
            {
                await SaveNoteAsync(update, note.Id, newPath, note.Text, update.Reason);
            }

            var conflict = new SyncedFile(
                page.Path, syncedPage?.BlobHash ?? "", note.Id, syncedPage?.NoteVersion ?? 0, ConflictingBlobHash: page.BlobHash);
            await gitConnectionRepository.SaveSyncedFileAsync(branch.Id, conflict);

            return;
        }

        // The text of git is saved as its own version even when it is merged. The next merge starts from it.
        var lastAuthorHere = await noteRepository.GetLastAuthorAsync(note.Id);
        var version = await SaveNoteAsync(update, note.Id, newPath, page.Text, update.Reason);
        if (mergedText != page.Text)
        {
            var mergedInfo = await engine.ReadPageAsync(newPath, mergedText);
            var mergedVersion = await noteRepository.UpdateNoteAsync(
                note.Id, newPath, mergedText, mergedInfo, lastAuthorHere, "Merged with the version in git");
            await PublishAsync(branch, newPath, mergedVersion);
        }

        await SaveAsSyncedAsync(update, note.Id, version);
    }

    private async Task<int> SaveNoteAsync(PageUpdate update, Guid noteId, string path, string text, string reason)
    {
        var isAsInGit = path == update.SpacePath && text == update.Page.Text;
        var info = isAsInGit ? update.Page.Info : await engine.ReadPageAsync(path, text);
        var version = await noteRepository.UpdateNoteAsync(noteId, path, text, info, update.Author, reason);
        await PublishAsync(update.Branch, path, version);

        return version;
    }

    private Task SaveAsSyncedAsync(PageUpdate update, Guid noteId, int version)
    {
        return gitConnectionRepository.SaveSyncedFileAsync(
            update.Branch.Id, new SyncedFile(update.Page.Path, update.Page.BlobHash, noteId, version));
    }

    /// <summary>
    /// Updates links to renamed pages in the pages outside the repository. Pages in the repository are updated in git.
    /// </summary>
    private async Task RelinkOtherPagesAsync(GitBranch branch, Dictionary<string, string> movedPaths)
    {
        if (movedPaths.Count == 0)
        {
            return;
        }

        var linkingNotes = await noteRepository.GetNotesLinkingToForUpdateAsync(branch.SpaceId, [.. movedPaths.Keys]);
        var notesByPath = linkingNotes.Where(note => branch.FindPathInFolder(note.Path) is null).ToDictionary(note => note.Path);
        var pages = notesByPath.Values.Select(note => new PageText(note.Path, note.Text));
        foreach (var page in await engine.RelinkAsync(movedPaths, pages))
        {
            var info = await engine.ReadPageAsync(page.Path, page.Text);
            var version = await noteRepository.UpdateNoteAsync(
                notesByPath[page.Path].Id, page.Path, page.Text, info, NoteAuthor.Git, $"Links to {branch.Folder} updated");
            await PublishAsync(branch, page.Path, version);
        }
    }

    private Task PublishAsync(GitBranch branch, string path, int version)
    {
        return noteChangePublisher.PublishAsync(new NoteChangedEvent(branch.SpaceId, path, version, By: Guid.Empty));
    }
}
