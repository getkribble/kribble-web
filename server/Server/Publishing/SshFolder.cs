using Renci.SshNet;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// A folder on another server, over SFTP. Connects only when the server has the key from the settings.
/// </summary>
public sealed class SshFolder : IPublishFolder
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromMinutes(1);

    private readonly SftpClient client;
    private readonly string rootFolder;

    /// <summary>Folders that are known to exist, which saves requests for each file.</summary>
    private readonly HashSet<string> existingFolders = [];

    public SshFolder(TargetSettings settings, string rootFolder)
    {
        this.rootFolder = rootFolder;
        client = CreateClient(settings);
        try
        {
            client.Connect();
        }
        catch (Exception exception)
        {
            client.Dispose();
            throw new InvalidRequestException($"Connecting to {settings.Host} failed: {exception.Message}");
        }
    }

    private static SftpClient CreateClient(TargetSettings settings)
    {
        // The format of ssh-keyscan: the algorithm, the key, and an optional comment.
        var hostKeyParts = settings.HostKey.Split(' ');
        if (hostKeyParts.Length < 2)
        {
            throw new InvalidRequestException($"The HostKey of the target {settings.Name} must look like: ssh-ed25519 AAAA…");
        }

        var hostKeyAlgorithm = hostKeyParts[0];
        var hostKey = hostKeyParts[1];

        var passphrase = settings.Passphrase == "" ? null : settings.Passphrase;
        var keyFile = new PrivateKeyFile(settings.KeyFile, passphrase);
        var authentication = new PrivateKeyAuthenticationMethod(settings.User, keyFile);
        var connection = new Renci.SshNet.ConnectionInfo(settings.Host, settings.Port, settings.User, authentication)
        {
            Timeout = ConnectTimeout,
        };

        // A server has several keys, and sends the one for the requested algorithm.
        foreach (var algorithm in connection.HostKeyAlgorithms.Keys.ToList())
        {
            if (!UsesKeyOf(algorithm, hostKeyAlgorithm))
            {
                connection.HostKeyAlgorithms.Remove(algorithm);
            }
        }

        var client = new SftpClient(connection) { OperationTimeout = OperationTimeout };
        client.HostKeyReceived += (_, received) => received.CanTrust = Convert.ToBase64String(received.HostKey) == hostKey;

        return client;
    }

    /// <summary>
    /// The algorithm has the name of the key's kind, except for ssh-rsa keys, which sign
    /// with rsa-sha2-256 or rsa-sha2-512.
    /// </summary>
    private static bool UsesKeyOf(string algorithm, string keyKind)
    {
        if (keyKind == "ssh-rsa")
        {
            return algorithm.StartsWith("rsa-sha2-", StringComparison.Ordinal);
        }

        return algorithm == keyKind;
    }

    public bool IsEmpty()
    {
        return !client.Exists(rootFolder) || IsEmptyFolder(rootFolder);
    }

    public string? FindText(string path)
    {
        var file = GetFullPath(path);

        return client.Exists(file) ? client.ReadAllText(file) : null;
    }

    public void WriteFile(string path, Stream content)
    {
        var file = GetFullPath(path);
        var temporaryFile = file + ".new";
        CreateFolder(GetParent(file));
        client.UploadFile(content, temporaryFile, canOverride: true);
        try
        {
            client.RenameFile(temporaryFile, file, isPosix: true);
        }
        catch (NotSupportedException)
        {
            // Only OpenSSH can replace a file in one step.
            if (client.Exists(file))
            {
                client.DeleteFile(file);
            }

            client.RenameFile(temporaryFile, file);
        }
    }

    public void DeleteFile(string path)
    {
        var file = GetFullPath(path);
        if (!client.Exists(file))
        {
            return;
        }

        client.DeleteFile(file);

        // From the file's folder upwards, but never the root folder itself.
        var parentPath = GetParent(path);
        while (parentPath != "")
        {
            var parentFolder = GetFullPath(parentPath);
            if (!IsEmptyFolder(parentFolder))
            {
                return;
            }

            client.DeleteDirectory(parentFolder);
            parentPath = GetParent(parentPath);
        }
    }

    private bool IsEmptyFolder(string folder)
    {
        // SFTP also lists the folder itself and its parent.
        return client.ListDirectory(folder).All(entry => entry.Name is "." or "..");
    }

    private string GetFullPath(string path)
    {
        return $"{rootFolder}/{path}";
    }

    /// <summary>The parent folder of a path, or "" for a path without a slash.</summary>
    private static string GetParent(string path)
    {
        var lastSlash = path.LastIndexOf('/');

        return lastSlash < 0 ? "" : path[..lastSlash];
    }

    private void CreateFolder(string folder)
    {
        if (folder is "" or "." || existingFolders.Contains(folder))
        {
            return;
        }

        if (!client.Exists(folder))
        {
            CreateFolder(GetParent(folder));
            client.CreateDirectory(folder);
        }

        existingFolders.Add(folder);
    }

    public void Dispose()
    {
        client.Dispose();
    }
}
