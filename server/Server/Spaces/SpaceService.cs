using Server.Accounts;
using Server.Publishing;
using Server.Shared;
using Server.Teams;

namespace Server.Spaces;

/// <summary>Adds, changes and deletes spaces and their members. Not available to access tokens.</summary>
public sealed class SpaceService(
    SpaceRepository spaceRepository,
    SpaceAccess spaceAccess,
    TeamRepository teamRepository,
    AccountRepository accountRepository,
    AccountService accountService,
    SiteService siteService,
    AuditLog auditLog,
    Database database)
{
    private const int MaxNameLength = 100;

    public async Task<Space> AddSpaceAsync(Caller caller, string name, string slug, string teamSlug, Role teamRole)
    {
        caller.RequirePerson();
        CheckName(name);
        CheckTeamRole(teamRole);
        if (!Slug.IsValid(slug))
        {
            throw new InvalidRequestException("The address of a space can only have lowercase letters, numbers and dashes.");
        }

        var team = await RequireTeamAsync(caller, teamSlug);
        if (team.IsPersonal)
        {
            slug = Slug.AddRandomEnding(slug);
        }

        var space = new Space(Guid.CreateVersion7(), slug, name.Trim(), team.Slug, team.IsPersonal, teamRole, Role: Role.Owner);

        await using var transaction = await database.BeginTransactionAsync();
        try
        {
            await spaceRepository.AddSpaceAsync(space.Id, space.Slug, space.Name, team.Id, teamRole);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException("There is already a space at this address.");
        }

        await spaceRepository.SetMemberAsync(space.Id, caller.UserId, Role.Owner);
        await transaction.CommitAsync();

        return space;
    }

    /// <summary>
    /// Changes a space, and moves it when <paramref name="teamSlug"/> is another team.
    /// Members with their own role in the space keep it.
    /// </summary>
    public async Task UpdateSpaceAsync(Caller caller, string slug, string name, string teamSlug, Role teamRole)
    {
        var space = await RequireOwnerAsync(caller, slug);
        CheckName(name);
        CheckTeamRole(teamRole);

        var isMoving = teamSlug != space.Team;
        var team = isMoving
            ? await RequireTeamAsync(caller, teamSlug)
            : await teamRepository.FindTeamAsync(teamSlug, caller.UserId);
        if (isMoving && team!.IsPersonal)
        {
            throw new InvalidRequestException("The space of a team can't become a personal space.");
        }

        await using var transaction = await database.BeginTransactionAsync();
        if (isMoving)
        {
            // An owner of only the old team would otherwise lose access.
            await spaceRepository.SetMemberAsync(space.Id, caller.UserId, Role.Owner);
        }

        await spaceRepository.UpdateSpaceAsync(space.Id, name.Trim(), team!.Id, teamRole);
        await transaction.CommitAsync();
        if (isMoving || teamRole != space.TeamRole)
        {
            auditLog.Write(caller, $"gave the team {teamSlug} the role {teamRole} in the space {slug}");
        }
    }

    private async Task<Team> RequireTeamAsync(Caller caller, string slug)
    {
        var team = await teamRepository.FindTeamAsync(slug, caller.UserId);
        if (team is null || !team.IsMember)
        {
            throw new NotFoundException($"The team {slug} doesn't exist, or you aren't a member.");
        }

        return team;
    }

    /// <summary>Deletes a space with everything in it, and unpublishes its sites.</summary>
    public async Task DeleteSpaceAsync(Caller caller, string slug)
    {
        var space = await RequireOwnerAsync(caller, slug);
        foreach (var hiddenSpaceId in await spaceRepository.GetHiddenSpaceIdsAsync(space.Id))
        {
            await siteService.DeleteSitesOfSpaceAsync(hiddenSpaceId);
        }

        await siteService.DeleteSitesOfSpaceAsync(space.Id);
        await spaceRepository.DeleteSpaceAsync(space.Id);
        auditLog.Write(caller, $"deleted the space {slug}");
    }

    public async Task<List<Member>> GetMembersAsync(Caller caller, string slug)
    {
        var space = await RequireRoleAsync(caller, slug, Role.Reader);

        return await spaceRepository.GetMembersAsync(space.Id);
    }

    public async Task SetMemberAsync(Caller caller, string slug, string email, Role role)
    {
        var space = await RequireOwnerAsync(caller, slug);
        space.RequireNotPersonal();
        CheckMemberRole(role);
        var user = await accountRepository.FindUserByEmailAsync(email.Trim());
        if (user is null)
        {
            throw new NotFoundException("There is no account with this email address. Send them an invite.");
        }

        await using var transaction = await database.BeginTransactionAsync();
        await spaceRepository.SetMemberAsync(space.Id, user.Id, role);
        await CheckHasOwnerAsync(space.Id);
        await transaction.CommitAsync();
        auditLog.Write(caller, $"gave {user.Email} the role {role} in the space {slug}");
    }

    public async Task DeleteMemberAsync(Caller caller, string slug, Guid userId)
    {
        caller.RequirePerson();

        // Every member can leave; only owners can remove others.
        var isLeaving = userId == caller.UserId;
        var space = await RequireRoleAsync(caller, slug, isLeaving ? Role.Reader : Role.Owner);

        await using var transaction = await database.BeginTransactionAsync();
        await spaceRepository.DeleteMemberAsync(space.Id, userId);
        await CheckHasOwnerAsync(space.Id);
        await transaction.CommitAsync();
        auditLog.Write(caller, isLeaving ? $"left the space {slug}" : $"took {userId} out of the space {slug}");
    }

    public async Task<string> AddInviteAsync(Caller caller, string slug, Role role)
    {
        var space = await RequireOwnerAsync(caller, slug);
        space.RequireNotPersonal();
        CheckMemberRole(role);

        var invite = await accountService.AddSpaceInviteAsync(caller, space.Id, role);
        auditLog.Write(caller, $"created an invite with the role {role} in the space {slug}");

        return invite;
    }

    private Task<Space> RequireOwnerAsync(Caller caller, string slug)
    {
        caller.RequirePerson();

        return RequireRoleAsync(caller, slug, Role.Owner);
    }

    /// <summary>Refuses the hidden space of a git branch, which has no members or settings of its own.</summary>
    private async Task<Space> RequireRoleAsync(Caller caller, string slug, Role minimumRole)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, minimumRole);
        if (space.ParentId is not null)
        {
            throw new InvalidRequestException("This is a git branch. Open the settings of its space.");
        }

        return space;
    }

    /// <summary>Has to be called before the commit, so that an exception rolls the change back.</summary>
    private async Task CheckHasOwnerAsync(Guid spaceId)
    {
        var hasOwner = await spaceRepository.HasOwnerAsync(spaceId);
        if (!hasOwner)
        {
            throw new InvalidRequestException("A space needs an owner. Make someone else an owner first.");
        }
    }

    private static void CheckName(string name)
    {
        if (name.Trim().Length is 0 or > MaxNameLength)
        {
            throw new InvalidRequestException($"The name of a space must have between 1 and {MaxNameLength} characters.");
        }
    }

    private static void CheckTeamRole(Role role)
    {
        if (role is < Role.None or > Role.Writer)
        {
            throw new InvalidRequestException("The team can read, write, or do nothing.");
        }
    }

    private static void CheckMemberRole(Role role)
    {
        if (role is < Role.Reader or > Role.Owner)
        {
            throw new InvalidRequestException("A member is a reader, a writer or an owner.");
        }
    }
}
