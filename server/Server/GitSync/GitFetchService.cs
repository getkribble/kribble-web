using Server.Files;
using Server.Notes;
using Server.Shared;

namespace Server.GitSync;

/// <summary>Uncommitted changes are kept and merged with the new commits.</summary>
public sealed class GitFetchService(
    GitConnectionRepository gitConnectionRepository,
    NoteRepository noteRepository,
    FileRepository fileRepository,
    FileStore fileStore,
    GitHosts gitHosts,
    GitPageUpdater gitPageUpdater,
    Engine engine,
    Database database)
{
    /// <summary>The number of files that are read at once.</summary>
    private const int FilesPerBatch = 20;

    /// <summary>The most UTF-8 bytes for one character (UTF-16 code unit) of a page.</summary>
    private const int MaxBytesPerCharacter = 4;

    /// <summary>The beginning of a Git LFS pointer. The file itself is stored elsewhere.</summary>
    private static ReadOnlySpan<byte> LfsPointerStart => "version https://git-lfs.github.com/spec/"u8;

    /// <summary>
    /// Fetches a branch and updates its pages. The caller must hold the lock of the
    /// repository. Returns the branch with its new commit.
    /// </summary>
    public async Task<GitBranch> FetchAsync(GitBranch branch)
    {
        var clone = await gitHosts.OpenCloneAsync(branch.Address, branch.Team);
        var commit = await clone.FetchBranchAsync(branch.Name);
        if (commit is null)
        {
            throw new GitException($"The repository has no branch {branch.Name}.");
        }

        if (!await clone.HasFolderAsync(commit, branch.RepositoryFolder))
        {
            throw new GitException($"The branch {branch.Name} has no folder {branch.RepositoryFolder}.");
        }

        var tree = RepositoryTree.Create(await clone.GetFilesAsync(commit, branch.RepositoryFolder));
        var syncedFiles = await gitConnectionRepository.GetSyncedFilesAsync(branch.Id);
        var changedPages = await ReadChangedPagesAsync(branch, clone, tree, syncedFiles);

        // Files come first, so that no page is visible without its pictures.
        await SyncFilesAsync(branch, clone, tree, syncedFiles, changedPages);

        var renames = await GetRenamesAsync(branch, clone, commit);
        var commits = await clone.GetLastCommitsAsync(await clone.HasCommitAsync(branch.CommitHash) ? branch.CommitHash : "", commit);
        var isUpdated = await TryUpdatePagesAsync(branch, commit, new RepositoryChanges(tree, changedPages, renames, commits));
        var currentBranch = await RequireBranchAsync(branch.Id);

        return isUpdated ? currentBranch : await FetchAsync(currentBranch);
    }

    /// <summary>Returns false when the connected folder was moved after <paramref name="branch"/> was read.</summary>
    private async Task<bool> TryUpdatePagesAsync(GitBranch branch, string commit, RepositoryChanges changes)
    {
        await using var transaction = await database.BeginTransactionAsync();
        await noteRepository.LockSpaceForMoveAsync(branch.SpaceId);
        var currentBranch = await RequireBranchAsync(branch.Id);
        if (currentBranch.Folder != branch.Folder)
        {
            return false;
        }

        var skippedFiles = changes.Tree.SkippedFiles;
        skippedFiles.AddRange(await gitPageUpdater.UpdatePagesAsync(branch, changes));
        await gitConnectionRepository.FinishFetchAsync(branch, commit, skippedFiles);
        await transaction.CommitAsync();

        return true;
    }

    private async Task<GitBranch> RequireBranchAsync(Guid id)
    {
        return await gitConnectionRepository.FindBranchAsync(id) ?? throw new GitException("The branch was closed.");
    }

    /// <summary>The pages that are new in git, or have another text or path there.</summary>
    private async Task<List<RepositoryPage>> ReadChangedPagesAsync(
        GitBranch branch, GitClone clone, RepositoryTree tree, List<SyncedFile> syncedFiles)
    {
        var oldHashes = syncedFiles.ToDictionary(file => file.Path, file => file.BlobHash);
        var changedFiles = tree.Pages.Values.Where(file => oldHashes.GetValueOrDefault(file.Path) != file.BlobHash).ToList();
        await clone.FetchBlobsAsync(changedFiles.Select(file => file.BlobHash).ToList());

        var pages = new List<RepositoryPage>();
        foreach (var batch in changedFiles.Chunk(FilesPerBatch))
        {
            pages.AddRange(await ReadPagesAsync(branch, clone, tree, batch));
        }

        return pages;
    }

    /// <summary>A file that can't be a page is skipped. If it was a page before, the page keeps its last text.</summary>
    private async Task<List<RepositoryPage>> ReadPagesAsync(GitBranch branch, GitClone clone, RepositoryTree tree, GitFile[] files)
    {
        var hashes = files.Select(file => file.BlobHash).ToList();
        var sizes = await clone.GetBlobSizesAsync(hashes);
        var contents = await clone.ReadBlobsAsync(hashes.Where(hash => sizes[hash] <= NoteService.MaxTextLength * MaxBytesPerCharacter));

        var pages = new List<RepositoryPage>();
        foreach (var file in files)
        {
            var isRead = contents.TryGetValue(file.BlobHash, out var content);
            var text = isRead ? RepositoryText.TryRead(content!) : null;
            if (!isRead || text?.Length > NoteService.MaxTextLength)
            {
                Skip(tree, file, "Too long for a page.");
            }
            else if (text is null)
            {
                Skip(tree, file, "Not UTF-8 text.");
            }
            else if (await TryReadPageAsync(branch.GetSpacePath(file.Path), text) is { } info)
            {
                pages.Add(new RepositoryPage(file.Path, file.BlobHash, text, info));
            }
            else
            {
                Skip(tree, file, "The text can't be read as a page.");
            }
        }

        return pages;
    }

    /// <summary>Null for a text that the engine fails on, so that it doesn't stop the other pages.</summary>
    private async Task<PageInfo?> TryReadPageAsync(string path, string text)
    {
        try
        {
            return await engine.ReadPageAsync(path, text);
        }
        catch (Exception exception) when (exception is EngineException or EngineEndedException or TimeoutException)
        {
            return null;
        }
    }

    private static void Skip(RepositoryTree tree, GitFile file, string reason)
    {
        tree.SkippedFiles.Add(new SkippedFile(file.Path, reason));
    }

    /// <summary>The old path of every page that was renamed in git since the last sync, by its new path.</summary>
    private static async Task<Dictionary<string, string>> GetRenamesAsync(GitBranch branch, GitClone clone, string newCommit)
    {
        // The old commit can be missing after a force push, or when the data folder was
        // lost. A renamed page then counts as a deleted and a new one.
        var hasOldFolder = branch.CommitHash != "" && await clone.HasFolderAsync(branch.CommitHash, branch.RepositoryFolder);
        if (!hasOldFolder)
        {
            return [];
        }

        return await clone.GetRenamesAsync(branch.CommitHash, newCommit, branch.RepositoryFolder);
    }

    // ---- files ----

    private async Task SyncFilesAsync(
        GitBranch branch, GitClone clone, RepositoryTree tree, List<SyncedFile> syncedFiles, List<RepositoryPage> changedPages)
    {
        var syncedByPath = syncedFiles.Where(file => !file.IsPage).ToDictionary(file => file.Path);

        // Deletions come first, because a file may have been renamed only in case.
        foreach (var file in syncedByPath.Values.Where(file => !tree.Files.ContainsKey(file.Path)))
        {
            await DeleteFileAsync(branch, file);
        }

        var paths = tree.Files.Keys.ToDictionary(branch.GetSpacePath);
        var linkedPaths = await noteRepository.GetLinkedPathsAsync(branch.SpaceId, [.. paths.Keys]);
        var wantedFiles = changedPages.SelectMany(page => page.Info.Links).Concat(linkedPaths)
            .Where(paths.ContainsKey)
            .Distinct()
            .Select(link => tree.Files[paths[link]])
            .Where(file => syncedByPath.GetValueOrDefault(file.Path)?.BlobHash != file.BlobHash);

        foreach (var batch in wantedFiles.Chunk(FilesPerBatch))
        {
            var hashes = batch.Select(file => file.BlobHash).ToList();
            await clone.FetchBlobsAsync(hashes);
            var sizes = await clone.GetBlobSizesAsync(hashes);
            foreach (var file in batch)
            {
                var problem = sizes[file.BlobHash] > fileStore.MaxFileSize
                    ? fileStore.TooLargeMessage
                    : await SaveFileAsync(branch, clone, file, syncedByPath.GetValueOrDefault(file.Path));
                if (problem is not null)
                {
                    tree.SkippedFiles.Add(new SkippedFile(file.Path, problem));
                }
            }
        }
    }

    /// <summary>Returns why the file can't be in the space, or null on success.</summary>
    private async Task<string?> SaveFileAsync(GitBranch branch, GitClone clone, GitFile file, SyncedFile? syncedFile)
    {
        var contents = await clone.ReadBlobsAsync([file.BlobHash]);
        var content = contents[file.BlobHash];
        if (content.AsSpan().StartsWith(LfsPointerStart))
        {
            return "Stored in Git LFS, which isn't supported.";
        }

        var storedContent = await fileStore.SaveAsync(new MemoryStream(content), CancellationToken.None);
        var spacePath = branch.GetSpacePath(file.Path);
        var currentFile = await fileRepository.FindFileIgnoringCaseAsync(branch.SpaceId, spacePath);
        var isFree = currentFile is null
            || (currentFile.Path == spacePath && (currentFile.Hash == storedContent.Hash || currentFile.Hash == syncedFile?.FileHash));
        if (!isFree)
        {
            return "The space already has another file with this name.";
        }

        var newFile = new StoredFile(spacePath, storedContent.Hash, storedContent.Size);
        await fileRepository.AddOrReplaceFileAsync(branch.SpaceId, newFile, createdBy: null);
        await gitConnectionRepository.SaveSyncedFileAsync(
            branch.Id, new SyncedFile(file.Path, file.BlobHash, NoteId: null, NoteVersion: 0, storedContent.Hash));

        return null;
    }

    private async Task DeleteFileAsync(GitBranch branch, SyncedFile syncedFile)
    {
        var spacePath = branch.GetSpacePath(syncedFile.Path);
        var currentFile = await fileRepository.FindFileAsync(branch.SpaceId, spacePath);
        if (currentFile?.Hash == syncedFile.FileHash)
        {
            await fileRepository.DeleteFileAsync(branch.SpaceId, spacePath);
        }

        await gitConnectionRepository.DeleteSyncedFilesAsync(branch.Id, [syncedFile.Path]);
    }
}
