using System.Globalization;
using System.Text.Json;
using Server.Files;
using Server.Notes;
using Server.Pictures;
using Server.Shared;

namespace Server.Publishing;

public sealed class SiteSource(
    NoteRepository noteRepository, FileRepository fileRepository, PictureRepository pictureRepository, FileStore fileStore, Engine engine)
{
    /// <param name="address">The address of the site, which may only be a path.</param>
    public async Task WriteAsync(Site site, string address, string targetFolder)
    {
        var newFilePaths = await WriteFilesAsync(site, targetFolder);
        await WritePagesAsync(site, newFilePaths, targetFolder);
        await WriteSettingsAsync(site, address, targetFolder);
    }

    /// <param name="newFilePaths">The result of <see cref="WriteFilesAsync"/>, for the links in the pages.</param>
    private async Task WritePagesAsync(Site site, Dictionary<string, string> newFilePaths, string targetFolder)
    {
        var pathPrefix = GetPathPrefix(site);
        var pages = await noteRepository.GetPageTextsAsync(site.SpaceId, pathPrefix);
        if (pages.Count == 0)
        {
            throw new InvalidRequestException("There are no pages to publish.");
        }

        var texts = pages.ToDictionary(page => page.Path, page => page.Text);
        if (newFilePaths.Count > 0)
        {
            foreach (var page in await engine.RelinkAsync(newFilePaths, pages))
            {
                texts[page.Path] = page.Text;
            }
        }

        foreach (var (path, text) in texts)
        {
            var file = Path.Combine(targetFolder, path[pathPrefix.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, text);
        }
    }

    /// <summary>
    /// Copies only files that the pages link to, because other files may be private. Files from a
    /// git repository can be in any folder, and are moved to the one for uploaded files, where SVGs
    /// can't run scripts. Returns the new paths of the moved files, by their paths in the space.
    /// </summary>
    private async Task<Dictionary<string, string>> WriteFilesAsync(Site site, string targetFolder)
    {
        var pathPrefix = GetPathPrefix(site);
        var newPaths = new Dictionary<string, string>();
        foreach (var file in await fileRepository.GetLinkedFilesAsync(site.SpaceId, pathPrefix))
        {
            var path = file.Path[pathPrefix.Length..];
            if (!PagePath.IsInFilesFolder(path))
            {
                path = $"{PagePath.FilesFolder}/{path}";
                newPaths[file.Path] = pathPrefix + path;
            }

            await fileStore.CopyToFileAsync(file.Hash, Path.Combine(targetFolder, path));
        }

        return newPaths;
    }

    private async Task WriteSettingsAsync(Site site, string address, string targetFolder)
    {
        var settings = site.Settings with
        {
            Logo = await WritePictureAsync(site, site.Settings.Logo, "site-logo", targetFolder)
                ?? await WriteOrganisationPictureAsync(targetFolder),
            Landing = await WriteLandingPicturesAsync(site, targetFolder),
        };
        var siteJson = JsonSerializer.SerializeToNode(settings, JsonSerializerOptions.Web)!.AsObject();
        siteJson["address"] = address;
        siteJson["dates"] = JsonSerializer.SerializeToNode(await GetDatesAsync(site));
        await File.WriteAllTextAsync(Path.Combine(targetFolder, "site.json"), siteJson.ToJsonString());
    }

    private async Task<LandingPage?> WriteLandingPicturesAsync(Site site, string targetFolder)
    {
        var landing = site.Settings.Landing;
        if (landing is null)
        {
            return null;
        }

        var cards = new List<LandingCard>();
        foreach (var card in landing.Cards ?? [])
        {
            var picture = await WritePictureAsync(site, card.Picture, $"site-card-{cards.Count + 1}", targetFolder);
            cards.Add(card with { Picture = picture });
        }

        return landing with
        {
            Picture = await WritePictureAsync(site, landing.Picture, "site-landing", targetFolder),
            Cards = [.. cards],
        };
    }

    /// <summary>
    /// Copies a picture from the settings, which can be anywhere in the space, and
    /// returns its path in the site. Null without a picture.
    /// </summary>
    private async Task<string?> WritePictureAsync(Site site, string? path, string name, string targetFolder)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var file = await fileRepository.FindFileAsync(site.SpaceId, path);
        if (file is null)
        {
            return null;
        }

        return await WritePictureAsync(file.Hash, name + Path.GetExtension(path), targetFolder);
    }

    private async Task<string?> WriteOrganisationPictureAsync(string targetFolder)
    {
        var organisation = await pictureRepository.GetOrganisationAsync();
        if (organisation.Picture is null)
        {
            return null;
        }

        return await WritePictureAsync(organisation.Picture, "site-logo.png", targetFolder);
    }

    private async Task<string> WritePictureAsync(string hash, string fileName, string targetFolder)
    {
        // In the folder for uploaded files, because an SVG from there can't run scripts.
        var path = $"{PagePath.FilesFolder}/{fileName}";
        await fileStore.CopyToFileAsync(hash, Path.Combine(targetFolder, path));

        return path;
    }

    /// <summary>The date of each page's last change, such as 2026-10-14, by its path in the site.</summary>
    private async Task<Dictionary<string, string>> GetDatesAsync(Site site)
    {
        var pathPrefix = GetPathPrefix(site);
        var notes = await noteRepository.GetNotesAsync(site.SpaceId);

        return notes
            .Where(note => note.Path.StartsWith(pathPrefix, StringComparison.Ordinal))
            .ToDictionary(
                note => note.Path[pathPrefix.Length..],
                note => note.UpdatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static string GetPathPrefix(Site site)
    {
        return site.Folder == "" ? "" : site.Folder + "/";
    }
}
