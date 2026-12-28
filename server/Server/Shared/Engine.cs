using Microsoft.Extensions.Options;

namespace Server.Shared;

/// <summary>The engine's result for a page. Text is the page without markup, for the search.</summary>
public sealed record PageInfo(
    string Title,
    string Description,
    int? Order,
    string[] Links,
    string Text,
    PageProblem[] Problems);

/// <summary>A mistake in a page's text, which can still be shown.</summary>
public sealed record PageProblem(int Line, string Message);

public sealed record PageText(string Path, string Text);

/// <summary>
/// Imported pages, changed to fit a space. Files has the new path of each file that they use, by its old path.
/// </summary>
public sealed record PreparedImport(PageText[] Pages, Dictionary<string, string> Files);

/// <summary>
/// Runs the engine, the program that implements the page language. Slow requests
/// have processes of their own, so that they don't block saves.
/// </summary>
public sealed class Engine(IOptions<Settings> settings, ILogger<Engine> logger) : IDisposable
{
    /// <summary>So that many pages together stay below the time limit, and other requests get their turn in between.</summary>
    private const int MaxRelinkedPages = 100;

    private readonly EnginePool pages = new(settings.Value, maxProcesses: 4, maxAnswerTime: TimeSpan.FromSeconds(5), logger);

    /// <summary>For whole sites, Word documents and imports.</summary>
    private readonly EnginePool documents = new(settings.Value, maxProcesses: 2, maxAnswerTime: TimeSpan.FromMinutes(5), logger);

    public async Task<PageInfo> ReadPageAsync(string path, string text)
    {
        var page = await pages.AskAsync<PageInfo>("info", new { path, text });

        // Postgres can't store this character.
        return page with { Text = page.Text.Replace("\0", ""), Title = page.Title.Replace("\0", "") };
    }

    /// <summary>
    /// Updates the links in pages after a move. <paramref name="newPaths"/> has the new path of
    /// everything that moved, by its old path. Returns only the changed pages, with their old paths.
    /// </summary>
    public async Task<List<PageText>> RelinkAsync(IReadOnlyDictionary<string, string> newPaths, IEnumerable<PageText> pagesWithLinks)
    {
        var relinkedPages = new List<PageText>();
        foreach (var chunk in pagesWithLinks.Chunk(MaxRelinkedPages))
        {
            relinkedPages.AddRange(await pages.AskAsync<PageText[]>("relink", new { moves = newPaths, pages = chunk }));
        }

        return relinkedPages;
    }

    /// <summary>Merges two changed versions of a text. Null when both changed the same lines.</summary>
    public Task<string?> MergeAsync(string baseText, string mine, string theirs)
    {
        return pages.AskAsync<string?>("merge", new { @base = baseText, mine, theirs });
    }

    public Task<PreparedImport> PrepareImportAsync(IEnumerable<PageText> pages, IEnumerable<string> filePaths)
    {
        return documents.AskAsync<PreparedImport>("prepareImport", new { pages, files = filePaths });
    }

    public Task PrepareSiteAsync(string sourceFolder, string targetFolder)
    {
        return documents.AskAsync("prepareSite", new { source = sourceFolder, target = targetFolder });
    }

    /// <summary>
    /// Creates a Word document of a page. Its pictures are read from
    /// <paramref name="spaceFolder"/>, at their paths in the space.
    /// </summary>
    public Task ExportToWordAsync(
        string spaceFolder, string pageFile, string? templateFile, IReadOnlyDictionary<string, string> fields, string documentFile)
    {
        return documents.AskAsync("exportPage", new { root = spaceFolder, pageFile, templateFile, fields, documentFile });
    }

    /// <summary>Returns the fields of a Word template. Throws when the file isn't a usable template.</summary>
    public async Task<string[]> GetTemplateFieldsAsync(byte[] template)
    {
        try
        {
            return await documents.AskAsync<string[]>("getTemplateFields", new { template });
        }
        catch (EngineException exception)
        {
            var sentence = char.ToUpper(exception.Message[0]) + exception.Message[1..] + ".";

            throw new InvalidRequestException(sentence);
        }
    }

    public Task<byte[]> GetBuiltInTemplateAsync()
    {
        return documents.AskAsync<byte[]>("getBuiltInTemplate", new { });
    }

    public void Dispose()
    {
        pages.Dispose();
        documents.Dispose();
    }
}
