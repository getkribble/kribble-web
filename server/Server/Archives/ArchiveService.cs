using System.IO.Compression;
using System.Text;
using Server.Accounts;
using Server.Files;
using Server.Notes;
using Server.Shared;
using Server.Spaces;

namespace Server.Archives;

/// <summary>
/// Path is the page, or the folder with all pages. LeftOut is the number of files in the zip that
/// weren't imported, and Problems the number of problems that the engine found in the new pages.
/// </summary>
public sealed record ImportResult(string Path, int Pages, int Files, int LeftOut, int Problems);

public sealed class ArchiveService(
    NoteRepository noteRepository,
    NoteService noteService,
    FileRepository fileRepository,
    FileService fileService,
    FileStore fileStore,
    SpaceAccess spaceAccess,
    Engine engine)
{
    // The last two limit the unpacked size, because a small zip can contain a lot of data.
    private const int MaxZipEntries = 20_000;
    private const long MaxTotalTextLength = 20_000_000;
    private const long MaxTotalFileSize = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// Returns a zip of a folder, or of the whole space when <paramref name="folder"/> is empty. Paths
    /// are those in the space. Files from other folders are included when the pages link to them.
    /// </summary>
    public async Task<Stream> ExportAsync(Caller caller, string slug, string folder)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
        var pathPrefix = GetPathPrefix(folder);
        var pages = await noteRepository.GetPageTextsAsync(space.Id, pathPrefix);
        if (pages.Count == 0)
        {
            throw new NotFoundException("There are no pages to download.");
        }

        var files = await fileRepository.GetFilesUsedUnderAsync(space.Id, pathPrefix);
        var zipFile = CreateTemporaryFile();
        try
        {
            await WriteZipAsync(zipFile, pages, files);
        }
        catch
        {
            await zipFile.DisposeAsync();
            throw;
        }

        zipFile.Position = 0;

        return zipFile;
    }

    private async Task WriteZipAsync(Stream zipFile, List<PageText> pages, List<StoredFile> files)
    {
        using var zip = new ZipArchive(zipFile, ZipArchiveMode.Create, leaveOpen: true);

        foreach (var page in pages)
        {
            await using var entry = zip.CreateEntry(page.Path).Open();
            await entry.WriteAsync(Encoding.UTF8.GetBytes(page.Text));
        }

        foreach (var file in files)
        {
            await using var content = fileStore.Open(file.Hash);
            await using var entry = zip.CreateEntry(file.Path).Open();
            await content.CopyToAsync(entry);
        }
    }

    /// <summary>
    /// Imports a markdown file, or a zip of them with the files they use. Never changes
    /// existing pages and files: see <see cref="ChooseNewPaths"/>.
    /// </summary>
    public async Task<ImportResult> ImportAsync(
        Caller caller, string slug, string folder, string fileName, Stream content, CancellationToken cancellationToken)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        if (folder != "")
        {
            PagePath.CheckNames(folder);
        }

        if (PagePath.IsPage(fileName))
        {
            var text = await ReadPageTextAsync(content, fileName, cancellationToken);
            var page = new PageText(Path.GetFileName(fileName), text);

            return await AddToSpaceAsync(caller, space, folder, fileName, [page], files: [], cancellationToken);
        }

        await using var zipFile = CreateTemporaryFile();
        await content.CopyToAsync(zipFile, cancellationToken);
        using var zip = OpenZip(zipFile);

        var pageEntries = new Dictionary<string, ZipArchiveEntry>();
        var fileEntries = new Dictionary<string, ZipArchiveEntry>();
        foreach (var entry in zip.Entries)
        {
            var isFolder = entry.Name == "";
            if (isFolder)
            {
                continue;
            }

            // Some programs on Windows write backslashes.
            var path = entry.FullName.Replace('\\', '/');
            var entries = PagePath.IsPage(path) ? pageEntries : fileEntries;
            entries[path] = entry;
        }

        var pages = await ReadPagesAsync(pageEntries, cancellationToken);

        return await AddToSpaceAsync(caller, space, folder, fileName, pages, fileEntries, cancellationToken);
    }

    private static async Task<List<PageText>> ReadPagesAsync(Dictionary<string, ZipArchiveEntry> entries, CancellationToken cancellationToken)
    {
        var pages = new List<PageText>();
        long totalLength = 0;

        foreach (var (path, entry) in entries)
        {
            await using var content = entry.Open();
            var text = await ReadPageTextAsync(content, path, cancellationToken);
            pages.Add(new PageText(path, text));

            totalLength += text.Length;
            if (totalLength > MaxTotalTextLength)
            {
                throw new InvalidRequestException("This file contains too much text. Import it in parts.");
            }
        }

        return pages;
    }

    private async Task<ImportResult> AddToSpaceAsync(
        Caller caller,
        Space space,
        string folder,
        string importedFileName,
        List<PageText> pages,
        Dictionary<string, ZipArchiveEntry> files,
        CancellationToken cancellationToken)
    {
        var import = await engine.PrepareImportAsync(pages, files.Keys);
        if (import.Pages.Length == 0)
        {
            throw new InvalidRequestException("This file contains no Markdown files.");
        }

        var existingPaths = await GetExistingPathsAsync(space.Id);
        var newPaths = ChooseNewPaths(import, folder, existingPaths);
        var pagePaths = import.Pages.Select(page => newPaths[page.Path]).ToList();

        // All paths are checked first, so that an invalid one doesn't stop the import halfway.
        foreach (var path in pagePaths)
        {
            PagePath.CheckPage(path);
        }

        await AddFilesAsync(caller, space, import, newPaths, files, cancellationToken);
        var problemCount = await AddPagesAsync(caller, space, import, newPaths, importedFileName);

        var entryCount = pages.Count + files.Count;
        var leftOutCount = entryCount - import.Pages.Length - import.Files.Count;

        return new ImportResult(
            Path: pagePaths.Count == 1 ? pagePaths[0] : GetCommonFolder(pagePaths),
            Pages: import.Pages.Length,
            Files: import.Files.Count,
            LeftOut: leftOutCount,
            Problems: problemCount);
    }

    private async Task AddFilesAsync(
        Caller caller,
        Space space,
        PreparedImport import,
        Dictionary<string, string> newPaths,
        Dictionary<string, ZipArchiveEntry> files,
        CancellationToken cancellationToken)
    {
        long totalSize = 0;

        foreach (var (pathInZip, preparedPath) in import.Files)
        {
            await using var content = files[pathInZip].Open();
            var file = await fileService.AddFileAsync(caller, space.Slug, newPaths[preparedPath], content, cancellationToken);

            totalSize += file.Size;
            if (totalSize > MaxTotalFileSize)
            {
                throw new InvalidRequestException("This archive contains too many files. Import it in parts.");
            }
        }
    }

    /// <summary>Returns the number of problems in the pages.</summary>
    private async Task<int> AddPagesAsync(
        Caller caller, Space space, PreparedImport import, Dictionary<string, string> newPaths, string importedFileName)
    {
        var problemCount = 0;

        foreach (var page in import.Pages)
        {
            var savedNote = await noteService.SaveNoteAsync(
                caller, space.Slug, newPaths[page.Path], page.Text, baseVersion: 0, reason: $"Imported from {importedFileName}");
            problemCount += savedNote.Problems.Length;
        }

        return problemCount;
    }

    /// <summary>
    /// Chooses a path in the space for each prepared path of an import. If one of them is taken, a single
    /// page gets a number, and several pages go into a new folder so that the links between them still work.
    /// </summary>
    private static Dictionary<string, string> ChooseNewPaths(PreparedImport import, string folder, HashSet<string> existingPaths)
    {
        var pathPrefix = GetPathPrefix(folder);
        var preparedPaths = import.Pages.Select(page => page.Path).Concat(import.Files.Values).ToList();

        var isAnyTaken = preparedPaths.Any(path => existingPaths.Contains(pathPrefix + path));
        if (!isAnyTaken)
        {
            return AddPrefix(preparedPaths, pathPrefix);
        }

        if (preparedPaths.Count == 1)
        {
            var onlyPath = preparedPaths[0];

            return new Dictionary<string, string> { [onlyPath] = AddFreeNumber(pathPrefix + onlyPath, existingPaths) };
        }

        var ownFolder = FindFreeFolder(pathPrefix + "Imported", existingPaths);

        return AddPrefix(preparedPaths, ownFolder + "/");
    }

    private static Dictionary<string, string> AddPrefix(List<string> paths, string prefix)
    {
        var newPaths = new Dictionary<string, string>();
        foreach (var path in paths)
        {
            newPaths[path] = prefix + path;
        }

        return newPaths;
    }

    /// <summary>Changes Plan.md to "Plan 2.md", or to the next number that is free.</summary>
    private static string AddFreeNumber(string pagePath, HashSet<string> existingPaths)
    {
        var pathWithoutExtension = pagePath[..^PagePath.PageExtension.Length];
        for (var number = 2; ; number++)
        {
            var numberedPath = $"{pathWithoutExtension} {number}{PagePath.PageExtension}";
            if (!existingPaths.Contains(numberedPath))
            {
                return numberedPath;
            }
        }
    }

    /// <summary>
    /// The folder itself when it is empty, or else the first free one of "Imported 2", "Imported 3" and so on.
    /// </summary>
    private static string FindFreeFolder(string folder, HashSet<string> existingPaths)
    {
        var candidate = folder;
        for (var number = 2; IsFolderUsed(candidate, existingPaths); number++)
        {
            candidate = $"{folder} {number}";
        }

        return candidate;
    }

    private static bool IsFolderUsed(string folder, HashSet<string> existingPaths)
    {
        return existingPaths.Any(path => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<HashSet<string>> GetExistingPathsAsync(Guid spaceId)
    {
        var notes = await noteRepository.GetNotesAsync(spaceId);
        var files = await fileRepository.GetFilesAsync(spaceId);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        paths.UnionWith(notes.Select(note => note.Path));
        paths.UnionWith(files.Select(file => file.Path));

        return paths;
    }

    /// <summary>The deepest folder that contains all of these paths, or "" for the space itself.</summary>
    private static string GetCommonFolder(List<string> paths)
    {
        var commonFolders = paths[0].Split('/')[..^1];
        foreach (var path in paths)
        {
            var folders = path.Split('/')[..^1];
            var commonCount = commonFolders.AsSpan().CommonPrefixLength(folders);
            commonFolders = commonFolders[..commonCount];
        }

        return string.Join('/', commonFolders);
    }

    private static string GetPathPrefix(string folder)
    {
        return folder == "" ? "" : folder + "/";
    }

    private static ZipArchive OpenZip(Stream file)
    {
        ZipArchive zip;
        int entryCount;
        try
        {
            zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            entryCount = zip.Entries.Count;
        }
        catch (InvalidDataException)
        {
            throw new InvalidRequestException("Choose a markdown file (.md), or a .zip of them.");
        }

        if (entryCount > MaxZipEntries)
        {
            throw new InvalidRequestException("This archive contains too many files. Import it in parts.");
        }

        return zip;
    }

    private static async Task<string> ReadPageTextAsync(Stream content, string path, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, Encoding.UTF8);
        var text = new StringBuilder();
        var buffer = new char[16 * 1024];

        while (true)
        {
            var readCount = await reader.ReadAsync(buffer, cancellationToken);
            if (readCount == 0)
            {
                return text.ToString();
            }

            text.Append(buffer, 0, readCount);
            if (text.Length > NoteService.MaxTextLength)
            {
                throw new InvalidRequestException($"{path} is too long for a page.");
            }
        }
    }

    private static FileStream CreateTemporaryFile()
    {
        return new FileStream(Path.GetTempFileName(), new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous,
        });
    }
}
