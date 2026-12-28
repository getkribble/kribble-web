using System.Text.Json;
using Server.Shared;

namespace Server.GitSync;

public sealed class GitConnectionRepository(Database database)
{
    private const string SelectConnections =
        """
        select c.id, c.space_id as SpaceId, t.slug as Team, c.folder, c.address, c.repository_folder as RepositoryFolder,
            c.main_branch as MainBranch, c.is_main_read_only as IsMainReadOnly, c.commit_message as CommitMessage,
            c.webhook_received_at as WebhookReceivedAt
        from git_connections c join spaces s on s.id = c.space_id join teams t on t.id = s.team_id
        """;

    private const string SelectBranches =
        """
        select b.id, b.connection_id as ConnectionId, b.space_id as SpaceId, s.slug as SpaceSlug, t.slug as Team, b.name, c.main_branch as MainBranch,
            c.is_main_read_only as IsMainReadOnly, c.commit_message as CommitMessage, c.address, c.folder,
            c.repository_folder as RepositoryFolder, b.commit_hash as CommitHash,
            b.skipped_files::text as SkippedFilesJson, b.error, b.fetch_requested_at as FetchRequestedAt, b.commit_due_at as CommitDueAt,
            coalesce(b.commit_due_at <= clock_timestamp(), false) as IsCommitDue, b.checked_at as CheckedAt
        from git_branches b join git_connections c on c.id = b.connection_id join spaces s on s.id = b.space_id
            join teams t on t.id = s.team_id
        """;

    private const string SelectSyncedFiles =
        """
        select path, blob_hash as BlobHash, note_id as NoteId, note_version as NoteVersion, file_hash as FileHash,
            conflicting_blob_hash as ConflictingBlobHash
        from synced_files
        """;

    // ---- connections ----

    public Task<List<GitConnection>> GetConnectionsAsync(Guid spaceId)
    {
        return database.QueryAsync<GitConnection>($"{SelectConnections} where c.space_id = @spaceId order by c.folder", new { spaceId });
    }

    public Task<List<GitConnection>> GetConnectionsInFolderAsync(Guid spaceId, string folder)
    {
        const string sql =
            $"{SelectConnections} where c.space_id = @spaceId and (c.folder = @folder or starts_with(c.folder, @folder || '/')) order by c.folder";

        return database.QueryAsync<GitConnection>(sql, new { spaceId, folder });
    }

    public Task<GitConnection?> FindConnectionAsync(Guid id)
    {
        return database.QueryFirstOrDefaultAsync<GitConnection>($"{SelectConnections} where c.id = @id", new { id });
    }

    public Task AddConnectionAsync(GitConnection connection)
    {
        const string sql =
            """
            insert into git_connections (id, space_id, folder, address, repository_folder, main_branch, is_main_read_only, commit_message)
            values (@Id, @SpaceId, @Folder, @Address, @RepositoryFolder, @MainBranch, @IsMainReadOnly, @CommitMessage)
            """;

        return database.ExecuteAsync(sql, connection);
    }

    public Task ChangeSettingsAsync(Guid id, bool isMainReadOnly, string commitMessage)
    {
        const string sql = "update git_connections set is_main_read_only = @isMainReadOnly, commit_message = @commitMessage where id = @id";

        return database.ExecuteAsync(sql, new { id, isMainReadOnly, commitMessage });
    }

    /// <summary>
    /// Deletes a connection. Its pages stay in the space, but the hidden spaces of its other branches are deleted.
    /// </summary>
    public Task DeleteConnectionAsync(Guid id)
    {
        const string sql =
            """
            delete from spaces s using git_branches b where b.connection_id = @id and s.id = b.space_id and s.parent_id is not null;

            delete from git_connections where id = @id
            """;

        return database.ExecuteAsync(sql, new { id });
    }

    public Task MoveConnectionsAsync(Guid spaceId, string from, string to)
    {
        const string sql =
            """
            update git_connections set folder = @to || substr(folder, length(@from) + 1)
            where space_id = @spaceId and (folder = @from or starts_with(folder, @from || '/'))
            """;

        return database.ExecuteAsync(sql, new { spaceId, from, to });
    }

    public Task SetWebhookReceivedAsync(string address)
    {
        const string sql = "update git_connections set webhook_received_at = now() where lower(address) = lower(@address)";

        return database.ExecuteAsync(sql, new { address });
    }

