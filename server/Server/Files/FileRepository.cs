using Server.Shared;

namespace Server.Files;

/// <summary>A file at a path in a space. Its contents are in the <see cref="FileStore"/>, by their hash.</summary>
public sealed record StoredFile(string Path, string Hash, long Size);

public sealed class FileRepository(Database database)
{
    public Task<List<StoredFile>> GetFilesAsync(Guid spaceId)
    {
        const string sql = "select path, hash, size from files where space_id = @spaceId order by path";

        return database.QueryAsync<StoredFile>(sql, new { spaceId });
    }

    /// <summary>Finds a file by its path, ignoring case. A space can't have two such files.</summary>
    public Task<StoredFile?> FindFileIgnoringCaseAsync(Guid spaceId, string path)
    {
        const string sql = "select path, hash, size from files where space_id = @spaceId and lower(path) = lower(@path)";

        return database.QueryFirstOrDefaultAsync<StoredFile>(sql, new { spaceId, path });
    }

    public Task<StoredFile?> FindFileAsync(Guid spaceId, string path)
    {
        const string sql = "select path, hash, size from files where space_id = @spaceId and path = @path";

        return database.QueryFirstOrDefaultAsync<StoredFile>(sql, new { spaceId, path });
    }

    /// <summary>
    /// Finds a file only when it is in a folder, or a page there links to it. <paramref name="usedAt"/> is the path of the
    /// folder, or of a single page, or empty for the whole space.
    /// </summary>
    public Task<StoredFile?> FindFileUsedAtAsync(Guid spaceId, string path, string usedAt)
    {
        const string sql =
            """
            select path, hash, size from files f
            where space_id = @spaceId and path = @path and (@usedAt = '' or starts_with(path, @usedAt || '/') or exists (
                select from notes n
                where n.space_id = f.space_id and n.deleted_at is null and n.links @> array[f.path]
                    and (n.path = @usedAt or starts_with(n.path, @usedAt || '/'))))
            """;

        return database.QueryFirstOrDefaultAsync<StoredFile>(sql, new { spaceId, path, usedAt });
    }

    /// <summary>
    /// The files whose path starts with a prefix, and files elsewhere that the pages with that
    /// prefix link to.
    /// </summary>
    public Task<List<StoredFile>> GetFilesUsedUnderAsync(Guid spaceId, string pathPrefix)
    {
        const string sql =
            """
            select path, hash, size from files f
            where space_id = @spaceId and (starts_with(path, @pathPrefix) or exists (
                select from notes n
                where n.space_id = f.space_id and n.deleted_at is null and starts_with(n.path, @pathPrefix) and n.links @> array[f.path]))
            order by path
            """;

        return database.QueryAsync<StoredFile>(sql, new { spaceId, pathPrefix });
    }

    /// <summary>The files whose path starts with a prefix, and that a page with that prefix links to.</summary>
    public Task<List<StoredFile>> GetLinkedFilesAsync(Guid spaceId, string pathPrefix)
    {
        const string sql =
            """
            select path, hash, size from files f
            where space_id = @spaceId and starts_with(path, @pathPrefix) and exists (
                select from notes n
                where n.space_id = f.space_id and n.deleted_at is null and starts_with(n.path, @pathPrefix) and n.links @> array[f.path])
            order by path
            """;

        return database.QueryAsync<StoredFile>(sql, new { spaceId, pathPrefix });
    }

    public Task<List<string>> GetPathsInFolderAsync(Guid spaceId, string folder)
    {
        const string sql = "select path from files where space_id = @spaceId and starts_with(path, @folder || '/')";

        return database.QueryAsync<string>(sql, new { spaceId, folder });
    }

    /// <summary>Returns false when there is already a file at the path.</summary>
    public async Task<bool> TryAddFileAsync(Guid spaceId, StoredFile file, Guid? createdBy)
    {
        const string sql =
            """
            insert into files (space_id, path, hash, size, created_by) values (@spaceId, @Path, @Hash, @Size, @createdBy)
            on conflict do nothing
            """;
        var addedRows = await database.ExecuteAsync(sql, new { spaceId, file.Path, file.Hash, file.Size, createdBy });

        return addedRows > 0;
    }

    /// <summary>With new contents, the pages that link to the file count as updated, because they look different.</summary>
    public Task AddOrReplaceFileAsync(Guid spaceId, StoredFile file, Guid? createdBy)
    {
        const string sql =
            """
            with old_file as (select hash from files where space_id = @spaceId and path = @Path),
            new_file as (
                insert into files (space_id, path, hash, size, created_by) values (@spaceId, @Path, @Hash, @Size, @createdBy)
                on conflict (space_id, path) do update set hash = excluded.hash, size = excluded.size, created_at = now())
            update notes set updated_at = now()
            where space_id = @spaceId and deleted_at is null and links @> array[@Path]
                and not exists (select from old_file where hash = @Hash)
            """;

        return database.ExecuteAsync(sql, new { spaceId, file.Path, file.Hash, file.Size, createdBy });
    }

    public Task DeleteFileAsync(Guid spaceId, string path)
    {
        return database.ExecuteAsync("delete from files where space_id = @spaceId and path = @path", new { spaceId, path });
    }

    public Task SetPathAsync(Guid spaceId, string oldPath, string newPath)
    {
        const string sql = "update files set path = @newPath where space_id = @spaceId and path = @oldPath";

        return database.ExecuteAsync(sql, new { spaceId, oldPath, newPath });
    }

    /// <summary>
    /// Deletes files that no version of any page links to. Pictures in the settings of a
    /// site and files from a git repository are kept.
    /// </summary>
    public Task DeleteUnusedFilesAsync(TimeSpan olderThan)
    {
        const string sql =
            """
            delete from files f
            where created_at < now() - @olderThan and not exists (
                select from note_versions v join notes n on n.id = v.note_id
                where n.space_id = f.space_id and v.links @> array[f.path])
                and not exists (
                    select from sites s
                    where s.space_id = f.space_id
                        and jsonb_path_exists(s.settings, '$.** ? (@ == $path)', jsonb_build_object('path', f.path)))
                and not exists (
                    select from git_branches b
                    join git_connections c on c.id = b.connection_id
                    join synced_files synced on synced.branch_id = b.id
                    where b.space_id = f.space_id
                        and f.path = case when c.folder = '' then synced.path else c.folder || '/' || synced.path end)
            """;

        return database.ExecuteAsync(sql, new { olderThan });
    }

    /// <summary>
    /// True when the hash is used by a file of any space, or by the picture of a user, a team or the organisation.
    /// </summary>
    public Task<bool> IsHashUsedAsync(string hash)
    {
        const string sql =
            """
            select exists (select from files where hash = @hash)
                or exists (select from users where picture = @hash)
                or exists (select from teams where picture = @hash)
                or exists (select from organisation where picture = @hash)
            """;

        return database.QueryFirstOrDefaultAsync<bool>(sql, new { hash });
    }
}
