using System.Collections.Concurrent;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Npgsql;

namespace Server.Live;

public sealed class NoteChangeListener(NpgsqlDataSource dataSource, ILogger<NoteChangeListener> logger) : BackgroundService
{
    private const int MaxWaitingChanges = 100;

    /// <summary>Then the browser connects again, which checks whether the user still has access.</summary>
    private static readonly TimeSpan MaxSubscriptionTime = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<Channel<NoteChangedEvent>, Guid> subscriptions = new();

    /// <summary>
    /// The changes in a space from now on. The first event is "ready", which tells a
    /// reconnected browser to check for missed changes.
    /// </summary>
    public async IAsyncEnumerable<SseItem<NoteChangedEvent?>> SubscribeAsync(
        Guid spaceId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // A slow browser loses the oldest changes, which limits the memory for each connection.
        var options = new BoundedChannelOptions(MaxWaitingChanges) { FullMode = BoundedChannelFullMode.DropOldest };
        var channel = Channel.CreateBounded<NoteChangedEvent>(options);
        subscriptions[channel] = spaceId;
        await using var end = new Timer(_ => channel.Writer.TryComplete(), state: null, MaxSubscriptionTime, Timeout.InfiniteTimeSpan);
        try
        {
            yield return new SseItem<NoteChangedEvent?>(null, "ready");

            await foreach (var change in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return new SseItem<NoteChangedEvent?>(change, "note");
            }
        }
        finally
        {
            subscriptions.TryRemove(channel, out _);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is NpgsqlException or IOException)
            {
                logger.LogWarning(exception, "Lost the connection for live changes; trying again");
                await Task.Delay(ReconnectDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Listens until the server stops or the connection breaks. Both end with an exception.</summary>
    private async Task ListenAsync(CancellationToken stoppingToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(stoppingToken);
        connection.Notification += (_, notification) => SendToSubscribers(notification.Payload);

        await using var command = new NpgsqlCommand($"listen {NoteChangePublisher.ChannelName}", connection);
        await command.ExecuteNonQueryAsync(stoppingToken);

        while (true)
        {
            await connection.WaitAsync(stoppingToken);
        }
    }

    private void SendToSubscribers(string json)
    {
        var change = JsonSerializer.Deserialize<NoteChangedEvent>(json, JsonSerializerOptions.Web)!;
        foreach (var (channel, spaceId) in subscriptions)
        {
            if (spaceId == change.SpaceId)
            {
                channel.Writer.TryWrite(change);
            }
        }
    }
}
