using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Teams;

public sealed record AddTeamRequest(string Name, string Slug);
public sealed record RenameTeamRequest(string Name);
public sealed record SetTeamMemberRequest(string Email, bool IsOwner);
public sealed record AddTeamInviteRequest(bool IsOwner);

[Route("api/teams")]
public sealed class TeamsController(TeamService teamService) : ApiController
{
    [HttpGet]
    public Task<List<Team>> GetTeams()
    {
        return teamService.GetTeamsAsync(Caller);
    }

    [HttpGet("all")]
    public Task<List<TeamSize>> GetAllTeams()
    {
        return teamService.GetAllTeamsAsync(Caller);
    }

    [HttpPost]
    public Task<Team> AddTeam(AddTeamRequest request)
    {
        return teamService.AddTeamAsync(Caller, request.Name, request.Slug);
    }

    /// <summary>Returns the caller's personal team, and adds it when they don't have one yet.</summary>
    [HttpPost("personal")]
    public Task<Team> GetOrAddPersonalTeam()
    {
        return teamService.GetOrAddPersonalTeamAsync(Caller);
    }

    /// <summary>For members of the team, and for administrators.</summary>
    [HttpGet("{team}")]
    public Task<Team> GetTeam(string team)
    {
        return teamService.GetTeamAsync(Caller, team);
    }

    [HttpPut("{team}")]
    public async Task<IActionResult> RenameTeam(string team, RenameTeamRequest request)
    {
        await teamService.RenameTeamAsync(Caller, team, request.Name);

        return NoContent();
    }

    /// <summary>The body of the request is the picture itself.</summary>
    [HttpPut("{team}/picture")]
    public async Task<IActionResult> SetTeamPicture(string team, CancellationToken cancellationToken)
    {
        await teamService.SetTeamPictureAsync(Caller, team, Request.Body, cancellationToken);

        return NoContent();
    }

    [HttpDelete("{team}/picture")]
    public async Task<IActionResult> DeleteTeamPicture(string team)
    {
        await teamService.DeleteTeamPictureAsync(Caller, team);

        return NoContent();
    }

    /// <summary>Only a team without spaces can be deleted.</summary>
    [HttpDelete("{team}")]
    public async Task<IActionResult> DeleteTeam(string team)
    {
        await teamService.DeleteTeamAsync(Caller, team);

        return NoContent();
    }

    // ---- members ----

    [HttpGet("{team}/members")]
    public Task<List<TeamMember>> GetMembers(string team)
    {
        return teamService.GetMembersAsync(Caller, team);
    }

    [HttpPost("{team}/members")]
    public async Task<IActionResult> SetMember(string team, SetTeamMemberRequest request)
    {
        await teamService.SetMemberAsync(Caller, team, request.Email, request.IsOwner);

        return NoContent();
    }

    [HttpDelete("{team}/members/{userId:guid}")]
    public async Task<IActionResult> DeleteMember(string team, Guid userId)
    {
        await teamService.DeleteMemberAsync(Caller, team, userId);

        return NoContent();
    }

    [HttpPost("{team}/invites")]
    public async Task<IActionResult> AddInvite(string team, AddTeamInviteRequest request)
    {
        var invite = await teamService.AddInviteAsync(Caller, team, request.IsOwner);

        return Ok(new { Invite = invite });
    }
}
