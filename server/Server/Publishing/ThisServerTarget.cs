using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Keeps sites in the data folder, where <see cref="SitePagesController"/> serves them.
/// Each site has a folder, with a subfolder for each build number.
/// </summary>
public sealed class ThisServerTarget(IOptions<Settings> settings) : ISiteTarget
{
    private string GetSiteFolder(Site site)
    {
        var dataFolder = Path.GetFullPath(settings.Value.Data);

        return Path.Combine(dataFolder, "sites", site.Id.ToString());
    }

    private string GetBuildFolder(Site site, int build)
    {
        return Path.Combine(GetSiteFolder(site), build.ToString());
    }

    public static string GetPath(Site site)
    {
        return $"/sites/{site.Slug}/";
    }

    public Task<string> GetAddressAsync(Site site, CancellationToken cancellationToken)
    {
        return Task.FromResult(settings.Value.Address.TrimEnd('/') + GetPath(site));
    }

    public Task PublishAsync(Site site, string buildFolder, CancellationToken cancellationToken)
    {
        var newBuild = site.Build + 1;
        var targetFolder = GetBuildFolder(site, newBuild);
        if (Directory.Exists(targetFolder))
        {
            // Left over from an interrupted build.
            Directory.Delete(targetFolder, recursive: true);
        }

        CopyFolder(buildFolder, targetFolder);

        // The last build stays, because visitors get its files until the new one is in the database.
        DeleteBuildsBefore(site, site.Build);

        return Task.CompletedTask;
    }

    private void DeleteBuildsBefore(Site site, int firstBuildToKeep)
    {
        foreach (var folder in Directory.GetDirectories(GetSiteFolder(site)))
        {
            if (int.TryParse(Path.GetFileName(folder), out var build) && build < firstBuildToKeep)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    public Task UnpublishAsync(Site site, CancellationToken cancellationToken)
    {
        var siteFolder = GetSiteFolder(site);
        if (Directory.Exists(siteFolder))
        {
            Directory.Delete(siteFolder, recursive: true);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The file on disk for a path in a site. A folder has an index.html, and addresses
    /// of pages have no .html. Null when there is no such file.
    /// </summary>
    public string? FindFile(Site site, string path)
    {
        if (site.Build == 0)
        {
            return null;
        }

        if (path == "" || path.EndsWith('/'))
        {
            path += "index.html";
        }

        var buildFolder = GetBuildFolder(site, site.Build) + Path.DirectorySeparatorChar;
        if (File.Exists(Path.Combine(buildFolder, path + ".html")))
        {
            path += ".html";
        }

        // The path comes from the request, so ../ in it could lead out of the folder.
        var file = Path.GetFullPath(Path.Combine(buildFolder, path));
        var isInBuildFolder = file.StartsWith(buildFolder, StringComparison.Ordinal);

        return isInBuildFolder && File.Exists(file) ? file : null;
    }

    private static void CopyFolder(string sourceFolder, string targetFolder)
    {
        Directory.CreateDirectory(targetFolder);
        foreach (var sourceFile in Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories))
        {
            var targetFile = Path.Combine(targetFolder, Path.GetRelativePath(sourceFolder, sourceFile));
            Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
            File.Copy(sourceFile, targetFile);
        }
    }
}
