using System.Text.Json;
using Server.Shared;

namespace Server.Live;

/// <summary>
/// A page was saved, moved or deleted. Path is its current path, Version is 0 for a
/// deletion, and By is the id of the user.
/// </summary>
public sealed record NoteChangedEvent(Guid SpaceId, string Path, int Version, Guid By);

/// <summary>
/// Sends changes to all servers with Postgres notifications. Inside a transaction,
/// Postgres sends them only after the commit.
/// </summary>
public sealed class NoteChangePublisher(Database database)
{
    public const string ChannelName = "changes";

    public Task PublishAsync(NoteChangedEvent change)
    {
        const string sql = "select pg_notify(@ChannelName, @json)";
        var json = JsonSerializer.Serialize(change, JsonSerializerOptions.Web);

        return database.ExecuteAsync(sql, new { ChannelName, json });
    }
}
