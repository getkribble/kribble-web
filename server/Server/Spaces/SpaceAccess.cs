using Server.Accounts;
using Server.Shared;

namespace Server.Spaces;

/// <summary>
/// Decides what a caller may do in a space. Every service method that uses a space's
/// contents has to get the space from this class.
/// </summary>
public sealed class SpaceAccess(SpaceRepository spaceRepository)
{
    /// <summary>
    /// Returns the space when the caller has at least this role in it. Throws a 404 when they
    /// can't see the space, and a 403 when their role is too low.
    /// </summary>
    public async Task<Space> RequireRoleAsync(Caller caller, string slug, Role minimumRole)
    {
        var space = await spaceRepository.FindSpaceAsync(slug, caller.UserId);
        var callerRole = space is null ? Role.None : GetCallerRole(space, caller);
        if (space is null || callerRole == Role.None)
        {
            // The same error for both cases, so that it doesn't reveal the existence of the space.
            throw new NotFoundException($"The space {slug} doesn't exist, or you don't have access to it.");
        }

        if (callerRole < minimumRole)
        {
            throw new ForbiddenException(minimumRole == Role.Owner
                ? $"Only an owner of {space.Name} can do this."
                : $"You only have read access to {space.Name}.");
        }

        return space with { Role = callerRole };
    }

    /// <summary>The spaces that the caller can at least read: all, or those of the team with this address.</summary>
    public async Task<List<Space>> GetSpacesAsync(Caller caller, string? team = null)
    {
        var visibleSpaces = new List<Space>();
        foreach (var space in await spaceRepository.GetSpacesAsync(caller.UserId))
        {
            var callerRole = GetCallerRole(space, caller);
            var isInTeam = team is null || space.Team == team;
            if (isInTeam && callerRole > Role.None)
            {
                visibleSpaces.Add(space with { Role = callerRole });
            }
        }

        return visibleSpaces;
    }

    /// <summary>
    /// The user's own role, or a lower one for an access token, which can be limited to
    /// some spaces or to reading, and is never an owner.
    /// </summary>
    private static Role GetCallerRole(Space space, Caller caller)
    {
        var isAccessToken = caller.TokenName is not null;
        if (!isAccessToken)
        {
            return space.Role;
        }

        if (caller.SpaceIds is not null && !caller.SpaceIds.Contains(space.PermissionSpaceId))
        {
            return Role.None;
        }

        var highestTokenRole = caller.CanWrite ? Role.Writer : Role.Reader;

        return space.Role < highestTokenRole ? space.Role : highestTokenRole;
    }
}
