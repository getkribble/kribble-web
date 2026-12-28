using Server.Shared;

namespace Server.Home;

public sealed record SpacePageCount(string Space, int Pages);

public sealed record RecentChange(
    string Space, string Path, string Title, int Version, Guid? AuthorId, string? Author, string? TokenName, DateTime CreatedAt);

public sealed class HomeRepository(Database database)
{
    /// <summary>Leaves out spaces without pages.</summary>
    public Task<List<SpacePageCount>> GetPageCountsAsync(Guid[] spaceIds)
    {
        const string sql =
            """
            select s.slug as Space, count(*)::int as Pages
            from notes n join spaces s on s.id = n.space_id
            where s.id = any(@spaceIds) and n.deleted_at is null
            group by s.slug
            """;

        return database.QueryAsync<SpacePageCount>(sql, new { spaceIds });
    }

    /// <summary>
    /// The versions of the last four weeks, newest first, at most 500. The first version of a
    /// page from git is left out, because connecting a repository would add hundreds of changes.
    /// </summary>
    public Task<List<RecentChange>> GetRecentChangesAsync(Guid[] spaceIds)
    {
        const string sql =
            """
            select s.slug as Space, n.path, n.title, v.version, v.author_id as AuthorId, coalesce(u.name, v.git_author) as Author,
                v.token_name as TokenName, v.created_at as CreatedAt
            from note_versions v
                join notes n on n.id = v.note_id
                join spaces s on s.id = n.space_id
                left join users u on u.id = v.author_id
            where s.id = any(@spaceIds) and n.deleted_at is null and v.created_at > now() - interval '28 days'
                and not (v.version = 1 and v.git_author is not null)
            order by v.created_at desc limit 500
            """;

        return database.QueryAsync<RecentChange>(sql, new { spaceIds });
    }
}
