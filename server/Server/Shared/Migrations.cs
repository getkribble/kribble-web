using System.Reflection;
using Dapper;
using Npgsql;

namespace Server.Shared;

/// <summary>
/// Updates the database when the server starts. The migrations are the .sql files in Migrations;
/// each runs once, in the order of the names. A released migration must never be edited.
/// </summary>
public static class Migrations
{
    // An arbitrary number, which has to be the same for all servers.
    private const long LockId = 7_240_115;

    private sealed record Migration(string Name, string Sql);

    public static async Task RunAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // Servers that start at the same time wait for each other.
        await connection.ExecuteAsync("select pg_advisory_xact_lock(@LockId)", new { LockId }, transaction);
        await connection.ExecuteAsync(
            "create table if not exists migrations (name text primary key, run_at timestamptz not null default now())",
            transaction: transaction);

        var finishedNames = await connection.QueryAsync<string>("select name from migrations", transaction: transaction);
        var finishedMigrations = finishedNames.ToHashSet();
        foreach (var migration in GetMigrations())
        {
            if (finishedMigrations.Contains(migration.Name))
            {
                continue;
            }

            await connection.ExecuteAsync(migration.Sql, transaction: transaction);
            await connection.ExecuteAsync("insert into migrations (name) values (@Name)", new { migration.Name }, transaction);
        }

        await transaction.CommitAsync();

        // Npgsql read the types when it connected, before the migrations could add some.
        await connection.ReloadTypesAsync();
    }

    private static List<Migration> GetMigrations()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var migrations = new List<Migration>();

        // The name format is Server.Shared.Migrations.001_start.sql.
        foreach (var resourceName in assembly.GetManifestResourceNames().Order())
        {
            if (!resourceName.EndsWith(".sql"))
            {
                continue;
            }

            var name = resourceName.Split('.')[^2];
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resourceName)!);
            migrations.Add(new Migration(name, reader.ReadToEnd()));
        }

        return migrations;
    }
}
