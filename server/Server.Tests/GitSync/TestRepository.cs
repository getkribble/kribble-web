using System.Diagnostics;
using System.Text;

namespace Server.Tests.GitSync;

/// <summary>A bare repository in place of a git host, and a developer's clone of it. Both are local folders.</summary>
public sealed class TestRepository
{
    public const string Author = "Dora Developer";

    /// <summary>Without a byte order mark, which would change the file in git.</summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string hostFolder;
    private readonly string workFolder;

    public TestRepository(string parentFolder, string name)
    {
        Name = name;
        hostFolder = Path.Combine(parentFolder, name + ".git");
        workFolder = Path.Combine(parentFolder, name + "-work");
        Run(parentFolder, "init", "--quiet", "--bare", "--initial-branch=main", hostFolder);

        // GitHub and Gitea allow these too.
        Run(hostFolder, "config", "uploadpack.allowFilter", "true");
        Run(hostFolder, "config", "uploadpack.allowAnySHA1InWant", "true");

        Run(parentFolder, "clone", "--quiet", hostFolder, workFolder);
        Run(workFolder, "config", "core.autocrlf", "false");
        Run(workFolder, "config", "core.symlinks", "false");
        Run(workFolder, "checkout", "--quiet", "-B", "main");
    }

    public string Name { get; }

    public string HostFolder => hostFolder;

    /// <summary>Pushes one commit that writes files, or deletes those whose text is null.</summary>
    public void Push(string message, Dictionary<string, string?> files, string branch = "main")
    {
        foreach (var (path, text) in files)
        {
            var file = Path.Combine(workFolder, path);
            if (text is null)
            {
                File.Delete(file);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text, Utf8);
            }
        }

        CommitAndPush(message, branch);
    }

    public void Push(string message, string path, string? text, bool force = false)
    {
        if (force)
        {
            // Allows the forced push below to drop commits that the host has.
            RunHere("push", "--quiet", "--force", "origin", "HEAD:refs/heads/main");
        }

        Push(message, new Dictionary<string, string?> { [path] = text });
    }

    public void PushBytes(string message, string path, byte[] content)
    {
        var file = Path.Combine(workFolder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
        CommitAndPush(message, "main");
    }

    /// <summary>Renames a file, and changes its text unless it is null.</summary>
    public void PushRename(string from, string to, string? newText = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(workFolder, to))!);
        RunHere("mv", from, to);
        Push($"Rename {from}", newText is null ? [] : new Dictionary<string, string?> { [to] = newText });
    }

    public void CommitAndPush(string message, string branch)
    {
        RunHere("add", "--all");
        RunHere("commit", "--quiet", "--allow-empty", "-m", message);
        RunHere("push", "--quiet", "origin", $"HEAD:refs/heads/{branch}");
    }

    public void Pull()
    {
        RunHere("pull", "--quiet", "--ff-only", "origin", "main");
    }

    public string RunHere(params string[] arguments)
    {
        return Run(workFolder, arguments);
    }

    public string RunAtHost(params string[] arguments)
    {
        return Run(hostFolder, arguments);
    }

    public string Read(string path, string branch = "main")
    {
        return RunAtHost("show", $"{branch}:{path}");
    }

    public string[] GetPaths(string branch = "main")
    {
        return RunAtHost("-c", "core.quotePath=false", "ls-tree", "-r", "--name-only", branch).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Run(string folder, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git", ["-c", $"user.name={Author}", "-c", "user.email=dora@example.com", .. arguments])
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8,
        };
        startInfo.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        startInfo.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        using var process = Process.Start(startInfo)!;
        var readErrors = process.StandardError.ReadToEndAsync();

        // The process's own reader would remove a byte order mark.
        var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {readErrors.Result}");

        return Utf8.GetString(output.ToArray());
    }
}
