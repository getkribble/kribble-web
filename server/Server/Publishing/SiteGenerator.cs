using System.Diagnostics;
using System.Text;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Makes a website of the content that the engine wrote. A generator is a folder with a
/// build.mjs, such as generators/vitepress. Another one only needs an entry in the settings.
/// </summary>
public sealed class SiteGenerator
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private readonly string folder;
    private readonly string buildScript;
    private readonly string nodeProgram;

    public SiteGenerator(GeneratorSettings settings, string nodeProgram)
    {
        if (settings.Name == "" || settings.Folder == "")
        {
            throw new InvalidOperationException("Every generator needs a Name and a Folder in the settings.");
        }

        Name = settings.Name;
        folder = Path.GetFullPath(settings.Folder);
        buildScript = Path.Combine(folder, "build.mjs");
        this.nodeProgram = nodeProgram;

        if (!File.Exists(buildScript))
        {
            throw new InvalidOperationException($"The generator {Name} has no build.mjs in {folder}.");
        }
    }

    public string Name { get; }

    /// <summary>
    /// Writes the website into <paramref name="targetFolder"/> and returns the generator's log.
    /// When it fails, the exception has the log.
    /// </summary>
    public async Task<string> GenerateAsync(string contentFolder, string targetFolder, CancellationToken stoppingToken)
    {
        using var process = Process.Start(CreateStartInfo(contentFolder, targetFolder))!;
        var readOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var readErrorOutput = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            stoppingToken.ThrowIfCancellationRequested();
            throw new InvalidRequestException($"Building took longer than {Timeout.TotalMinutes} minutes.");
        }

        var output = await readOutput;
        var errorOutput = await readErrorOutput;
        var log = (output + errorOutput).Trim();
        if (process.ExitCode != 0)
        {
            throw new InvalidRequestException(log);
        }

        if (!Directory.Exists(targetFolder))
        {
            throw new InvalidRequestException("The site generator ended without writing a site. It printed: " + log);
        }

        return log;
    }

    private ProcessStartInfo CreateStartInfo(string contentFolder, string targetFolder)
    {
        var startInfo = new ProcessStartInfo(nodeProgram, [buildScript, contentFolder, targetFolder])
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        ProcessEnvironment.RemoveSecrets(startInfo);

        // The log is shown in the browser, which doesn't interpret colour codes.
        startInfo.Environment["NO_COLOR"] = "1";

        return startInfo;
    }
}
