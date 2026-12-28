using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Server.GitSync;

/// <summary>
/// A file of a commit. Path is relative to the requested folder, and BlobHash is git's hash of the content.
/// </summary>
public sealed record GitFile(string Path, string BlobHash);

/// <summary>Subject is the first line of the commit message.</summary>
public sealed record GitCommitInfo(string Author, string Subject);

/// <summary>A file that a commit writes, or deletes when Content is null. Path is relative to the repository.</summary>
public sealed record GitFileChange(string Path, byte[]? Content);

public sealed record GitIdentity(string Name, string Email);

/// <summary>The git host rejected a push, because the branch has commits that weren't fetched yet.</summary>
public sealed class PushRejectedException() : Exception("Someone pushed to the branch meanwhile.");

/// <summary>
/// The server's partial clone of a repository, with the newest commits and their file
/// lists. The contents of files (blobs) are only fetched on demand. Files are never
/// checked out, so links or scripts in a repository have no effect on the server.
/// </summary>
public sealed class GitClone
{
    /// <summary>The number of commits that are fetched, and searched for the last change of a file.</summary>
    private const int Depth = 50;

    private readonly string cloneFolder;
    private readonly string address;
    private readonly string token;

    private GitClone(string cloneFolder, string address, string token)
    {
        this.cloneFolder = cloneFolder;
        this.address = address;
        this.token = token;
    }

