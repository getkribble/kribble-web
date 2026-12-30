using System.Text.Json;
using Server.Shared;

namespace Server.Publishing;

public sealed record SiteChangeCount(Guid SiteId, int Changes);

/// <summary>
/// Sites, and the queue of those that wait for a build. Several servers can share the queue:
/// taken_at is set while one of them builds a site.
/// </summary>
public sealed class SiteRepository(Database database)
{
    private const string Columns =
        """
        id, space_id as SpaceId, folder, slug, target, generator, address, settings::text as Settings, is_public as IsPublic, status, log, build, built_at as BuiltAt,
        pages_read_at as PagesReadAt
        """;

    /// <summary>
    /// After this time, the building server has probably stopped, and another one may build the site.
    /// </summary>
    private const string BuildTimeout = "interval '30 minutes'";

    /// <summary>A row of the database, with the settings as JSON and the status in lower case.</summary>
    private sealed record SiteRow(
        Guid Id, Guid SpaceId, string Folder, string Slug, string Target, string Generator, string Address, string Settings,
        bool IsPublic, string Status, string Log, int Build, DateTime? BuiltAt, DateTime? PagesReadAt)
    {
        public Site ToSite()
        {
            var settings = JsonSerializer.Deserialize<SiteSettings>(Settings, JsonSerializerOptions.Web)!;
            var status = Enum.Parse<SiteStatus>(Status, ignoreCase: true);

            return new Site(Id, SpaceId, Folder, Slug, Target, Generator, Address, settings, IsPublic, status, Log, Build, BuiltAt, PagesReadAt);
        }
    }

    public async Task<List<Site>> GetSitesAsync(Guid spaceId)
    {
        const string sql = $"select {Columns} from sites where space_id = @spaceId order by slug";
        var rows = await database.QueryAsync<SiteRow>(sql, new { spaceId });

        return rows.ConvertAll(row => row.ToSite());
    }

    /// <summary>The sites of a space that have <see cref="Site.UnpublishedChanges"/>.</summary>
    public Task<List<SiteChangeCount>> CountUnpublishedChangesAsync(Guid spaceId)
    {
        // A page that isn't in the folder now counts if it was there when the site was published.
        const string sql =
            """
            select s.id as SiteId, count(*)::int as Changes
            from sites s join notes n
                on n.space_id = s.space_id and (n.updated_at > s.pages_read_at or n.deleted_at > s.pages_read_at)
            where s.space_id = @spaceId and (
                (n.deleted_at is null and (s.folder = '' or starts_with(n.path, s.folder || '/')))
                or (select s.folder = '' or starts_with(v.path, s.folder || '/')
                    from note_versions v where v.note_id = n.id and v.created_at <= s.pages_read_at
                    order by v.version desc limit 1))
            group by s.id
            """;

        return database.QueryAsync<SiteChangeCount>(sql, new { spaceId });
    }

    public async Task<Site?> FindSiteAsync(Guid spaceId, Guid id)
    {
        const string sql = $"select {Columns} from sites where space_id = @spaceId and id = @id";
        var row = await database.QueryFirstOrDefaultAsync<SiteRow>(sql, new { spaceId, id });

        return row?.ToSite();
    }

    public async Task<Site?> FindSiteBySlugAsync(string slug)
    {
        const string sql = $"select {Columns} from sites where slug = @slug";
        var row = await database.QueryFirstOrDefaultAsync<SiteRow>(sql, new { slug });

        return row?.ToSite();
    }

    public Task AddSiteAsync(Guid id, Guid spaceId, AddSiteRequest request)
    {
        const string sql =
            """
            insert into sites (id, space_id, folder, slug, target, generator, settings, is_public)
            values (@id, @spaceId, @Folder, @Slug, @Target, @Generator, @settingsJson::jsonb, @IsPublic)
            """;
        var settingsJson = JsonSerializer.Serialize(request.Settings, JsonSerializerOptions.Web);
        var parameters = new
        {
            id, spaceId, request.Folder, request.Slug, request.Target, request.Generator, settingsJson, request.IsPublic,
        };

        return database.ExecuteAsync(sql, parameters);
    }

    public Task UpdateSiteAsync(Guid id, UpdateSiteRequest request)
    {
        const string sql =
            """
            update sites set settings = @settingsJson::jsonb, is_public = @IsPublic, generator = @Generator where id = @id
            """;
        var settingsJson = JsonSerializer.Serialize(request.Settings, JsonSerializerOptions.Web);

        return database.ExecuteAsync(sql, new { id, settingsJson, request.IsPublic, request.Generator });
    }

    public Task DeleteSiteAsync(Guid id)
    {
        return database.ExecuteAsync("delete from sites where id = @id", new { id });
    }

    // ---- build queue ----

    /// <summary>Queues a build. If the site is being built, another build follows.</summary>
    public Task QueueBuildAsync(Guid id)
    {
        return database.ExecuteAsync("update sites set status = 'waiting', log = '', queued_at = now() where id = @id", new { id });
    }

    /// <summary>Takes the next site out of the queue, for this server only. Null when the queue is empty.</summary>
    public async Task<Site?> TakeNextFromQueueAsync()
    {
        const string sql =
            $"""
            update sites set status = 'building', taken_at = now() where id = (
                select id from sites
                where (status = 'waiting' and taken_at is null)
                    or (status in ('waiting', 'building') and taken_at < now() - {BuildTimeout})
                order by queued_at limit 1 for update skip locked)
            returning {Columns}
            """;
        var row = await database.QueryFirstOrDefaultAsync<SiteRow>(sql);

        return row?.ToSite();
    }

    public Task ReturnToQueueAsync(Guid id)
    {
        return database.ExecuteAsync("update sites set status = 'waiting', taken_at = null where id = @id", new { id });
    }

    /// <summary>
    /// Removes a site from the queue before it is deleted. Returns false while a server is building it.
    /// </summary>
    public async Task<bool> TryCancelBuildAsync(Guid id)
    {
        const string sql =
            $"""
            update sites set status = 'new'
            where id = @id and (taken_at is null or taken_at < now() - {BuildTimeout})
            """;
        var changedRows = await database.ExecuteAsync(sql, new { id });

        return changedRows == 1;
    }

    /// <summary>The site stays in the queue when another build was requested meanwhile.</summary>
    public Task FinishBuildAsync(Guid id, int build, string address, string log)
    {
        const string sql =
            """
            update sites set build = @build, address = @address, built_at = now(), pages_read_at = taken_at, taken_at = null, log = @log,
                status = case when status = 'building' then 'ready' else status end
            where id = @id
            """;

        return database.ExecuteAsync(sql, new { id, build, address, log });
    }

    /// <summary>The site stays in the queue when another build was requested meanwhile.</summary>
    public Task FailBuildAsync(Guid id, string log)
    {
        const string sql =
            """
            update sites set log = @log, taken_at = null, status = case when status = 'building' then 'failed' else status end
            where id = @id
            """;

        return database.ExecuteAsync(sql, new { id, log });
    }
}
