using System.ComponentModel;
using ModelContextProtocol.Server;
using Server.Accounts;
using Server.Comments;
using Server.Notes;
using Server.Search;
using Server.Shared;
using Server.Spaces;

namespace Server.Mcp;

/// <summary>
/// The MCP tools for AI agents. They use the same services as the web app, with the rights
/// of the access token. The names of the methods' parameters are part of the protocol.
/// </summary>
[McpServerToolType]
public sealed class NoteTools(
    IHttpContextAccessor httpContextAccessor,
    NoteService noteService,
    CommentService commentService,
    SearchService searchService,
    SpaceAccess spaceAccess)
{
    private const int MaxListedPages = 100;

    public const string Instructions =
        """
        Notes are pages of GitHub markdown in spaces. A page's path is its address in the space, such as guides/quests.md; a folder's own page is index.md, or README.md without one.
        A page starts with its name, such as "# Backup policy". The first paragraph under it is its description in lists, so say there what the page is about.
        To find a page, use search_notes, or list_notes folder by folder. Read only the pages that you need.
        Link to pages and files with relative paths. To change a page: read_note, then edit_note for small changes or write_note for the whole text.
        Beyond GitHub markdown there are blocks. A line with ::: and a name opens one, a line with only ::: closes it:
        :::tabs and :::steps, where headings such as "### Title" start each part; :::cards, a list with "[Title](page.md): description" in each item;
        :::details Title, which opens and closes. Callouts are GitHub's: > [!NOTE], [!TIP], [!IMPORTANT], [!WARNING] or [!CAUTION].
        ```diagram draws boxes and arrows ("API -> Database [cylinder]: reads"), ```diagram sequence and ```diagram class their kinds, and ```chart draws
        numbers (the kind on the first line, such as bar, then rows such as "Q1: 120, 135"). Mermaid isn't drawn.
        Saving returns the page's problems with line numbers. Fix them.
        """;

    private Caller Caller => httpContextAccessor.HttpContext!.FindCaller() ?? throw new UnauthorizedException();

    [McpServerTool(Name = "list_spaces", ReadOnly = true), Description("Lists the spaces you can see.")]
    public async Task<object> ListSpaces()
    {
        var spaces = await spaceAccess.GetSpacesAsync(Caller);

        return spaces.Select(space => new { space.Slug, space.Name, space.Team, Role = space.Role.ToString() });
    }

    [McpServerTool(Name = "list_notes", ReadOnly = true)]
    [Description("Lists the folders and pages directly in a space or folder, without the pages' texts.")]
    public async Task<object> ListNotes(
        [Description("The space's slug")] string space,
        [Description("The path of the folder, such as guides/api. Defaults to the top of the space.")] string folder = "",
        [Description("The number of pages to skip, when an earlier call had more_pages.")] int skip = 0)
    {
        var (subfolders, pages) = await noteService.GetFolderContentAsync(Caller, space, folder.Trim('/'));
        var listedPages = pages.Skip(skip).Take(MaxListedPages).ToList();

        return new
        {
            Folders = subfolders,
            Pages = listedPages.Select(page => new { page.Path, page.Title, page.Description }),
            more_pages = Math.Max(0, pages.Count - skip - listedPages.Count),
        };
    }

    [McpServerTool(Name = "read_note", ReadOnly = true), Description("Reads a page's text and its version.")]
    public async Task<object> ReadNote(string space, string path)
    {
        var note = await noteService.GetNoteAsync(Caller, space, path);

        return new { note.Path, note.Version, note.Text };
    }

    [McpServerTool(Name = "search_notes", ReadOnly = true), Description("Finds pages by words, in one space or in all.")]
    public async Task<object> SearchNotes(string words, string? space = null)
    {
        var results = await searchService.SearchAsync(Caller, words, space);

        return results.Select(result => result with { Snippet = MarkMatchesBold(result.Snippet) });
    }

    [McpServerTool(Name = "write_note"), Description("Creates a page, or replaces its whole text.")]
    public async Task<object> WriteNote(
        string space, string path, string text,
        [Description("The version you read. 0 for a new page.")] int base_version)
    {
        return await noteService.SaveNoteAsync(Caller, space, path, text, base_version);
    }

    [McpServerTool(Name = "edit_note"), Description("Replaces a piece of a page's text. It must be in the page exactly once.")]
    public async Task<object> EditNote(string space, string path, string old_text, string new_text)
    {
        var note = await noteService.GetNoteAsync(Caller, space, path);
        var start = note.Text.IndexOf(old_text, StringComparison.Ordinal);
        if (old_text == "" || start < 0)
        {
            throw new InvalidRequestException("old_text isn't in the page. Read it again.");
        }

        if (note.Text.IndexOf(old_text, start + 1, StringComparison.Ordinal) >= 0)
        {
            throw new InvalidRequestException("old_text is in the page more than once. Include more of the surrounding text.");
        }

        var textBefore = note.Text[..start];
        var textAfter = note.Text[(start + old_text.Length)..];

        return await noteService.SaveNoteAsync(Caller, space, path, textBefore + new_text + textAfter, note.Version);
    }

    [McpServerTool(Name = "move_note"), Description("Moves or renames a page, or a folder with everything in it. Links follow.")]
    public async Task<string> MoveNote(string space, string from, string to)
    {
        await noteService.MoveAsync(Caller, space, from, to);

        return $"Moved to {to}.";
    }

    [McpServerTool(Name = "delete_note", Destructive = true), Description("Moves a page or folder to the trash.")]
    public async Task<string> DeleteNote(string space, string path)
    {
        await noteService.DeleteAsync(Caller, space, path);

        return "Moved to the trash.";
    }

    [McpServerTool(Name = "list_comments", ReadOnly = true), Description("Lists the comments on a page.")]
    public async Task<object> ListComments(string space, string path)
    {
        return await commentService.GetCommentsAsync(Caller, space, path);
    }

    [McpServerTool(Name = "add_comment"), Description("Comments on a page, or replies to a comment.")]
    public async Task<object> AddComment(string space, string path, string text, Guid? reply_to = null)
    {
        var id = await commentService.AddCommentAsync(Caller, space, path, text, reply_to);

        return new { Id = id };
    }

    private static string MarkMatchesBold(string snippet)
    {
        return snippet.Replace(SearchResult.MatchStart, "**").Replace(SearchResult.MatchEnd, "**");
    }
}
