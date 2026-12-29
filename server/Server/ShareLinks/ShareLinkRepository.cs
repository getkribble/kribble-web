using Server.Shared;

namespace Server.ShareLinks;

/// <summary>Path is empty for a whole space. Author is the name of the user in CreatedBy.</summary>
public sealed record ShareLink(
    Guid Id, Guid SpaceId, string Path, string Secret, Guid CreatedBy, string Author, bool IsAuthorDisabled, DateTime CreatedAt, DateTime? ExpiresAt);

public sealed class ShareLinkRepository(Database database)
{
    private const string SelectLinks =
        """
        select l.id, l.space_id as SpaceId, l.path, l.secret, l.created_by as CreatedBy, u.name as Author,
            u.disabled_at is not null as IsAuthorDisabled, l.created_at as CreatedAt, l.expires_at as ExpiresAt
        from share_links l join users u on u.id = l.created_by
        """;

    private const string IsNotExpired = "(l.expires_at is null or l.expires_at > now())";

    /// <summary>Leaves out expired links.</summary>
    public Task<List<ShareLink>> GetLinksAsync(Guid spaceId)
    {
        const string sql = $"{SelectLinks} where l.space_id = @spaceId and {IsNotExpired} order by l.path, l.created_at";

        return database.QueryAsync<ShareLink>(sql, new { spaceId });
    }

    /// <summary>Null for an expired link.</summary>
    public Task<ShareLink?> FindLinkAsync(string secret)
    {
        const string sql = $"{SelectLinks} where l.secret = @secret and {IsNotExpired}";

        return database.QueryFirstOrDefaultAsync<ShareLink>(sql, new { secret });
    }

    /// <summary>Adds a link, and removes all that have expired.</summary>
    public Task AddLinkAsync(ShareLink link)
    {
        const string sql =
            """
            delete from share_links where expires_at < now();
            insert into share_links (id, space_id, path, secret, created_by, created_at, expires_at)
            values (@Id, @SpaceId, @Path, @Secret, @CreatedBy, @CreatedAt, @ExpiresAt)
            """;

        return database.ExecuteAsync(sql, link);
    }

    public Task DeleteLinkAsync(Guid spaceId, Guid id)
    {
        return database.ExecuteAsync("delete from share_links where space_id = @spaceId and id = @id", new { spaceId, id });
    }

    // ---- when pages change ----

    /// <summary>Has to be called when a page or folder moves, so that its links and those to pages in it still work.</summary>
    public Task MoveLinksAsync(Guid spaceId, string from, string to)
    {
        const string sql =
            """
            update share_links set path = @to || substr(path, length(@from) + 1)
            where space_id = @spaceId and (path = @from or starts_with(path, @from || '/'))
            """;

        return database.ExecuteAsync(sql, new { spaceId, from, to });
    }

    /// <summary>Like <see cref="MoveLinksAsync"/>, for single pages that may take each other's paths. The keys are the old paths.</summary>
    public Task MoveLinksToPagesAsync(Guid spaceId, IReadOnlyDictionary<string, string> movedPaths)
    {
        const string sql =
            """
            update share_links set path = moved.new_path
            from unnest(@oldPaths, @newPaths) as moved(old_path, new_path)
            where space_id = @spaceId and path = moved.old_path
            """;

        return database.ExecuteAsync(sql, new { spaceId, oldPaths = movedPaths.Keys.ToArray(), newPaths = movedPaths.Values.ToArray() });
    }

    /// <summary>
    /// Has to be called when pages move or are deleted. Otherwise a link would show the next page or folder with the same path.
    /// </summary>
    public Task DeleteLinksWithoutPagesAsync(Guid spaceId)
    {
        const string sql =
            """
            delete from share_links l
            where space_id = @spaceId and path <> '' and not exists (
                select from notes n
                where n.space_id = l.space_id and n.deleted_at is null and (n.path = l.path or starts_with(n.path, l.path || '/')))
            """;

        return database.ExecuteAsync(sql, new { spaceId });
    }
}
