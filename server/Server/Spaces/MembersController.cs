using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Spaces;

public sealed record SetMemberRequest(string Email, Role Role);
public sealed record AddInviteRequest(Role Role);

[Route("api/spaces/{space}")]
public sealed class MembersController(SpaceService spaceService) : ApiController
{
    [HttpGet("members")]
    public Task<List<Member>> GetMembers(string space)
    {
        return spaceService.GetMembersAsync(Caller, space);
    }

    [HttpPost("members")]
    public async Task<IActionResult> SetMember(string space, SetMemberRequest request)
    {
        await spaceService.SetMemberAsync(Caller, space, request.Email, request.Role);

        return NoContent();
    }

    [HttpDelete("members/{userId:guid}")]
    public async Task<IActionResult> DeleteMember(string space, Guid userId)
    {
        await spaceService.DeleteMemberAsync(Caller, space, userId);

        return NoContent();
    }

    [HttpPost("invites")]
    public async Task<IActionResult> AddInvite(string space, AddInviteRequest request)
    {
        var invite = await spaceService.AddInviteAsync(Caller, space, request.Role);

        return Ok(new { Invite = invite });
    }
}
