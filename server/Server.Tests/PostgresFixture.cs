using Npgsql;
using Server.Shared;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Server.Tests.PostgresFixture))]

namespace Server.Tests;

/// <summary>
/// One Postgres container for all tests. Each test class gets its own copy of an empty,
/// migrated database, so classes can run in parallel.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string TemplateDatabase = "template_notes";

    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:16-alpine")
        // Faster settings, because the data doesn't have to survive a crash.
        .WithCommand("-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off", "-c", "max_connections=500")
        .Build();

    /// <summary>Postgres can't copy a template twice at the same time.</summary>
    private readonly SemaphoreSlim copyLock = new(1);

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        await Execute($"create database {TemplateDatabase}");

        // Without pooling, because Postgres can't copy a database that has an open connection.
        await using var dataSource = NpgsqlDataSource.Create(GetConnectionString(TemplateDatabase) + ";Pooling=false");
        await Migrations.RunAsync(dataSource);
    }

    /// <summary>Creates a migrated database and returns its connection string.</summary>
    public async Task<string> CreateDatabase()
    {
        var name = "test_" + Guid.NewGuid().ToString("n");
        await copyLock.WaitAsync();
        try
        {
            await Execute($"create database {name} template {TemplateDatabase}");
        }
        finally
        {
            copyLock.Release();
        }

        return GetConnectionString(name);
    }

    /// <summary>
    /// Makes a backup with pg_dump and restores it as a new database. Returns the
    /// connection string of the new database.
    /// </summary>
    public async Task<string> RestoreBackup(string connectionString)
    {
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        var restoredDatabase = database + "_restored";
        await Execute($"create database {restoredDatabase}");

        var command = $"pg_dump -U postgres {database} | psql -U postgres -q -v ON_ERROR_STOP=1 {restoredDatabase}";
        var result = await container.ExecAsync(["sh", "-c", command]);
        Assert.True(result.ExitCode == 0, result.Stderr);

        return GetConnectionString(restoredDatabase);
    }

    private string GetConnectionString(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = database };

        return builder.ConnectionString;
    }

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public ValueTask DisposeAsync()
    {
        return container.DisposeAsync();
    }
}
