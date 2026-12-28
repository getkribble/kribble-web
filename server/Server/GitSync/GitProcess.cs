using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Server.Shared;

namespace Server.GitSync;

/// <summary>Git failed. The message is git's own output.</summary>
public sealed class GitException(string message) : Exception(message);

/// <summary>Runs the program git, without the settings of the computer or its users.</summary>
public static class GitProcess
{
    public const string RemoteName = "origin";

    /// <summary>Long enough for the first fetch of a very large repository.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Outputs are kept in memory. This is enough for the list of a million files, and prevents that a
    /// repository with an endless one stops the server.
    /// </summary>
    private const int MaxOutputSize = 200 * 1024 * 1024;

    /// <summary>Runs git and returns its output. Throws a <see cref="GitException"/> when it fails.</summary>
    /// <param name="cloneFolder">The clone on this server.</param>
    /// <param name="address">The address of the repository at the git host.</param>
    /// <param name="token">For the git host, or "" for local commands.</param>
    /// <param name="input">The standard input, or null for none.</param>
    public static async Task<byte[]> RunAsync(string cloneFolder, string address, string token, IEnumerable<string> arguments, byte[]? input = null)
    {
        using var process = Start(cloneFolder, address, token, arguments);
        var readOutput = ReadOutputAsync(process);
        var readErrors = process.StandardError.ReadToEndAsync();
        try
        {
            // While the output is read, because otherwise both processes could block.
            await WriteInputAsync(process, input ?? []);
            await process.WaitForExitAsync().WaitAsync(Timeout);
        }
        catch (TimeoutException)
        {
            process.Kill(entireProcessTree: true);

            throw new GitException($"It took longer than {Timeout.TotalMinutes} minutes.");
        }

        var output = await readOutput;
        var errors = await readErrors;
        if (process.ExitCode != 0)
        {
            throw new GitException(errors.Trim());
        }

        return output;
    }

    private static async Task<byte[]> ReadOutputAsync(Process process)
    {
        var output = new MemoryStream();
        var buffer = new byte[81920];
        while (await process.StandardOutput.BaseStream.ReadAsync(buffer) is var size and > 0)
        {
            output.Write(buffer, 0, size);
            if (output.Length > MaxOutputSize)
            {
                process.Kill(entireProcessTree: true);

                throw new GitException("The folder has too many files, or too much text has changed at once.");
            }
        }

        return output.ToArray();
    }

    private static async Task WriteInputAsync(Process process, byte[] input)
    {
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // Git ended before it read all input, and reports the reason itself.
        }
    }

    private static Process Start(string cloneFolder, string address, string token, IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo("git", ["--git-dir", cloneFolder, .. arguments])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };

        var scheme = new Uri(address).Scheme;
        var settings = new Dictionary<string, string>
        {
            // These mark the clone as partial, so that git fetches missing blobs from the remote.
            [$"remote.{RemoteName}.url"] = address,
            [$"remote.{RemoteName}.promisor"] = "true",
            [$"remote.{RemoteName}.partialclonefilter"] = "blob:none",

            // Only the protocol of the address, and no redirects, so that the token isn't sent elsewhere.
            ["protocol.allow"] = "never",
            [$"protocol.{scheme}.allow"] = "always",
            ["http.followRedirects"] = "false",
            ["credential.helper"] = "",
            ["safe.directory"] = "*",
            ["gc.autoDetach"] = "false",
            ["maintenance.autoDetach"] = "false",
        };
        if (token != "")
        {
            // GitHub and Gitea take the token as the password, with any user name.
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes("token:" + token));
            settings[$"http.{address}.extraHeader"] = "Authorization: Basic " + credentials;
        }

        // A server that was started from a git hook has variables for that repository.
        var environment = startInfo.Environment;
        foreach (var name in environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            environment.Remove(name);
        }

        // In the environment, because command line arguments are visible to all users of the computer.
        environment["GIT_CONFIG_COUNT"] = settings.Count.ToString();
        foreach (var (index, (name, value)) in settings.Index())
        {
            environment[$"GIT_CONFIG_KEY_{index}"] = name;
            environment[$"GIT_CONFIG_VALUE_{index}"] = value;
        }

        environment["GIT_CONFIG_NOSYSTEM"] = "1";
        environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        environment["GIT_TERMINAL_PROMPT"] = "0";

        // The messages are searched for English words.
        environment["LC_ALL"] = "C";

        try
        {
            return Process.Start(startInfo)!;
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("Git isn't installed on this server.", exception);
        }
    }
}
