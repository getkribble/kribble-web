using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Server.Search;
using Server.Shared;

namespace Server.Tests;

public sealed class BackupTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_backup_can_be_restored_with_its_pages()
    {
        var database = await postgres.CreateDatabase();
        await using var dataSource = NpgsqlDataSource.Create(database);
        await new SearchIndex(dataSource, Options.Create(new Settings()), NullLogger<SearchIndex>.Instance).UpdateAsync();
        await Query(database,
            """
            insert into spaces (id, slug, name, team_id) select gen_random_uuid(), 'docs', 'Docs', id from teams;
            insert into notes (id, space_id, path, text, title, body, version)
            select gen_random_uuid(), id, 'a.md', '# Quests', 'Quests', 'About quests.', 1 from spaces;
            """);

        var restoredDatabase = await postgres.RestoreBackup(database);
        var title = await Query(restoredDatabase, "select title from notes where words @@ to_tsquery('english', 'quest')");
        Assert.Equal("Quests", title);
    }

    private static async Task<object?> Query(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
