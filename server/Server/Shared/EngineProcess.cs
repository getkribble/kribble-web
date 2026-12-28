using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Server.Shared;

/// <summary>
/// One running engine, which answers one request at a time. Each line of its input is a request, and each
/// line of its output an answer. The other side is in cli/src/serve.ts.
/// </summary>
public sealed class EngineProcess : IDisposable
{
    /// <summary>Keeps accented letters as they are. The default writes six characters for each.</summary>
    private static readonly JsonSerializerOptions RequestOptions = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const int MaxMemoryInMegabytes = 1024;

    private readonly Process process;
    private readonly TimeSpan maxAnswerTime;
    private bool hasFailed;

    private EngineProcess(Process process, TimeSpan maxAnswerTime, ILogger logger)
    {
        this.process = process;
        this.maxAnswerTime = maxAnswerTime;
        process.ErrorDataReceived += (_, message) =>
        {
            if (message.Data is not null)
            {
                logger.LogWarning("Engine: {Message}", message.Data);
            }
        };
        process.BeginErrorReadLine();
    }

    /// <summary>True when the engine can't answer any more, and has to be started again.</summary>
    public bool HasEnded => hasFailed || process.HasExited;

    /// <param name="maxAnswerTime">An engine that takes longer for an answer is ended.</param>
    public static EngineProcess Start(Settings settings, TimeSpan maxAnswerTime, ILogger logger)
    {
        if (!File.Exists(settings.Engine))
        {
            throw new InvalidOperationException($"The engine wasn't found at \"{settings.Engine}\". Set Engine to its path.");
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var startInfo = new ProcessStartInfo(settings.NodeProgram, [$"--max-old-space-size={MaxMemoryInMegabytes}", settings.Engine, "serve"])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        ProcessEnvironment.RemoveSecrets(startInfo);

        // Read by cli/src/blocks.ts. An empty value prevents the engine from looking for blocks elsewhere.
        startInfo.Environment[Product.Current.Command.ToUpperInvariant() + "_BLOCKS"] = settings.BlocksFolder;

        try
        {
            return new EngineProcess(Process.Start(startInfo)!, maxAnswerTime, logger);
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException($"Node wasn't found at \"{settings.NodeProgram}\". Set NodeProgram to its path.", exception);
        }
    }

    public async Task<JsonElement> AskAsync(string method, object parameters)
    {
        try
        {
            return await SendAndReadAnswerAsync(method, parameters).WaitAsync(maxAnswerTime);
        }
        catch (Exception exception) when (exception is not EngineException)
        {
            hasFailed = true;

            throw;
        }
    }

    private async Task<JsonElement> SendAndReadAnswerAsync(string method, object parameters)
    {
        const int anyId = 1; // for clients that send several requests at once
        var request = JsonSerializer.Serialize(new { id = anyId, method, @params = parameters }, RequestOptions);
        await process.StandardInput.WriteAsync(request);
        await process.StandardInput.WriteAsync('\n');
        await process.StandardInput.FlushAsync();

        var line = await process.StandardOutput.ReadLineAsync()
            ?? throw new EngineEndedException();
        var answer = JsonSerializer.Deserialize<Answer>(line, JsonSerializerOptions.Web)!;

        return answer.Error is null ? answer.Result : throw new EngineException(answer.Error);
    }

    public void Dispose()
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // The engine ended already.
        }

        process.Dispose();
    }

    private sealed record Answer(JsonElement Result, string? Error);
}

/// <summary>The engine ended before it answered, for example because it ran out of memory.</summary>
public sealed class EngineEndedException() : Exception("The engine ended before it answered.");

/// <summary>The engine couldn't handle a request. The message is the engine's own.</summary>
public sealed class EngineException(string message) : Exception(message);
