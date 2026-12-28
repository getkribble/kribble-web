using Server.Accounts;
using Server.Notes;
using Server.Shared;

namespace Server.Comments;

/// <summary>
/// Every reader of a page can comment on it and resolve its comments. Only the author can change or delete a comment.
/// </summary>
public sealed class CommentService(CommentRepository commentRepository, NoteService noteService)
{
    private const int MaxTextLength = 20_000;

    public async Task<List<Comment>> GetCommentsAsync(Caller caller, string space, string path)
    {
        var note = await noteService.GetNoteAsync(caller, space, path);

        return await commentRepository.GetCommentsAsync(note.Id);
    }

    public async Task<Guid> AddCommentAsync(Caller caller, string space, string path, string text, Guid? replyTo)
    {
        RequireWriteAccess(caller);
        CheckText(text);

        var note = await noteService.GetNoteAsync(caller, space, path);
        if (replyTo is not null)
        {
            var comments = await commentRepository.GetCommentsAsync(note.Id);
            var canBeRepliedTo = comments.Any(comment => comment.Id == replyTo && comment.ReplyTo is null);
            if (!canBeRepliedTo)
            {
                throw new NotFoundException("The comment you are replying to was deleted.");
            }
        }

        var id = Guid.CreateVersion7();
        await commentRepository.AddCommentAsync(id, note.Id, replyTo, caller, text.Trim());

        return id;
    }

    public async Task UpdateTextAsync(Caller caller, string space, string path, Guid id, string text)
    {
        RequireWriteAccess(caller);
        CheckText(text);

        var note = await noteService.GetNoteAsync(caller, space, path);
        var wasUpdated = await commentRepository.UpdateTextAsync(note.Id, id, caller.UserId, text.Trim());
        if (!wasUpdated)
        {
            throw CommentNotFound();
        }
    }

    public async Task DeleteCommentAsync(Caller caller, string space, string path, Guid id)
    {
        RequireWriteAccess(caller);

        var note = await noteService.GetNoteAsync(caller, space, path);
        var wasDeleted = await commentRepository.DeleteCommentAsync(note.Id, id, caller.UserId);
        if (!wasDeleted)
        {
            throw CommentNotFound();
        }
    }

    public async Task SetResolvedAsync(Caller caller, string space, string path, Guid id, bool isResolved)
    {
        RequireWriteAccess(caller);

        var note = await noteService.GetNoteAsync(caller, space, path);
        var wasUpdated = await commentRepository.SetResolvedAsync(note.Id, id, isResolved);
        if (!wasUpdated)
        {
            throw CommentNotFound();
        }
    }

    private static NotFoundException CommentNotFound()
    {
        return new NotFoundException("This comment doesn't exist, or it isn't yours.");
    }

    private static void CheckText(string text)
    {
        if (text.Trim().Length is 0 or > MaxTextLength)
        {
            throw new InvalidRequestException($"A comment must have between 1 and {MaxTextLength} characters.");
        }
    }

    private static void RequireWriteAccess(Caller caller)
    {
        if (!caller.CanWrite)
        {
            throw new ForbiddenException("This access token is read-only.");
        }
    }
}