    /// <summary>Opens the clone, and creates an empty one the first time.</summary>
    /// <param name="parentFolder">Contains the clones of all repositories.</param>
    public static async Task<GitClone> OpenAsync(string parentFolder, string address, string token)
    {
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address.ToLowerInvariant())))[..32];
        var clone = new GitClone(Path.Combine(parentFolder, name), address, token);
        if (!File.Exists(Path.Combine(clone.cloneFolder, "HEAD")))
        {
            Directory.CreateDirectory(clone.cloneFolder);
            await clone.RunLocalAsync("init", "--bare", "--quiet", clone.cloneFolder);
        }

        return clone;
    }

    // ---- git host ----

    public async Task<List<string>> GetBranchNamesAsync()
    {
        const string prefix = "refs/heads/";
        var output = await RunRemoteAsync(input: null, "ls-remote", "--heads", GitProcess.RemoteName);

        return ToText(output)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line[(line.IndexOf('\t') + 1)..])
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(name => name[prefix.Length..])
            .ToList();
    }

    /// <summary>The default branch of the repository.</summary>
    public async Task<string> GetDefaultBranchAsync()
    {
        const string prefix = "ref: refs/heads/";
        var output = ToText(await RunRemoteAsync(input: null, "ls-remote", "--symref", GitProcess.RemoteName, "HEAD"));
        var line = output.Split('\n').FirstOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal));
        if (line is null)
        {
            throw new GitException("The repository is empty or has no default branch. Enter a branch name.");
        }

        return line[prefix.Length..line.IndexOf('\t')];
    }

    /// <summary>Fetches a branch, and returns its newest commit. Null when there is no such branch.</summary>
    public async Task<string?> FetchBranchAsync(string branch)
    {
        var trackingRef = $"refs/remotes/{GitProcess.RemoteName}/{branch}";
        try
        {
            await RunRemoteAsync(
                input: null, "fetch", "--quiet", "--no-tags", $"--depth={Depth}", "--filter=blob:none", GitProcess.RemoteName, $"+refs/heads/{branch}:{trackingRef}");
        }
        catch (GitException exception) when (exception.Message.Contains("couldn't find remote ref"))
        {
            return null;
        }

        return ToText(await RunLocalAsync("rev-parse", trackingRef)).Trim();
    }

    /// <summary>Pushes a local commit to a branch, which may be a new one.</summary>
    public async Task PushAsync(string commit, string branch)
    {
        try
        {
            await RunRemoteAsync(input: null, "push", "--quiet", GitProcess.RemoteName, $"{commit}:refs/heads/{branch}");
        }
        catch (GitException exception) when (exception.Message.Contains("(fetch first)") || exception.Message.Contains("(non-fast-forward)"))
        {
            throw new PushRejectedException();
        }
    }

    // ---- reading ----

    /// <summary>The files in a folder of a commit, and in its subfolders. Links and submodules are left out.</summary>
    public async Task<List<GitFile>> GetFilesAsync(string commit, string repositoryFolder)
    {
        const string executableFile = "100755";
        const string ordinaryFile = "100644";
        var output = ToText(await RunLocalAsync("ls-tree", "-r", "-z", "--full-tree", GetTreeRevision(commit, repositoryFolder)));

        var files = new List<GitFile>();
        foreach (var line in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            // "100644 blob 3b18e5…<tab>guides/quests.md"
            var tab = line.IndexOf('\t');
            var facts = line[..tab].Split(' ');
            if (facts[0] is ordinaryFile or executableFile)
            {
                files.Add(new GitFile(line[(tab + 1)..], facts[2]));
            }
        }

        return files;
    }

    /// <summary>The empty folder is the whole repository.</summary>
    public async Task<bool> HasFolderAsync(string commit, string repositoryFolder)
    {
        try
        {
            var type = await RunLocalAsync("cat-file", "-t", GetTreeRevision(commit, repositoryFolder));

            return ToText(type).Trim() == (repositoryFolder == "" ? "commit" : "tree");
        }
        catch (GitException)
        {
            return false;
        }
    }

    private static string GetTreeRevision(string commit, string repositoryFolder)
    {
        return repositoryFolder == "" ? commit : $"{commit}:{repositoryFolder}";
    }

    public async Task<bool> HasCommitAsync(string commit)
    {
        try
        {
            await RunLocalAsync("cat-file", "-e", commit + "^{commit}");

            return true;
        }
        catch (GitException)
        {
            return false;
        }
    }

    /// <summary>
    /// The old path of each page that was renamed between the commits, by its new path.
    /// Git detects a rename when at least half of the text is the same.
    /// </summary>
    public async Task<Dictionary<string, string>> GetRenamesAsync(string oldCommit, string newCommit, string repositoryFolder)
    {
        const string onlyPages = ":(icase)*.md";
        var output = await RunRemoteAsync(
            input: null, "diff-tree", "-r", "-z", "--find-renames", "--diff-filter=R", "--name-status",
            GetTreeRevision(oldCommit, repositoryFolder), GetTreeRevision(newCommit, repositoryFolder), "--", onlyPages);

        // R087, the old path, the new path, and so on.
        var parts = ToText(output).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var renames = new Dictionary<string, string>();
        for (var index = 0; index + 2 < parts.Length; index += 3)
        {
            renames[parts[index + 2]] = parts[index + 1];
        }

        return renames;
    }

    /// <summary>
    /// The last commit that changed each file, by the path in the repository. Contains only files
    /// that changed after <paramref name="oldCommit"/>, or for "" in any commit of the clone.
    /// </summary>
    public async Task<Dictionary<string, GitCommitInfo>> GetLastCommitsAsync(string oldCommit, string newCommit)
    {
        var commitRange = oldCommit == "" ? newCommit : $"{oldCommit}..{newCommit}";

        // With -m, a merge lists the files that it brought in. The oldest commit of a
        // shallow clone is left out, because it would list every file of the repository.
        var output = await RunLocalAsync(
            "-c", "log.showRoot=false", "log", "-z", "-m", "--first-parent", "--name-only", "--format=%x01%an%x02%s", commitRange);

        var commits = new Dictionary<string, GitCommitInfo>();
        foreach (var part in ToText(output).Split('\x01', StringSplitOptions.RemoveEmptyEntries))
        {
            var pieces = part.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var description = pieces[0].Split('\x02');
            var commit = new GitCommitInfo(description[0], description[1]);
            foreach (var path in pieces[1..])
            {
                // The newest commit comes first.
                commits.TryAdd(path.TrimStart('\n'), commit);
            }
        }

        return commits;
    }

    /// <summary>Fetches missing blobs in one request. Reading them would fetch each one separately.</summary>
    public async Task FetchBlobsAsync(IEnumerable<string> blobHashes)
    {
        var list = string.Join('\n', blobHashes.Distinct());
        if (list == "")
        {
            return;
        }

        await RunRemoteAsync(
            Encoding.ASCII.GetBytes(list + "\n"),
            "-c", "fetch.negotiationAlgorithm=noop", "fetch", "--quiet", "--no-tags", "--no-write-fetch-head",
            "--recurse-submodules=no", "--filter=blob:none", GitProcess.RemoteName, "--stdin");
    }

    /// <summary>
    /// The size of each blob in bytes, by its hash. Fetch missing blobs with <see cref="FetchBlobsAsync"/> first.
    /// </summary>
    public async Task<Dictionary<string, long>> GetBlobSizesAsync(IEnumerable<string> blobHashes)
    {
        var list = string.Join('\n', blobHashes.Distinct());
        var sizes = new Dictionary<string, long>();
        if (list == "")
        {
            return sizes;
        }

        var output = await RunRemoteAsync(Encoding.ASCII.GetBytes(list + "\n"), "cat-file", "--batch-check=%(objectname) %(objectsize)");
        foreach (var line in ToText(output).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var facts = line.Split(' ');
            if (facts[1] == "missing")
            {
                throw new GitException($"The git host doesn't have {facts[0]}.");
            }

            sizes[facts[0]] = long.Parse(facts[1], CultureInfo.InvariantCulture);
        }

        return sizes;
    }

    /// <summary>The blobs by their hash. Check their sizes first, because all of them are loaded into memory.</summary>
    public async Task<Dictionary<string, byte[]>> ReadBlobsAsync(IEnumerable<string> blobHashes)
    {
        var list = string.Join('\n', blobHashes.Distinct());
        var blobs = new Dictionary<string, byte[]>();
        if (list == "")
        {
            return blobs;
        }

        var output = await RunRemoteAsync(Encoding.ASCII.GetBytes(list + "\n"), "cat-file", "--batch");
        var position = 0;
        while (position < output.Length)
        {
            // "3b18e5… blob 11", the content, and a line break
            var lineEnd = Array.IndexOf(output, (byte)'\n', position);
            var facts = Encoding.ASCII.GetString(output, position, lineEnd - position).Split(' ');
            if (facts.Length < 3)
            {
                throw new GitException($"The git host doesn't have {facts[0]}.");
            }

            var size = int.Parse(facts[2], CultureInfo.InvariantCulture);
            var start = lineEnd + 1;
            blobs[facts[0]] = output[start..(start + size)];
            position = start + size + 1;
        }

        return blobs;
    }

    // ---- commits ----

    /// <summary>
    /// Creates a local commit after <paramref name="parent"/>. <see cref="PushAsync"/> sends it to the git host.
    /// </summary>
    /// <param name="authoredAt">When the author made the changes, in UTC. The commit can be later.</param>
    public async Task<string> CreateCommitAsync(
        string parent, IEnumerable<GitFileChange> changes, string message, GitIdentity author, DateTime authoredAt)
    {
        var temporaryRef = "refs/temporary/" + Guid.NewGuid().ToString("n");
        var authorTime = new DateTimeOffset(authoredAt).ToUnixTimeSeconds();
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var input = new MemoryStream();
        Write(input, $"commit {temporaryRef}\n");
        Write(input, $"author {FormatIdentity(author)} {authorTime} +0000\n");
        Write(input, $"committer {FormatIdentity(author)} {time} +0000\n");
        WriteData(input, Encoding.UTF8.GetBytes(message));
        Write(input, $"from {parent}\n");

        // Deletions come first. Otherwise they could remove a new file at the same place.
        foreach (var change in changes.OrderBy(change => change.Content is not null))
        {
            if (change.Content is null)
            {
                Write(input, $"D {Quote(change.Path)}\n");
            }
            else
            {
                Write(input, $"M 100644 inline {Quote(change.Path)}\n");
                WriteData(input, change.Content);
            }
        }

        Write(input, "done\n");
        await RunRemoteAsync(input.ToArray(), "fast-import", "--quiet", "--done");
        var commit = ToText(await RunLocalAsync("rev-parse", temporaryRef)).Trim();
        await RunLocalAsync("update-ref", "-d", temporaryRef);

        return commit;
    }

    private static void Write(Stream stream, string text)
    {
        stream.Write(Encoding.UTF8.GetBytes(text));
    }

    private static void WriteData(Stream stream, byte[] data)
    {
        Write(stream, $"data {data.Length}\n");
        stream.Write(data);
        Write(stream, "\n");
    }

    private static string Quote(string path)
    {
        return '"' + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + '"';
    }

    /// <summary>"Name &lt;email&gt;", without characters that would end one of them early.</summary>
    private static string FormatIdentity(GitIdentity person)
    {
        return $"{Clean(person.Name)} <{Clean(person.Email)}>";
    }

    private static string Clean(string text)
    {
        return new string(text.Where(character => character is not ('<' or '>') && !char.IsControl(character)).ToArray()).Trim();
    }

    // ---- git commands ----

    /// <summary>For commands that need no access to the git host.</summary>
    private Task<byte[]> RunLocalAsync(params string[] arguments)
    {
        return GitProcess.RunAsync(cloneFolder, address, token: "", arguments);
    }

    /// <summary>For commands that can access the git host, for example to fetch missing blobs.</summary>
    private Task<byte[]> RunRemoteAsync(byte[]? input, params string[] arguments)
    {
        return GitProcess.RunAsync(cloneFolder, address, token, arguments, input);
    }

    private static string ToText(byte[] output)
    {
        return Encoding.UTF8.GetString(output);
    }
}
