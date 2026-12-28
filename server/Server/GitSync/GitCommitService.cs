using System.Text;
using Server.Files;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// Commits and pushes the pages that were saved in a branch. Runs in the background and compares pages with the last
/// commit, so a restart or an unavailable git host loses nothing. Every save becomes its own commit with its author.
/// </summary>
public sealed class GitCommitService(
    GitConnectionRepository gitConnectionRepository,
    UncommittedPageRepository uncommittedPageRepository,
    FileRepository fileRepository,
    FileStore fileStore,
    GitHosts gitHosts,
    Database database)
{
    /// <summary>
    /// The caller must hold the lock of the repository. Returns false, without any
    /// changes, when the branch has new commits and must be fetched first.
    /// </summary>
    public async Task<bool> TryCommitAsync(GitBranch branch)
    {
        var pages = await uncommittedPageRepository.GetPagesAsync(branch);
        if (pages.Count == 0)
        {
            await gitConnectionRepository.FinishCommitAsync(branch, branch.CommitHash, error: "");

            return true;
        }

        if (branch.IsReadOnly)
        {
            var error = $"{pages.Count} pages have changes that can't be committed, because the branch is protected.";
            await gitConnectionRepository.FinishCommitAsync(branch, branch.CommitHash, error);

            return true;
        }

        var clone = await gitHosts.OpenCloneAsync(branch.Address, branch.Team);
        if (!await clone.HasCommitAsync(branch.CommitHash))
        {
            return false;
        }

        var work = await CollectWorkAsync(branch, clone, pages);
        var commit = await CreateCommitsAsync(branch, clone, work);
        if (commit != branch.CommitHash)
        {
            try
            {
                await clone.PushAsync(commit, branch.Name);
            }
            catch (PushRejectedException)
            {
                return false;
            }
        }

        await SaveAsCommittedAsync(branch, clone, commit, work);

        return true;
    }

    // ---- uncommitted changes ----

    /// <summary>
    /// NewFiles are used by the pages and missing in git, by their path in the connected folder. MovedFiles are paths
    /// in git that the space no longer has. Error describes what users have to do for pages that can't be committed.
    /// </summary>
    private sealed record CommitWork(
        List<PageSave> Saves, Dictionary<string, StoredFile> NewFiles, List<string> MovedFiles, string Error);

    private async Task<CommitWork> CollectWorkAsync(GitBranch branch, GitClone clone, List<UncommittedPage> pages)
    {
        var syncedFiles = await gitConnectionRepository.GetSyncedFilesAsync(branch.Id);
        var filesHere = (await fileRepository.GetFilesAsync(branch.SpaceId)).ToDictionary(file => file.Path);

        var mergedPages = pages.FindAll(page => !page.HasConflict);
        var noteIds = mergedPages.Select(page => page.NoteId).OfType<Guid>().ToArray();
        var versions = await uncommittedPageRepository.GetVersionsAsync(branch.Id, noteIds);
        var saves = PageSaves.Create(branch, mergedPages, versions);
        var newFiles = GetNewFiles(branch, saves, filesHere, syncedFiles);

        var unknownPaths = await GetUnknownPathsAsync(branch, clone, syncedFiles, pages);
        var blockedPages = new Dictionary<UncommittedPage, string>();
        foreach (var save in saves)
        {
            var blockedPath = GetPathsInGit(branch, save, newFiles).Append(save.Page.SyncedPath).FirstOrDefault(path => path is not null && unknownPaths.Contains(path));
            if (blockedPath is not null)
            {
                blockedPages.TryAdd(save.Page, blockedPath);
            }
        }

        saves.RemoveAll(save => blockedPages.ContainsKey(save.Page));

        // Pages that can't be committed yet may still need them at the old path.
        var hasWaitingPages = blockedPages.Count > 0 || mergedPages.Count < pages.Count;
        var movedFiles = hasWaitingPages
            ? []
            : syncedFiles.Where(file => !file.IsPage && !filesHere.ContainsKey(branch.GetSpacePath(file.Path))).Select(file => file.Path).ToList();

        var error = blockedPages.Count == 0 ? "" : DescribeBlockedPage(blockedPages.First());

        return new CommitWork(saves, GetNewFiles(branch, saves, filesHere, syncedFiles), movedFiles, error);
    }

    private static string DescribeBlockedPage(KeyValuePair<UncommittedPage, string> blockedPage)
    {
        var (page, path) = blockedPage;

        return page.SyncedPath == path
            ? $"The repository has a newer {path} that can't be read. Correct it there."
            : $"The repository already has another file called {path}. Rename the page.";
    }

    /// <summary>The files that these saves link to and that are missing in git, such as pasted pictures.</summary>
    private static Dictionary<string, StoredFile> GetNewFiles(
        GitBranch branch, List<PageSave> saves, Dictionary<string, StoredFile> filesHere, List<SyncedFile> syncedFiles)
    {
        var syncedHashes = syncedFiles.ToDictionary(file => file.Path, file => file.FileHash);
        var newFiles = new Dictionary<string, StoredFile>();
        foreach (var link in saves.SelectMany(save => save.Links).Distinct())
        {
            var path = branch.FindPathInFolder(link);
            if (path is not null && filesHere.TryGetValue(link, out var file) && syncedHashes.GetValueOrDefault(path) != file.Hash)
            {
                newFiles[path] = file;
            }
        }

        return newFiles;
    }

    /// <summary>Files in git that were skipped or are in conflict. A commit must not replace them.</summary>
    private static async Task<HashSet<string>> GetUnknownPathsAsync(
        GitBranch branch, GitClone clone, List<SyncedFile> syncedFiles, List<UncommittedPage> pages)
    {
        var filesInGit = await clone.GetFilesAsync(branch.CommitHash, branch.RepositoryFolder);
        var syncedHashes = syncedFiles.ToDictionary(file => file.Path, file => file.BlobHash);
        var unknownPaths = filesInGit.Where(file => syncedHashes.GetValueOrDefault(file.Path) != file.BlobHash).Select(file => file.Path);
        var conflictingPaths = pages.Where(page => page.HasConflict).Select(page => page.SyncedPath!);

        return unknownPaths.Concat(conflictingPaths).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The paths of the page and its new files, in the connected folder.</summary>
    private static IEnumerable<string> GetPathsInGit(GitBranch branch, PageSave save, Dictionary<string, StoredFile> newFiles)
    {
        if (save.Path is null)
        {
            return [];
        }

        return save.Links.Select(branch.FindPathInFolder).OfType<string>().Where(newFiles.ContainsKey).Prepend(save.Path);
    }

    // ---- commits ----

    private sealed record PageInGit(string Path, byte[] Content);

    private enum ChangeKind
    {
        Add,
        Update,
        Move,
        Delete,
    }

    /// <summary>
    /// What a commit does to one page. OldPath is null for a new page, and NewPath for a deleted one.
    /// </summary>
    private sealed record PageChange(ChangeKind Kind, UncommittedPage Page, string? OldPath, string? NewPath, byte[] Content);

    private async Task<string> CreateCommitsAsync(GitBranch branch, GitClone clone, CommitWork work)
    {
        var pagesInGit = await ReadPagesInGitAsync(clone, work.Saves);
        var newFiles = new Dictionary<string, StoredFile>(work.NewFiles);
        var commit = branch.CommitHash;
        var groups = PageSaves.GroupByCommit(work.Saves);

        foreach (var saves in groups)
        {
            var pageChanges = ChangePages(saves, pagesInGit);
            var movedFiles = saves == groups[^1] ? work.MovedFiles : [];
            var fileChanges = CreatePageFileChanges(branch, pageChanges, pagesInGit);
            fileChanges.AddRange(movedFiles.Select(path => new GitFileChange(branch.GetRepositoryPath(path), Content: null)));

            // Each file is in the first commit that needs it.
            foreach (var path in saves.SelectMany(save => GetPathsInGit(branch, save, newFiles).Skip(1)).Distinct().ToList())
            {
                newFiles.Remove(path, out var file);
                fileChanges.Add(new GitFileChange(branch.GetRepositoryPath(path), await ReadFileAsync(file!)));
            }

            if (fileChanges.Count > 0)
            {
                var author = saves[0].Author;
                commit = await clone.CreateCommitAsync(
                    commit, fileChanges, CreateMessage(branch, pageChanges, author), new GitIdentity(author.Name, author.Email), saves[^1].SavedAt);
            }
        }

        return commit;
    }

    private static async Task<Dictionary<UncommittedPage, PageInGit>> ReadPagesInGitAsync(GitClone clone, List<PageSave> saves)
    {
        var pages = saves.Select(save => save.Page).Distinct().Where(page => page.SyncedPath is not null && page.BlobHash != "").ToList();
        var blobHashes = pages.ConvertAll(page => page.BlobHash!);
        await clone.FetchBlobsAsync(blobHashes);
        var contents = await clone.ReadBlobsAsync(blobHashes);

        return pages.ToDictionary(page => page, page => new PageInGit(page.SyncedPath!, contents[page.BlobHash!]));
    }

    /// <summary>
    /// Returns what these saves change in git, and updates <paramref name="pagesInGit"/> accordingly.
    /// </summary>
    private static List<PageChange> ChangePages(List<PageSave> saves, Dictionary<UncommittedPage, PageInGit> pagesInGit)
    {
        var changes = new List<PageChange>();
        foreach (var save in saves)
        {
            var oldPage = pagesInGit.GetValueOrDefault(save.Page);
            if (save.Path is null)
            {
                if (oldPage is not null)
                {
                    pagesInGit.Remove(save.Page);
                    changes.Add(new PageChange(ChangeKind.Delete, save.Page, oldPage.Path, NewPath: null, Content: []));
                }

                continue;
            }

            var newPage = new PageInGit(save.Path, RepositoryText.Write(save.Text, oldPage?.Content ?? []));
            pagesInGit[save.Page] = newPage;
            if (oldPage is null)
            {
                changes.Add(new PageChange(ChangeKind.Add, save.Page, OldPath: null, newPage.Path, newPage.Content));
            }
            else if (oldPage.Path != newPage.Path)
            {
                changes.Add(new PageChange(ChangeKind.Move, save.Page, oldPage.Path, newPage.Path, newPage.Content));
            }
            else if (!oldPage.Content.SequenceEqual(newPage.Content))
            {
                changes.Add(new PageChange(ChangeKind.Update, save.Page, oldPage.Path, newPage.Path, newPage.Content));
            }
        }

        return changes;
    }

    private static List<GitFileChange> CreatePageFileChanges(
        GitBranch branch, List<PageChange> pageChanges, Dictionary<UncommittedPage, PageInGit> pagesInGit)
    {
        var writtenFiles = pageChanges.Where(change => change.NewPath is not null)
            .Select(change => new GitFileChange(branch.GetRepositoryPath(change.NewPath!), change.Content));

        // Another page may already have the old path.
        var usedPaths = pagesInGit.Values.Select(page => page.Path).ToHashSet();
        var deletedFiles = pageChanges.Where(change => change.OldPath is not null && !usedPaths.Contains(change.OldPath))
            .Select(change => new GitFileChange(branch.GetRepositoryPath(change.OldPath!), Content: null));

        return [.. writtenFiles, .. deletedFiles];
    }

    private static string CreateMessage(GitBranch branch, List<PageChange> pageChanges, SaveAuthor author)
    {
        var message = CommitMessageTemplate.Fill(branch.CommitMessage, DescribeChange(pageChanges), author.Name, branch.Name);

        return author.TokenName is null ? message : $"{message}\n\nSaved with the access token \"{author.TokenName}\".";
    }

    /// <summary>
    /// "Update Setup guide", or "Move 12 pages". Pages that only got new links because of a move aren't counted.
    /// </summary>
    private static string DescribeChange(List<PageChange> pageChanges)
    {
        var otherThanUpdates = pageChanges.FindAll(change => change.Kind != ChangeKind.Update);
        var mainChanges = otherThanUpdates.Count > 0 ? otherThanUpdates : pageChanges;
        var kinds = mainChanges.Select(change => change.Kind).Distinct().ToList();
        var verb = kinds.Count == 1 ? kinds[0].ToString() : "Change";
        var subject = mainChanges.Count switch
        {
            0 => "files",
            1 => mainChanges[0].Page.DisplayName,
            _ => $"{mainChanges.Count} pages",
        };

        return $"{verb} {subject}";
    }

    private async Task<byte[]> ReadFileAsync(StoredFile file)
    {
        await using var content = fileStore.Open(file.Hash);
        var bytes = new MemoryStream();
        await content.CopyToAsync(bytes);

        return bytes.ToArray();
    }

    /// <summary>
    /// Stores the committed versions of the pages. Later saves differ from them, and are found by the next commit.
    /// </summary>
    private async Task SaveAsCommittedAsync(GitBranch branch, GitClone clone, string commit, CommitWork work)
    {
        var blobHashes = (await clone.GetFilesAsync(commit, branch.RepositoryFolder)).ToDictionary(file => file.Path, file => file.BlobHash);
        var lastSaves = work.Saves.GroupBy(save => save.Page).Select(saves => saves.Last()).ToList();
        var oldPaths = lastSaves.Select(save => save.Page.SyncedPath).OfType<string>();

        await using var transaction = await database.BeginTransactionAsync();
        await gitConnectionRepository.DeleteSyncedFilesAsync(branch.Id, [.. oldPaths, .. work.MovedFiles]);
        foreach (var save in lastSaves.Where(save => save.Path is not null))
        {
            await gitConnectionRepository.SaveSyncedFileAsync(
                branch.Id, new SyncedFile(save.Path!, blobHashes[save.Path!], save.Page.NoteId, save.Version));
        }

        foreach (var (path, file) in work.NewFiles.Where(file => blobHashes.ContainsKey(file.Key)))
        {
            await gitConnectionRepository.SaveSyncedFileAsync(
                branch.Id, new SyncedFile(path, blobHashes[path], NoteId: null, NoteVersion: 0, file.Hash));
        }

        await gitConnectionRepository.FinishCommitAsync(branch, commit, work.Error);
        await transaction.CommitAsync();
    }
}
