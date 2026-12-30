using Server.Shared;

namespace Server.Notes;

/// <summary>
/// HasOnlyTitle is true when the page has no content below its title, such as a page that
/// was only added for its folder.
/// </summary>
public sealed record NoteSummary(
    string Path, string Title, string Description, int? Order, int Version, DateTime UpdatedAt, bool HasOnlyTitle);

public sealed record Note(Guid Id, string Path, string Text, int Version, string Title, DateTime UpdatedAt);

/// <summary>
/// TokenName is set when an access token saved the version. Without an AuthorId, Author is the author of a
/// git commit. Note is the reason for the save, such as "Moved from a.md", and empty for an ordinary edit.
/// </summary>
public sealed record NoteVersion(int Version, string Path, Guid? AuthorId, string? Author, string? TokenName, string Note, DateTime CreatedAt);

public sealed record DeletedNote(Guid Id, string Path, string Title, DateTime DeletedAt);

public sealed record RestoredNote(string Path, int Version);

/// <summary>
/// Notes, their versions and the trash. Unless a method says otherwise, notes in the
/// trash are ignored. "ForUpdate" locks the rows until the transaction ends.
/// </summary>
public sealed class NoteRepository(Database database)
{
    /// <summary>Matches a text that has only front matter, a title, or both.</summary>
    private const string OnlyTitlePattern = @"^(---\s*\n((?!---)[^\n]*\n)*---\s*)?(#\s[^\n]*)?\s*$";

    private const string NoteColumns = "id, path, text, version, title, updated_at as UpdatedAt";

    public Task<List<NoteSummary>> GetNotesAsync(Guid spaceId)
    {
        const string sql =
            """
            select path, title, description, sort as "Order", version, updated_at as UpdatedAt,
                text ~ @OnlyTitlePattern as HasOnlyTitle
            from notes where space_id = @spaceId and deleted_at is null order by path
            """;

        return database.QueryAsync<NoteSummary>(sql, new { spaceId, OnlyTitlePattern });
    }

    public Task<Note?> FindNoteAsync(Guid spaceId, string path)
    {
        const string sql =
            $"""
            select {NoteColumns}
            from notes
            where space_id = @spaceId and path = @path and deleted_at is null
            """;

        return database.QueryFirstOrDefaultAsync<Note>(sql, new { spaceId, path });
    }

    /// <summary>Finds a note by its path, ignoring case. A space can't have two such notes.</summary>
    public Task<Note?> FindNoteIgnoringCaseAsync(Guid spaceId, string path)
    {
        const string sql =
            $"select {NoteColumns} from notes where space_id = @spaceId and lower(path) = lower(@path) and deleted_at is null";

        return database.QueryFirstOrDefaultAsync<Note>(sql, new { spaceId, path });
    }

    public Task<Note?> FindNoteForUpdateAsync(Guid spaceId, string path)
    {
        const string sql =
            $"""
            select {NoteColumns}
            from notes
            where space_id = @spaceId and path = @path and deleted_at is null
            for update
            """;

        return database.QueryFirstOrDefaultAsync<Note>(sql, new { spaceId, path });
    }

    /// <summary>The notes in a folder and its subfolders. For the path of a note, only that note.</summary>
    public Task<List<Note>> GetNotesAtPathForUpdateAsync(Guid spaceId, string path)
    {
        const string sql =
            $"""
            select {NoteColumns} from notes
            where space_id = @spaceId and deleted_at is null and (path = @path or starts_with(path, @path || '/'))
            order by path for update
            """;

        return database.QueryAsync<Note>(sql, new { spaceId, path });
    }

    /// <summary>Includes subfolders. The empty folder is the whole space.</summary>
    public Task<List<Note>> GetNotesInFolderAsync(Guid spaceId, string folder)
    {
        const string sql =
            $"""
            select {NoteColumns} from notes
            where space_id = @spaceId and deleted_at is null and (@folder = '' or starts_with(path, @folder || '/'))
            order by path
            """;

        return database.QueryAsync<Note>(sql, new { spaceId, folder });
    }