    // ---- branches ----

    public Task<List<GitBranch>> GetBranchesAsync(Guid connectionId)
    {
        const string sql = $"{SelectBranches} where b.connection_id = @connectionId order by b.name <> c.main_branch, b.name";

        return database.QueryAsync<GitBranch>(sql, new { connectionId });
    }

    /// <summary>All branches of all connections in a space, main branches first.</summary>
    public Task<List<GitBranch>> GetBranchesOfAllConnectionsAsync(Guid spaceId)
    {
        const string sql = $"{SelectBranches} where c.space_id = @spaceId order by b.name <> c.main_branch, b.name";

        return database.QueryAsync<GitBranch>(sql, new { spaceId });
    }

    /// <summary>
    /// The branches whose pages are in a space: one for each connection, or the only one of a hidden space.
    /// </summary>
    public Task<List<GitBranch>> GetBranchesInSpaceAsync(Guid spaceId)
    {
        return database.QueryAsync<GitBranch>($"{SelectBranches} where b.space_id = @spaceId order by c.folder", new { spaceId });
    }

    public Task<GitBranch?> FindBranchAsync(Guid id)
    {
        return database.QueryFirstOrDefaultAsync<GitBranch>($"{SelectBranches} where b.id = @id", new { id });
    }

    public Task AddBranchAsync(Guid id, Guid connectionId, string name, Guid spaceId)
    {
        const string sql = "insert into git_branches (id, connection_id, name, space_id) values (@id, @connectionId, @name, @spaceId)";

        return database.ExecuteAsync(sql, new { id, connectionId, name, spaceId });
    }

    /// <summary>Stores that a branch was opened. Branches that aren't opened for a long time are closed.</summary>
    public Task SetUsedAsync(Guid spaceId)
    {
        const string sql =
            "update git_branches set last_used_at = now() where space_id = @spaceId and last_used_at < now() - interval '1 hour'";

        return database.ExecuteAsync(sql, new { spaceId });
    }

    /// <summary>Branches that weren't opened for this time, except main branches and those with a site.</summary>
    public Task<List<GitBranch>> GetUnusedBranchesAsync(TimeSpan olderThan)
    {
        const string sql =
            $"""
            {SelectBranches}
            where b.name <> c.main_branch and b.last_used_at < now() - @olderThan
                and not exists (select from sites where space_id = b.space_id)
            """;

        return database.QueryAsync<GitBranch>(sql, new { olderThan });
    }

    // ---- fetching and committing ----

    /// <summary>
    /// Branches with changes to commit, with a requested fetch, or without a fetch for
    /// longer than <paramref name="maxAge"/>. The longest waiting come first.
    /// </summary>
    public Task<List<GitBranch>> GetBranchesToSyncAsync(TimeSpan maxAge)
    {
        const string sql =
            $"""
            {SelectBranches}
            where b.fetch_requested_at is not null or b.commit_due_at <= now() or b.checked_at is null or b.checked_at < now() - @maxAge
            order by least(b.fetch_requested_at, b.commit_due_at) nulls last, b.checked_at
            """;

        return database.QueryAsync<GitBranch>(sql, new { maxAge });
    }

    public Task RequestFetchAsync(Guid branchId)
    {
        return database.ExecuteAsync("update git_branches set fetch_requested_at = now() where id = @branchId", new { branchId });
    }

    /// <summary>
    /// Requests a fetch for all connections of a repository after a push. Branches that
    /// already have the commit are skipped, because the server pushed it.
    /// </summary>
    public Task RequestFetchAsync(string address, string branchName, string? commitHash)
    {
        const string sql =
            """
            update git_branches b set fetch_requested_at = now() from git_connections c
            where c.id = b.connection_id and lower(c.address) = lower(@address) and b.name = @branchName
                and b.commit_hash is distinct from @commitHash
            """;

        return database.ExecuteAsync(sql, new { address, branchName, commitHash });
    }

    /// <summary>
    /// Stores that a branch is up to date, and makes its uncommitted changes due. A fetch
    /// that was requested after <paramref name="branch"/> was read stays requested.
    /// </summary>
    public Task FinishFetchAsync(GitBranch branch, string commitHash, IEnumerable<SkippedFile> skippedFiles)
    {
        const string sql =
            """
            update git_branches set commit_hash = @commitHash, skipped_files = @skippedFilesJson::jsonb, error = '', checked_at = now(),
                commit_due_at = now(), fetch_requested_at = case when fetch_requested_at is distinct from @FetchRequestedAt then fetch_requested_at end
            where id = @Id
            """;
        var skippedFilesJson = JsonSerializer.Serialize(skippedFiles, JsonSerializerOptions.Web);

        return database.ExecuteAsync(sql, new { branch.Id, commitHash, skippedFilesJson, branch.FetchRequestedAt });
    }

