using System.Security.Cryptography;
using System.Text.Json;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Publishes each site into its own folder for a web server, on this server or over SSH. A
/// manifest in the folder lists the published files. Only those are ever deleted, and a folder
/// with files but no manifest is refused, so that a wrong setting can't delete other files.
/// </summary>
public sealed class FolderTarget(TargetSettings settings) : ISiteTarget
{
    public const string ManifestFileName = ".published.json";

    /// <summary>
    /// The site of a folder, and the hash of each file by its path. The property names
    /// are part of existing files, so they can't change.
    /// </summary>
    private sealed record Manifest(Guid Site, Dictionary<string, string> Files);

    /// <summary>For a file that is being written, whose contents can be old or new.</summary>
    private const string UnknownHash = "";

    public Task<string> GetAddressAsync(Site site, CancellationToken cancellationToken)
    {
        return Task.FromResult(settings.GetSiteAddress(site.Slug));
    }

    // File access and SFTP are synchronous, so both methods run on another thread.
    public Task PublishAsync(Site site, string buildFolder, CancellationToken cancellationToken)
    {
        return Task.Run(() => Publish(site, buildFolder, cancellationToken), cancellationToken);
    }

    public Task UnpublishAsync(Site site, CancellationToken cancellationToken)
    {
        return Task.Run(() => Unpublish(site), cancellationToken);
    }

    private void Publish(Site site, string buildFolder, CancellationToken cancellationToken)
    {
        using var folder = OpenFolder(site);
        var oldHashes = ReadManifest(folder, site)?.Files ?? [];
        var newHashes = HashFiles(buildFolder);
        var changedPaths = newHashes.Keys.Where(path => oldHashes.GetValueOrDefault(path) != newHashes[path]).ToList();

        // The manifest lists new files before they are written. After an interruption,
        // the next build still recognizes them.
        var hashesWhileWriting = new Dictionary<string, string>(oldHashes);
        foreach (var path in changedPaths)
        {
            hashesWhileWriting[path] = UnknownHash;
        }

        WriteManifest(folder, new Manifest(site.Id, hashesWhileWriting));

        // Pages come last, because they need the other files.
        foreach (var path in changedPaths.OrderBy(IsPage))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var content = File.OpenRead(Path.Combine(buildFolder, path));
            folder.WriteFile(path, content);
        }

        var removedPaths = oldHashes.Keys.Except(newHashes.Keys);
        DeleteFiles(folder, removedPaths);
        WriteManifest(folder, new Manifest(site.Id, newHashes));
    }

    private void Unpublish(Site site)
    {
        using var folder = OpenFolder(site);
        var manifest = ReadManifest(folder, site);
        if (manifest is null)
        {
            return;
        }

        DeleteFiles(folder, manifest.Files.Keys);
        folder.DeleteFile(ManifestFileName);
    }

    private IPublishFolder OpenFolder(Site site)
    {
        var path = settings.Folder.TrimEnd('/', '\\') + "/" + site.Slug;
        if (settings.Kind == TargetKind.Ssh)
        {
            return new SshFolder(settings, path);
        }

        return new DiskFolder(path);
    }

    /// <summary>Null when the folder is empty. Throws when the folder doesn't belong to this site.</summary>
    private static Manifest? ReadManifest(IPublishFolder folder, Site site)
    {
        var json = folder.FindText(ManifestFileName);
        if (json is null)
        {
            if (!folder.IsEmpty())
            {
                throw new InvalidRequestException($"The target folder {site.Slug} contains other files. Empty it, or choose another address.");
            }

            return null;
        }

        var manifest = JsonSerializer.Deserialize<Manifest>(json, JsonSerializerOptions.Web)!;
        if (manifest.Site != site.Id)
        {
            throw new InvalidRequestException($"The target folder {site.Slug} contains another site. Empty it, or choose another address.");
        }

        return manifest;
    }

    private static void WriteManifest(IPublishFolder folder, Manifest manifest)
    {
        using var content = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(manifest, JsonSerializerOptions.Web));
        folder.WriteFile(ManifestFileName, content);
    }

    /// <summary>The manifest could have been changed, so paths that lead out of the folder are ignored.</summary>
    private static void DeleteFiles(IPublishFolder folder, IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (IsInsideFolder(path))
            {
                folder.DeleteFile(path);
            }
        }
    }

    private static bool IsInsideFolder(string path)
    {
        if (path.StartsWith('/') || path.Contains('\\') || path.Contains(':'))
        {
            return false;
        }

        return !path.Split('/').Contains("..");
    }

    private static bool IsPage(string path)
    {
        return path.EndsWith(".html", StringComparison.Ordinal);
    }

    /// <summary>The hash of each file in a folder and its subfolders, by its relative path with slashes.</summary>
    private static Dictionary<string, string> HashFiles(string folder)
    {
        var hashes = new Dictionary<string, string>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(folder, file).Replace('\\', '/');
            using var content = File.OpenRead(file);
            hashes[path] = Convert.ToHexStringLower(SHA256.HashData(content));
        }

        return hashes;
    }
}
