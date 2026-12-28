using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Spaces;

/// <summary>Team is the address of the team, and TeamRole the role of its members in the space.</summary>
public sealed record AddSpaceRequest(string Name, string Slug, string Team, Role TeamRole = Role.Writer);
public sealed record UpdateSpaceRequest(string Name, string Team, Role TeamRole);

[Route("api/spaces")]
public sealed class SpacesController(SpaceService spaceService, SpaceAccess spaceAccess) : ApiController
{
    [HttpGet]
    public Task<List<Space>> GetSpaces()
    {
        return spaceAccess.GetSpacesAsync(Caller);
    }

    [HttpPost]
    public Task<Space> AddSpace(AddSpaceRequest request)
    {
        return spaceService.AddSpaceAsync(Caller, request.Name, request.Slug, request.Team, request.TeamRole);
    }

    [HttpGet("{space}")]
    public Task<Space> GetSpace(string space)
    {
        return spaceAccess.RequireRoleAsync(Caller, space, Role.Reader);
    }

    [HttpPut("{space}")]
    public async Task<IActionResult> UpdateSpace(string space, UpdateSpaceRequest request)
    {
        await spaceService.UpdateSpaceAsync(Caller, space, request.Name, request.Team, request.TeamRole);

        return NoContent();
    }

    [HttpDelete("{space}")]
    public async Task<IActionResult> DeleteSpace(string space)
    {
        await spaceService.DeleteSpaceAsync(Caller, space);

        return NoContent();
    }
}
