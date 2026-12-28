using Server.Shared;

namespace Server.WordExport;

/// <summary>
/// A Word document that is filled in with a page. Fields are the names of the values that
/// users enter, such as a document number.
/// </summary>
public sealed record Template
{
    // Not a positional record, because Dapper can't pass an array to a constructor.
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string[] Fields { get; init; }
}

public sealed class TemplateRepository(Database database)
{
    private const string SelectTemplates =
        "select t.id, t.name, t.fields from templates t join teams on teams.id = t.team_id where teams.slug = @teamSlug";

    public Task<List<Template>> GetTemplatesAsync(string teamSlug)
    {
        return database.QueryAsync<Template>($"{SelectTemplates} order by lower(t.name)", new { teamSlug });
    }

    /// <summary>Throws a 404 when the team has no such template.</summary>
    public async Task<Template> GetTemplateAsync(string teamSlug, Guid id)
    {
        var template = await database.QueryFirstOrDefaultAsync<Template>($"{SelectTemplates} and t.id = @id", new { teamSlug, id });

        return template ?? throw TemplateNotFound();
    }

    public async Task<byte[]> GetTemplateContentAsync(Guid id)
    {
        var content = await database.QueryFirstOrDefaultAsync<byte[]>("select file from templates where id = @id", new { id });

        return content ?? throw TemplateNotFound();
    }

    private static NotFoundException TemplateNotFound()
    {
        return new NotFoundException("This template no longer exists.");
    }

    /// <summary>Replaces a template of the team with the same name.</summary>
    public Task AddOrReplaceTemplateAsync(Guid teamId, string name, string[] fields, byte[] content)
    {
        const string sql =
            """
            insert into templates (id, team_id, name, fields, file) values (@id, @teamId, @name, @fields, @content)
            on conflict (team_id, name) do update set fields = excluded.fields, file = excluded.file, created_at = now()
            """;

        return database.ExecuteAsync(sql, new { id = Guid.CreateVersion7(), teamId, name, fields, content });
    }

    public Task DeleteTemplateAsync(Guid teamId, Guid id)
    {
        return database.ExecuteAsync("delete from templates where team_id = @teamId and id = @id", new { teamId, id });
    }
}
