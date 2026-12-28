using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Notes;

/// <summary>BaseVersion is the version that the text was made from, or 0 for a new page.</summary>
public sealed record SaveNoteRequest(string Text, int BaseVersion);

public sealed record MoveRequest(string From, string To);

/// <summary>The address of a page contains its path, such as guides/quests.md.</summary>
[Route("api/spaces/{space}")]
public sealed class NotesController(NoteService noteService) : ApiController
{
    [HttpGet("notes")]
    public Task<List<NoteSummary>> GetNotes(string space)
    {
        return noteService.GetNotesAsync(Caller, space);
    }

    [HttpGet("notes/{**path}")]
    public Task<Note> GetNote(string space, string path)
    {
        return noteService.GetNoteAsync(Caller, space, path);
    }

    [HttpPut("notes/{**path}")]
    public Task<SavedNote> SaveNote(string space, string path, SaveNoteRequest request)
    {
        return noteService.SaveNoteAsync(Caller, space, path, request.Text, request.BaseVersion);
    }

    [HttpDelete("notes/{**path}")]
    public async Task<IActionResult> Delete(string space, string path)
    {
        await noteService.DeleteAsync(Caller, space, path);

        return NoContent();
    }

    [HttpPost("move")]
    public async Task<IActionResult> Move(string space, MoveRequest request)
    {
        await noteService.MoveAsync(Caller, space, request.From, request.To);

        return NoContent();
    }

    [HttpGet("versions/{**path}")]
    public Task<List<NoteVersion>> GetVersions(string space, string path)
    {
        return noteService.GetVersionsAsync(Caller, space, path);
    }

    [HttpGet("version/{version:int}/{**path}")]
    public async Task<IActionResult> GetVersionText(string space, int version, string path)
    {
        var text = await noteService.GetVersionTextAsync(Caller, space, path, version);

        return Ok(new { Text = text });
    }

    [HttpGet("trash")]
    public Task<List<DeletedNote>> GetDeletedNotes(string space)
    {
        return noteService.GetDeletedNotesAsync(Caller, space);
    }

    [HttpPost("trash/{id:guid}/restore")]
    public async Task<IActionResult> RestoreNote(string space, Guid id)
    {
        var path = await noteService.RestoreNoteAsync(Caller, space, id);

        return Ok(new { Path = path });
    }
}
