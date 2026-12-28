using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Comments;

public sealed record AddCommentRequest(string Text, Guid? ReplyTo = null);

/// <summary>Null values are not changed.</summary>
public sealed record UpdateCommentRequest(string? Text = null, bool? Resolved = null);

/// <summary>The page's path is a query parameter, because the comment's id is in the address.</summary>
[Route("api/spaces/{space}/comments")]
public sealed class CommentsController(CommentService commentService) : ApiController
{
    [HttpGet]
    public Task<List<Comment>> GetComments(string space, string path)
    {
        return commentService.GetCommentsAsync(Caller, space, path);
    }

    [HttpPost]
    public async Task<IActionResult> AddComment(string space, string path, AddCommentRequest request)
    {
        var id = await commentService.AddCommentAsync(Caller, space, path, request.Text, request.ReplyTo);

        return Ok(new { Id = id });
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> UpdateComment(string space, Guid id, string path, UpdateCommentRequest request)
    {
        if (request.Text is not null)
        {
            await commentService.UpdateTextAsync(Caller, space, path, id, request.Text);
        }

        if (request.Resolved is not null)
        {
            await commentService.SetResolvedAsync(Caller, space, path, id, request.Resolved.Value);
        }

        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteComment(string space, Guid id, string path)
    {
        await commentService.DeleteCommentAsync(Caller, space, path, id);

        return NoContent();
    }
}
