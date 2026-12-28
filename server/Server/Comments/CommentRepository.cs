using Server.Accounts;
using Server.Shared;

namespace Server.Comments;

/// <summary>
/// ReplyTo is the id of the parent comment; replies can't have replies. TokenName is set
/// when an access token wrote the comment.
/// </summary>
public sealed record Comment(
    Guid Id, Guid? ReplyTo, Guid? AuthorId, string? Author, string? TokenName, string Text, DateTime CreatedAt, DateTime? EditedAt, DateTime? ResolvedAt);

/// <summary>The methods that change a comment return false when it isn't on the note, or has another author.</summary>
public sealed class CommentRepository(Database database)
{
    public Task<List<Comment>> GetCommentsAsync(Guid noteId)
    {
        const string sql =
            """
            select c.id, c.reply_to as ReplyTo, c.author_id as AuthorId, u.name as Author, c.token_name as TokenName, c.text,
                c.created_at as CreatedAt, c.edited_at as EditedAt, c.resolved_at as ResolvedAt
            from comments c left join users u on u.id = c.author_id
            where c.note_id = @noteId order by c.created_at, c.id
            """;

        return database.QueryAsync<Comment>(sql, new { noteId });
    }

    public Task AddCommentAsync(Guid id, Guid noteId, Guid? replyTo, Caller author, string text)
    {
        const string sql =
            """
            insert into comments (id, note_id, reply_to, author_id, token_name, text)
            values (@id, @noteId, @replyTo, @UserId, @TokenName, @text)
            """;

        return database.ExecuteAsync(sql, new { id, noteId, replyTo, author.UserId, author.TokenName, text });
    }

    public async Task<bool> UpdateTextAsync(Guid noteId, Guid id, Guid authorId, string text)
    {
        const string sql =
            """
            update comments set text = @text, edited_at = now()
            where note_id = @noteId and id = @id and author_id = @authorId
            """;
        var changedRows = await database.ExecuteAsync(sql, new { noteId, id, authorId, text });

        return changedRows > 0;
    }

    public async Task<bool> DeleteCommentAsync(Guid noteId, Guid id, Guid authorId)
    {
        const string sql = "delete from comments where note_id = @noteId and id = @id and author_id = @authorId";
        var deletedRows = await database.ExecuteAsync(sql, new { noteId, id, authorId });

        return deletedRows > 0;
    }

    public async Task<bool> SetResolvedAsync(Guid noteId, Guid id, bool isResolved)
    {
        const string sql =
            """
            update comments set resolved_at = case when @isResolved then coalesce(resolved_at, now()) end
            where note_id = @noteId and id = @id and reply_to is null
            """;
        var changedRows = await database.ExecuteAsync(sql, new { noteId, id, isResolved });

        return changedRows > 0;
    }
}
