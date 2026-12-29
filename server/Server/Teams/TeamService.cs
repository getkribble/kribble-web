using Server.Accounts;
using Server.Pictures;
using Server.Shared;
using Server.Spaces;

namespace Server.Teams;

/// <summary>
/// Teams and their members. Not available to access tokens. Owners manage their team. Administrators
/// can manage every team, for example one without an owner, but don't get access to its spaces.
/// </summary>
public sealed class TeamService(
    TeamRepository teamRepository,
    AccountRepository accountRepository,
    AccountService accountService,
    PictureService pictureService,
    SpaceAccess spaceAccess,
    SpaceRepository spaceRepository,
    AuditLog auditLog,
    Database database)
{
    private const int MaxNameLength = 100;

    private const string PersonalTeamName = "Personal";
    private const string FirstPersonalSpaceName = "Notes";

    /// <summary>For an access token, only the teams of the spaces it can read.</summary>
    public async Task<List<Team>> GetTeamsAsync(Caller caller)
    {
        var teams = await teamRepository.GetTeamsAsync(caller.UserId);
        if (caller.TokenName is null)
        {
            return teams;
        }

        var spaces = await spaceAccess.GetSpacesAsync(caller);

        return teams.FindAll(team => spaces.Exists(space => space.Team == team.Slug));
    }

    public Task<List<TeamSize>> GetAllTeamsAsync(Caller caller)
    {
        caller.RequireAdmin();

        return teamRepository.GetAllTeamsAsync();
    }

    /// <summary>For members of the team, and for administrators. Personal teams can't be managed, not even by their owner.</summary>
    public async Task<Team> GetTeamAsync(Caller caller, string slug)
    {
        caller.RequirePerson();
        var team = await teamRepository.FindTeamAsync(slug, caller.UserId);
        var isVisible = team is not null && !team.IsPersonal && (team.IsMember || caller.IsAdmin);
        if (!isVisible)
        {
            throw new NotFoundException($"The team {slug} doesn't exist, or you aren't a member.");
        }

        return team!;
    }

    public async Task<Team> AddTeamAsync(Caller caller, string name, string slug)
    {
        caller.RequireAdmin();
        CheckName(name);
        if (!Slug.IsValid(slug))
        {
            throw new InvalidRequestException("The address of a team can only have lowercase letters, numbers and dashes.");
        }

        var team = new Team(Guid.CreateVersion7(), slug, name.Trim(), Picture: null, IsPersonal: false, IsMember: true, IsOwner: true);

        await using var transaction = await database.BeginTransactionAsync();
        try
        {
            await teamRepository.AddTeamAsync(team.Id, team.Slug, team.Name);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException("There is already a team with this name.");
        }

        await teamRepository.SetMemberAsync(team.Id, caller.UserId, isOwner: true);
        await transaction.CommitAsync();
        auditLog.Write(caller, $"added the team {slug}");

        return team;
    }

    /// <summary>Returns the caller's personal team, and adds it with a first space when they don't have one yet.</summary>
    public async Task<Team> GetOrAddPersonalTeamAsync(Caller caller)
    {
        caller.RequirePerson();
        var teams = await teamRepository.GetTeamsAsync(caller.UserId);
        var existingTeam = teams.Find(team => team.IsPersonal);
        if (existingTeam is not null)
        {
            return existingTeam;
        }

        if (!teams.Exists(team => team.IsMember))
        {
            throw new ForbiddenException("Only members of a team can have personal spaces.");
        }

        var newTeam = new Team(
            Guid.CreateVersion7(), Slug.AddRandomEnding("personal"), PersonalTeamName, Picture: null, IsPersonal: true, IsMember: true, IsOwner: true);
        var spaceId = Guid.CreateVersion7();

        await using var transaction = await database.BeginTransactionAsync();
        try
        {
            await teamRepository.AddPersonalTeamAsync(newTeam.Id, newTeam.Slug, newTeam.Name, caller.UserId);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException("Your personal spaces have just been set up. Reload the page.");
        }

        await teamRepository.SetMemberAsync(newTeam.Id, caller.UserId, isOwner: true);
        await spaceRepository.AddSpaceAsync(spaceId, Slug.AddRandomEnding("notes"), FirstPersonalSpaceName, newTeam.Id, Role.Writer);
        await spaceRepository.SetMemberAsync(spaceId, caller.UserId, Role.Owner);
        await transaction.CommitAsync();

        return newTeam;
    }

    public async Task RenameTeamAsync(Caller caller, string slug, string name)
    {
        var team = await RequireManagerAsync(caller, slug);
        CheckName(name);
        await teamRepository.RenameTeamAsync(team.Id, name.Trim());
    }

    public async Task SetTeamPictureAsync(Caller caller, string slug, Stream content, CancellationToken cancellationToken)
    {
        var team = await RequireManagerAsync(caller, slug);
        var hash = await pictureService.SavePictureAsync(content, cancellationToken);
        await teamRepository.SetTeamPictureAsync(team.Id, hash);
    }

    public async Task DeleteTeamPictureAsync(Caller caller, string slug)
    {
        var team = await RequireManagerAsync(caller, slug);
        await teamRepository.SetTeamPictureAsync(team.Id, null);
    }

    public async Task DeleteTeamAsync(Caller caller, string slug)
    {
        var team = await RequireManagerAsync(caller, slug);
        try
        {
            await teamRepository.DeleteTeamAsync(team.Id);
        }
        catch (BrokenReferenceException)
        {
            throw new ConflictException($"{team.Name} still has spaces. Delete them or move them to another team first.");
        }

        auditLog.Write(caller, $"deleted the team {slug}");
    }

    // ---- members ----

    public async Task<List<TeamMember>> GetMembersAsync(Caller caller, string slug)
    {
        caller.RequirePerson();
        var team = await GetTeamAsync(caller, slug);

        return await teamRepository.GetMembersAsync(team.Id);
    }

    public async Task SetMemberAsync(Caller caller, string slug, string email, bool isOwner)
    {
        var team = await RequireManagerAsync(caller, slug);
        var user = await accountRepository.FindUserByEmailAsync(email.Trim());
        if (user is null)
        {
            throw new NotFoundException("There is no account with this email address. Send them an invite.");
        }

        await teamRepository.SetMemberAsync(team.Id, user.Id, isOwner);
        auditLog.Write(caller, $"made {user.Email} {(isOwner ? "an owner" : "a member")} of the team {slug}");
    }

    /// <summary>
    /// Removes a member from a team and all its spaces. Spaces without another owner go to the caller,
    /// or to the owners of the team when the caller leaves it.
    /// </summary>
    public async Task DeleteMemberAsync(Caller caller, string slug, Guid userId)
    {
        caller.RequirePerson();
        var isLeaving = userId == caller.UserId;
        var team = isLeaving ? await GetTeamAsync(caller, slug) : await RequireManagerAsync(caller, slug);

        List<string> takenOverSpaces = [];
        await using var transaction = await database.BeginTransactionAsync();
        if (isLeaving)
        {
            await teamRepository.AddTeamOwnersToSpacesOwnedAloneAsync(team.Id, userId);
            await CheckOwnsNoSpaceAloneAsync(team, userId);
        }
        else
        {
            takenOverSpaces = await teamRepository.GetSpacesOwnedAloneAsync(team.Id, userId);
            await teamRepository.AddOwnerToSpacesOwnedAloneAsync(team.Id, userId, newOwnerId: caller.UserId);
        }

        await teamRepository.DeleteMemberAsync(team.Id, userId);
        await transaction.CommitAsync();
        auditLog.Write(caller, isLeaving ? $"left the team {slug}" : $"took {userId} out of the team {slug}");
        foreach (var space in takenOverSpaces)
        {
            auditLog.Write(caller, $"became the owner of the space {space}, because nobody else managed it");
        }
    }

    private async Task CheckOwnsNoSpaceAloneAsync(Team team, Guid userId)
    {
        var spaces = await teamRepository.GetSpacesOwnedAloneAsync(team.Id, userId);
        if (spaces.Count > 0)
        {
            throw new InvalidRequestException($"Only you manage {string.Join(", ", spaces)}. Let someone else manage it in the space settings first, or delete it.");
        }
    }

    public async Task<string> AddInviteAsync(Caller caller, string slug, bool isOwner)
    {
        var team = await RequireManagerAsync(caller, slug);

        var invite = await accountService.AddTeamInviteAsync(caller, team.Id, isOwner);
        auditLog.Write(caller, $"created an invite for {(isOwner ? "an owner" : "a member")} of the team {slug}");

        return invite;
    }

    /// <summary>Throws unless the caller is an owner of the team or an administrator.</summary>
    public async Task<Team> RequireManagerAsync(Caller caller, string slug)
    {
        caller.RequirePerson();
        var team = await GetTeamAsync(caller, slug);
        if (!team.IsOwner && !caller.IsAdmin)
        {
            throw new ForbiddenException($"Only an owner of {team.Name} can do this.");
        }

        return team;
    }

    private static void CheckName(string name)
    {
        if (name.Trim().Length is 0 or > MaxNameLength)
        {
            throw new InvalidRequestException($"The name of a team must have between 1 and {MaxNameLength} characters.");
        }
    }
}
