using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// A page that differs from the commit of its branch. NotePath is its path in the space, or
/// null when it was deleted or moved out of the connected folder. SyncedPath is its path in
/// git, or null when it is new. HasConflict is true until a user resolves a conflict with git.
/// </summary>
public sealed record UncommittedPage(
    Guid? NoteId, string? NotePath, string Title, string? SyncedPath, string? BlobHash, bool HasConflict,
    DateTime? DeletedAt, string? DeletedByName, string? DeletedByEmail)
{
    public string DisplayName => Title == "" ? Path.GetFileNameWithoutExtension(NotePath ?? SyncedPath!) : Title;
}

/// <summary>A version of a page that isn't in git yet. The author is null for a deleted user.</summary>
public sealed class UncommittedVersion
{
    public required Guid NoteId { get; init; }

    public required int Version { get; init; }

    public required string Path { get; init; }

    public required string Text { get; init; }

    public required string[] Links { get; init; }

    public string? AuthorName { get; init; }

    public string? AuthorEmail { get; init; }

    public string? TokenName { get; init; }

    public required DateTime CreatedAt { get; init; }
}

public sealed class UncommittedPageRepository(Database database)
{
    public async Task<List<UncommittedPage>> GetPagesAsync(GitBranch branch)
    {
        const string changedSql =
            """
            select n.id as NoteId, n.path as NotePath, n.title, s.path as SyncedPath, s.blob_hash as BlobHash,
                s.conflicting_blob_hash is not null as HasConflict,
                null::timestamptz as DeletedAt, null::text as DeletedByName, null::text as DeletedByEmail
            from notes n
                left join synced_files s on s.branch_id = @Id and s.note_id = n.id
                left join note_versions synced on synced.note_id = n.id and synced.version = s.note_version
            where n.space_id = @SpaceId and n.deleted_at is null and starts_with(n.path, @folderPrefix) and (
                s.path is null
                or s.conflicting_blob_hash is not null
                or n.path <> @folderPrefix || s.path
                or (n.version <> s.note_version and n.text is distinct from synced.text))
            order by n.path
            """;

        const string goneSql =
            """
            select n.id as NoteId, null::text as NotePath, coalesce(n.title, '') as Title, s.path as SyncedPath, s.blob_hash as BlobHash,
                false as HasConflict, n.deleted_at as DeletedAt, u.name as DeletedByName, u.email as DeletedByEmail
            from synced_files s left join notes n on n.id = s.note_id left join users u on u.id = n.deleted_by
            where s.branch_id = @Id and s.file_hash = '' and s.blob_hash <> ''
                and (n.id is null or n.deleted_at is not null or not starts_with(n.path, @folderPrefix))
            order by s.path
            """;

        var parameters = new { branch.Id, branch.SpaceId, folderPrefix = branch.GetSpacePath("") };
        var changedPages = await database.QueryAsync<UncommittedPage>(changedSql, parameters);
        var gonePages = await database.QueryAsync<UncommittedPage>(goneSql, parameters);

        return [.. changedPages, .. gonePages];
    }

    /// <summary>
    /// The versions of these notes since the last commit, oldest first. A page that is new to git
    /// starts with its newest version, so that its earlier history stays out of the repository.
    /// </summary>
    public Task<List<UncommittedVersion>> GetVersionsAsync(Guid branchId, Guid[] noteIds)
    {
        const string sql =
            """
            select v.note_id as NoteId, v.version, v.path, v.text, v.links, u.name as AuthorName, u.email as AuthorEmail, v.token_name as TokenName,
                v.created_at as CreatedAt
            from note_versions v
                join notes n on n.id = v.note_id
                left join synced_files s on s.branch_id = @branchId and s.note_id = n.id
                left join users u on u.id = v.author_id
            where n.id = any(@noteIds) and v.version > least(s.note_version, n.version - 1)
            order by v.created_at, v.note_id, v.version
            """;

        return database.QueryAsync<UncommittedVersion>(sql, new { branchId, noteIds });
    }
}