    /// <summary>Leaves out notes in the trash.</summary>
    public Task<List<Note>> GetNotesByIdAsync(Guid[] ids)
    {
        const string sql = $"select {NoteColumns} from notes where id = any(@ids) and deleted_at is null";

        return database.QueryAsync<Note>(sql, new { ids });
    }

    /// <summary>The given paths that at least one note of the space links to.</summary>
    public Task<List<string>> GetLinkedPathsAsync(Guid spaceId, string[] paths)
    {
        const string sql =
            """
            select distinct link from notes, unnest(links) as link
            where space_id = @spaceId and deleted_at is null and links && @paths and link = any(@paths)
            """;

        return database.QueryAsync<string>(sql, new { spaceId, paths });
    }

    public Task<List<Note>> GetNotesLinkingToForUpdateAsync(Guid spaceId, string[] paths)
    {
        const string sql =
            $"""
            select {NoteColumns}
            from notes
            where space_id = @spaceId and deleted_at is null and links && @paths
            order by path for update
            """;

        return database.QueryAsync<Note>(sql, new { spaceId, paths });
    }

    public Task<List<PageText>> GetPageTextsAsync(Guid spaceId, string pathPrefix)
    {
        const string sql =
            """
            select path, text
            from notes
            where space_id = @spaceId and deleted_at is null and starts_with(path, @pathPrefix)
            order by path
            """;

        return database.QueryAsync<PageText>(sql, new { spaceId, pathPrefix });
    }

    /// <summary>Adds a note and its version 1. <paramref name="page"/> is the engine's result for the text.</summary>
    public async Task AddNoteAsync(Guid id, Guid spaceId, string path, string text, PageInfo page, NoteAuthor author, string reason)
    {
        const string sql =
            """
            insert into notes (id, space_id, path, text, version, title, description, sort, body, links)
            values (@id, @spaceId, @path, @text, 1, @Title, @Description, @Order, @body, @Links)
            """;

        await database.ExecuteAsync(
            sql, new { id, spaceId, path, text, page.Title, page.Description, page.Order, body = page.Text, page.Links });
        await AddVersionAsync(id, author, reason);
    }

    /// <summary>Returns the new version.</summary>
    public async Task<int> UpdateNoteAsync(Guid id, string path, string text, PageInfo page, NoteAuthor author, string reason)
    {
        const string sql =
            """
            update notes set path = @path, text = @text, version = version + 1, title = @Title, description = @Description,
                sort = @Order, body = @body, links = @Links, updated_at = now()
            where id = @id returning version
            """;

        var version = await database.QueryFirstOrDefaultAsync<int>(
            sql, new { id, path, text, page.Title, page.Description, page.Order, body = page.Text, page.Links });
        await AddVersionAsync(id, author, reason);

        return version;
    }

    private Task AddVersionAsync(Guid noteId, NoteAuthor author, string reason)
    {
        const string sql =
            """
            insert into note_versions (note_id, version, path, text, links, author_id, token_name, git_author, note)
            select id, version, path, text, links, @UserId, @TokenName, @GitAuthor, @reason from notes where id = @noteId
            """;

        return database.ExecuteAsync(sql, new { noteId, author.UserId, author.TokenName, author.GitAuthor, reason });
    }

    // ---- history ----

    public Task<List<NoteVersion>> GetVersionsAsync(Guid noteId)
    {
        const string sql =
            """
            select v.version, v.path, v.author_id as AuthorId, coalesce(u.name, v.git_author) as Author, v.token_name as TokenName, v.note, v.created_at as CreatedAt
            from note_versions v left join users u on u.id = v.author_id
            where v.note_id = @noteId order by v.version desc
            """;

        return database.QueryAsync<NoteVersion>(sql, new { noteId });
    }