    /// <summary>
    /// Requests a commit in every connected folder that contains one of these paths. Has
    /// to be called in the transaction that changes the pages.
    /// </summary>
    public Task RequestCommitAsync(Guid spaceId, string[] paths)
    {
        const string sql =
            """
            update git_branches b set commit_due_at = clock_timestamp() from git_connections c
            where c.id = b.connection_id and b.space_id = @spaceId and exists (
                select from unnest(@paths) path where c.folder = '' or starts_with(path, c.folder || '/'))
            """;

        return database.ExecuteAsync(sql, new { spaceId, paths });
    }

    /// <summary>
    /// Stores the pushed commit of a branch. Changes that were saved after
    /// <paramref name="branch"/> was read stay due.
    /// </summary>
    /// <param name="error">Why some pages couldn't be committed, or "".</param>
    public Task FinishCommitAsync(GitBranch branch, string commitHash, string error)
    {
        const string sql =
            """
            update git_branches set commit_hash = @commitHash, error = @error,
                commit_due_at = case when commit_due_at is distinct from @CommitDueAt then commit_due_at end
            where id = @Id
            """;

        return database.ExecuteAsync(sql, new { branch.Id, commitHash, error, branch.CommitDueAt });
    }

    /// <summary>
    /// Stores why a fetch or commit failed. The commit is tried again after <paramref name="commitRetryDelay"/>.
    /// </summary>
    public Task FailSyncAsync(GitBranch branch, string error, TimeSpan commitRetryDelay)
    {
        const string sql =
            """
            update git_branches set error = @error, checked_at = now(),
                fetch_requested_at = case when fetch_requested_at is distinct from @FetchRequestedAt then fetch_requested_at end,
                commit_due_at = case when commit_due_at is not null then now() + @commitRetryDelay end
            where id = @Id
            """;

        return database.ExecuteAsync(sql, new { branch.Id, error, branch.FetchRequestedAt, commitRetryDelay });
    }

    /// <summary>Locks a repository, across all servers, until the result is disposed. Null when it is locked already.</summary>
    public Task<IAsyncDisposable?> TryLockRepositoryAsync(string address)
    {
        return database.TryLockAsync(address.ToLowerInvariant());
    }

    // ---- synced files ----

    public Task<List<SyncedFile>> GetSyncedFilesAsync(Guid branchId)
    {
        return database.QueryAsync<SyncedFile>($"{SelectSyncedFiles} where branch_id = @branchId", new { branchId });
    }

    /// <summary>The page of a note in the last commit, where it can have another path.</summary>
    public Task<SyncedFile?> FindSyncedPageAsync(Guid branchId, Guid noteId)
    {
        const string sql = $"{SelectSyncedFiles} where branch_id = @branchId and note_id = @noteId";

        return database.QueryFirstOrDefaultAsync<SyncedFile>(sql, new { branchId, noteId });
    }

    public Task SaveSyncedFileAsync(Guid branchId, SyncedFile file)
    {
        const string sql =
            """
            insert into synced_files (branch_id, path, blob_hash, note_id, note_version, file_hash, conflicting_blob_hash)
            values (@branchId, @Path, @BlobHash, @NoteId, @NoteVersion, @FileHash, @ConflictingBlobHash)
            on conflict (branch_id, path) do update set blob_hash = excluded.blob_hash, note_id = excluded.note_id,
                note_version = excluded.note_version, file_hash = excluded.file_hash, conflicting_blob_hash = excluded.conflicting_blob_hash
            """;

        return database.ExecuteAsync(
            sql, new { branchId, file.Path, file.BlobHash, file.NoteId, file.NoteVersion, file.FileHash, file.ConflictingBlobHash });
    }

    public Task DeleteSyncedFilesAsync(Guid branchId, string[] paths)
    {
        return database.ExecuteAsync("delete from synced_files where branch_id = @branchId and path = any(@paths)", new { branchId, paths });
    }
}
