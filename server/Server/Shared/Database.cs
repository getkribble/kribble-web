using Dapper;
using Npgsql;

namespace Server.Shared;

/// <summary>
/// The database for one request, shared by all its repositories. Everything between
/// <see cref="BeginTransactionAsync"/> and <see cref="DatabaseTransaction.CommitAsync"/> is
/// one transaction. Outside of it, each query borrows a connection only for itself, because
/// a request can last for hours, like the live changes of an open page. Expected errors are thrown as <see cref="DuplicateKeyException"/> or
/// <see cref="BrokenReferenceException"/>, so services don't depend on Postgres.
/// </summary>
public sealed class Database(NpgsqlDataSource dataSource)
{
    private NpgsqlTransaction? transaction;

    public async Task<List<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        var rows = await RunAsync(connection => connection.QueryAsync<T>(sql, parameters, transaction));

        return rows.AsList();
    }

    /// <summary>Returns the default of the type (null, 0 or false) when there is no row.</summary>
    public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameters = null)
    {
        return RunAsync(connection => connection.QueryFirstOrDefaultAsync<T>(sql, parameters, transaction));
    }

    /// <summary>Returns the number of changed rows.</summary>
    public Task<int> ExecuteAsync(string sql, object? parameters = null)
    {
        return RunAsync(connection => connection.ExecuteAsync(sql, parameters, transaction));
    }

    private async Task<T> RunAsync<T>(Func<NpgsqlConnection, Task<T>> query)
    {
        try
        {
            if (transaction?.Connection is { } connectionOfTransaction)
            {
                return await query(connectionOfTransaction);
            }

            await using var connection = await dataSource.OpenConnectionAsync();

            return await query(connection);
        }
        catch (PostgresException exception) when (FindOwnException(exception) is { } ownException)
        {
            throw ownException;
        }
    }

    /// <summary>
    /// Use the result with <c>await using</c>: without a commit, the transaction is rolled back when it is disposed.
    /// </summary>
    public async Task<DatabaseTransaction> BeginTransactionAsync()
    {
        var connection = await dataSource.OpenConnectionAsync();
        transaction = await connection.BeginTransactionAsync();

        return new DatabaseTransaction(this, connection);
    }

    /// <summary>
    /// Takes a lock that works across all servers, until the result is disposed. Null when another one has it.
    /// </summary>
    public async Task<IAsyncDisposable?> TryLockAsync(string name)
    {
        const string sql = "select pg_try_advisory_lock(hashtextextended(@name, 0))";
        var connection = await dataSource.OpenConnectionAsync();
        var hasLock = await connection.QueryFirstAsync<bool>(sql, new { name });
        if (!hasLock)
        {
            await connection.DisposeAsync();

            return null;
        }

        return new DatabaseLock(connection, name);
    }

    /// <summary>Null for errors that no caller expects.</summary>
    private static Exception? FindOwnException(PostgresException exception)
    {
        return exception.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => new DuplicateKeyException(exception),
            PostgresErrorCodes.ForeignKeyViolation => new BrokenReferenceException(exception),
            _ => null,
        };
    }

    public sealed class DatabaseTransaction(Database database, NpgsqlConnection connection) : IAsyncDisposable
    {
        public Task CommitAsync()
        {
            return database.transaction!.CommitAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await database.transaction!.DisposeAsync();
            database.transaction = null;
            await connection.DisposeAsync();
        }
    }

    /// <summary>Postgres ties a lock to its connection, so it also ends when this server stops.</summary>
    private sealed class DatabaseLock(NpgsqlConnection connection, string name) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await connection.ExecuteAsync("select pg_advisory_unlock(hashtextextended(@name, 0))", new { name });
            await connection.DisposeAsync();
        }
    }
}