    public async Task<NoteAuthor> GetLastAuthorAsync(Guid noteId)
    {
        const string sql =
            """
            select author_id as UserId, token_name as TokenName, git_author as GitAuthor from note_versions
            where note_id = @noteId order by version desc limit 1
            """;

        return (await database.QueryFirstOrDefaultAsync<NoteAuthor>(sql, new { noteId }))!;
    }

    public Task<string?> FindVersionTextAsync(Guid noteId, int version)
    {
        const string sql = "select text from note_versions where note_id = @noteId and version = @version";

        return database.QueryFirstOrDefaultAsync<string>(sql, new { noteId, version });
    }

    // ---- trash ----

    /// <param name="deletedBy">The user who deletes them, or null for a deletion in git.</param>
    public Task MoveToTrashAsync(Guid[] ids, Guid? deletedBy)
    {
        const string sql = "update notes set deleted_at = now(), deleted_by = @deletedBy where id = any(@ids)";

        return database.ExecuteAsync(sql, new { ids, deletedBy });
    }

    public Task<List<DeletedNote>> GetDeletedNotesAsync(Guid spaceId)
    {
        const string sql =
            """
            select id, path, title, deleted_at as DeletedAt from notes
            where space_id = @spaceId and deleted_at is not null order by deleted_at desc
            """;

        return database.QueryAsync<DeletedNote>(sql, new { spaceId });
    }

    public Task<bool> IsInTrashAsync(Guid id)
    {
        const string sql = "select exists (select from notes where id = @id and deleted_at is not null)";

        return database.QueryFirstOrDefaultAsync<bool>(sql, new { id });
    }

    /// <summary>The id of the note in the trash that was the last one at a path.</summary>
    public Task<Guid?> FindDeletedNoteIdAsync(Guid spaceId, string path)
    {
        const string sql =
            """
            select id from notes where space_id = @spaceId and path = @path and deleted_at is not null
            order by deleted_at desc limit 1
            """;

        return database.QueryFirstOrDefaultAsync<Guid?>(sql, new { spaceId, path });
    }

    /// <summary>Restores a note from the trash to a path. The caller has to add a version afterwards.</summary>
    public Task RestoreNoteAtAsync(Guid id, string path)
    {
        return database.ExecuteAsync("update notes set deleted_at = null, path = @path where id = @id", new { id, path });
    }

    /// <summary>
    /// Null when the note isn't in the trash. Counts as an update, because a site may have been published without the note.
    /// </summary>
    public Task<RestoredNote?> RestoreNoteAsync(Guid spaceId, Guid id)
    {
        const string sql =
            """
            update notes set deleted_at = null, updated_at = now()
            where space_id = @spaceId and id = @id and deleted_at is not null
            returning path, version
            """;

        return database.QueryFirstOrDefaultAsync<RestoredNote>(sql, new { spaceId, id });
    }

    /// <summary>Permanently deletes notes that are in the trash for longer than this, with their history.</summary>
    public Task DeleteOldTrashAsync(TimeSpan olderThan)
    {
        const string sql = "delete from notes where deleted_at < now() - @olderThan";

        return database.ExecuteAsync(sql, new { olderThan });
    }

    // ---- moves ----

    /// <summary>Blocks saves and moves in the space until the transaction ends.</summary>
    public Task LockSpaceForMoveAsync(Guid spaceId)
    {
        const string sql = "select from spaces where id = @spaceId for update";

        return database.ExecuteAsync(sql, new { spaceId });
    }

    /// <summary>
    /// Waits for a running move in the space, and blocks new moves until the transaction
    /// ends. Saves don't block each other.
    /// </summary>
    public Task LockSpaceForSaveAsync(Guid spaceId)
    {
        const string sql = "select from spaces where id = @spaceId for key share";

        return database.ExecuteAsync(sql, new { spaceId });
    }
}
