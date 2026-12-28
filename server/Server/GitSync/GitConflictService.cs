using Server.Accounts;
using Server.Live;
using Server.Notes;
using Server.Shared;
using Server.Spaces;

namespace Server.GitSync;

public sealed record PageConflict(string Base, string Mine, string Theirs, int Version);

/// <summary>
/// Pages whose changes couldn't be merged, because git changed the same lines. The page
/// keeps its text until a user resolves the conflict.
/// </summary>
public sealed class GitConflictService(
    GitConnectionRepository gitConnectionRepository,
    GitConnectionService gitConnectionService,
    GitPageUpdater gitPageUpdater,
    NoteRepository noteRepository,
    NoteChangePublisher noteChangePublisher,
    GitHosts gitHosts,
    Engine engine,
    Database database)
{
    /// <summary>Mine is the text in the space, and Theirs the text in git.</summary>
    public async Task<PageConflict> GetConflictAsync(Caller caller, string slug, Guid branchId, string path)
    {
        var branch = await gitConnectionService.RequireBranchAsync(caller, slug, branchId, Role.Writer);
        var note = await noteRepository.FindNoteAsync(branch.SpaceId, path);
        var syncedPage = await RequireConflictAsync(branch, path, note);
        var committedText = await gitPageUpdater.GetCommittedTextAsync(syncedPage);

        return new PageConflict(committedText, note!.Text, await ReadConflictingTextAsync(branch, syncedPage), note.Version);
    }

    /// <summary>
    /// Saves the merged text of a user. The text of git is saved as a version before it,
    /// so that the page only differs from git by the changes of the user.
    /// </summary>
    public async Task ResolveConflictAsync(Caller caller, string slug, Guid branchId, string path, string text, int baseVersion)
    {
        caller.RequirePerson();
        var branch = await gitConnectionService.RequireBranchAsync(caller, slug, branchId, Role.Writer);
        var conflict = await RequireConflictAsync(branch, path, await noteRepository.FindNoteAsync(branch.SpaceId, path));

        // Before the transaction, so that no locks are held while git and the engine run.
        var gitText = await ReadConflictingTextAsync(branch, conflict);
        var gitInfo = await engine.ReadPageAsync(path, gitText);
        var info = await engine.ReadPageAsync(path, text);

        await using var transaction = await database.BeginTransactionAsync();
        await noteRepository.LockSpaceForSaveAsync(branch.SpaceId);
        var note = await noteRepository.FindNoteForUpdateAsync(branch.SpaceId, path);
        var syncedPage = await RequireConflictAsync(branch, path, note);
        if (note!.Version != baseVersion || syncedPage.ConflictingBlobHash != conflict.ConflictingBlobHash)
        {
            throw new ConflictException($"{path} was changed in the meantime. Review it again.");
        }

        var gitVersion = await noteRepository.UpdateNoteAsync(note.Id, path, gitText, gitInfo, NoteAuthor.Git, "The version in git");
        var version = gitVersion;
        if (text != gitText)
        {
            version = await noteRepository.UpdateNoteAsync(note.Id, path, text, info, NoteAuthor.FromCaller(caller), "Merged with the version in git");
        }

        await gitConnectionRepository.SaveSyncedFileAsync(
            branch.Id,
            syncedPage with { BlobHash = syncedPage.ConflictingBlobHash!, NoteVersion = gitVersion, ConflictingBlobHash = null });
        await gitConnectionRepository.RequestCommitAsync(branch.SpaceId, [path]);
        await noteChangePublisher.PublishAsync(new NoteChangedEvent(branch.SpaceId, path, version, caller.UserId));
        await transaction.CommitAsync();
    }

    private async Task<SyncedFile> RequireConflictAsync(GitBranch branch, string path, Note? note)
    {
        var syncedPage = note is null ? null : await gitConnectionRepository.FindSyncedPageAsync(branch.Id, note.Id);
        if (syncedPage?.ConflictingBlobHash is null)
        {
            throw new NotFoundException($"{path} has no conflict with git.");
        }

        return syncedPage;
    }

    private async Task<string> ReadConflictingTextAsync(GitBranch branch, SyncedFile syncedPage)
    {
        var clone = await gitHosts.OpenCloneAsync(branch.Address, branch.Team);
        var blobs = await clone.ReadBlobsAsync([syncedPage.ConflictingBlobHash!]);

        return RepositoryText.TryRead(blobs[syncedPage.ConflictingBlobHash!])!;
    }
}
