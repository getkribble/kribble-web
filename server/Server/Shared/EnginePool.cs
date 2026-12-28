using System.Collections.Concurrent;
using System.Text.Json;

namespace Server.Shared;

/// <summary>
/// Runs up to <paramref name="maxProcesses"/> engines, each with one request at a time. A page that
/// takes too long to read therefore ends only its own engine, and the others go on.
/// </summary>
public sealed class EnginePool(Settings settings, int maxProcesses, TimeSpan maxAnswerTime, ILogger logger) : IDisposable
{
    private readonly SemaphoreSlim freePlaces = new(maxProcesses);
    private readonly ConcurrentStack<EngineProcess> waitingProcesses = [];

    public async Task<T> AskAsync<T>(string method, object parameters)
    {
        var result = await AskAsync(method, parameters);

        return result.Deserialize<T>(JsonSerializerOptions.Web)!;
    }

    public async Task<JsonElement> AskAsync(string method, object parameters)
    {
        var hasPlace = await freePlaces.WaitAsync(maxAnswerTime);
        if (!hasPlace)
        {
            throw new TimeoutException("All engines are busy.");
        }

        try
        {
            var process = TakeWaitingProcess() ?? EngineProcess.Start(settings, maxAnswerTime, logger);

            try
            {
                return await process.AskAsync(method, parameters);
            }
            finally
            {
                KeepOrEnd(process);
            }
        }
        finally
        {
            freePlaces.Release();
        }
    }

    private EngineProcess? TakeWaitingProcess()
    {
        while (waitingProcesses.TryPop(out var process))
        {
            if (!process.HasEnded)
            {
                return process;
            }

            process.Dispose();
        }

        return null;
    }

    private void KeepOrEnd(EngineProcess process)
    {
        if (process.HasEnded)
        {
            process.Dispose();
        }
        else
        {
            waitingProcesses.Push(process);
        }
    }

    public void Dispose()
    {
        foreach (var process in waitingProcesses)
        {
            process.Dispose();
        }
    }
}
