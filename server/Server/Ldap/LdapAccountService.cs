using System.Net.Sockets;
using System.Security.Authentication;
using Novell.Directory.Ldap;
using Server.Accounts;
using Server.Shared;
using Server.Spaces;
using Server.Teams;

namespace Server.Ldap;

/// <summary>The directory's groups set the teams and roles of these accounts.</summary>
public sealed class LdapAccountService(
    LdapDirectories ldapDirectories,
    AccountRepository accountRepository,
    TeamRepository teamRepository,
    SpaceRepository spaceRepository,
    Database database,
    ILogger<LdapAccountService> logger)
{
    /// <summary>
    /// Checks a password with each directory, and creates or updates the account of the user.
    /// Null when no directory accepts it; the account may still have a password in Kribble.
    /// </summary>
    public async Task<User?> SignInAsync(string login, string password)
    {
        foreach (var directory in ldapDirectories.All)
        {
            try
            {
                var person = await directory.CheckPasswordAsync(login, password);
                if (person is not null)
                {
                    return await SaveAccountAsync(directory.Settings, login, person);
                }
            }
            catch (Exception exception) when (IsConnectionProblem(exception))
            {
                logger.LogWarning(exception, "The directory {Directory} can't be reached", directory.Settings.Name);
            }
        }

        return null;
    }

    /// <summary>
    /// Looks up all accounts from directories. Users who are missing there lose access,
    /// and the others get the teams and roles of their current groups.
    /// </summary>
    public async Task SyncAllAccountsAsync()
    {
        var directoryNames = ldapDirectories.All.Select(directory => directory.Settings.Name).ToArray();
        foreach (var login in await accountRepository.DisableUsersOfOtherDirectoriesAsync(directoryNames))
        {
            logger.LogInformation("{Login} lost access, because the directory was removed from the settings", login);
        }

        foreach (var directory in ldapDirectories.All)
        {
            try
            {
                await SyncAccountsAsync(directory);
            }
            catch (Exception exception) when (IsConnectionProblem(exception))
            {
                // The directory can't be reached, so no account is disabled.
                logger.LogWarning(exception, "The directory {Directory} can't be reached", directory.Settings.Name);
            }
        }
    }

    private async Task SyncAccountsAsync(LdapDirectory directory)
    {
        var users = await accountRepository.GetDirectoryUsersAsync(directory.Settings.Name);
        foreach (var user in users)
        {
            try
            {
                await SyncAccountAsync(directory, user);
            }
            catch (AmbiguousLoginException exception)
            {
                logger.LogWarning(exception, "{Login} matches several people in the directory {Directory} and keeps access", user.Login, directory.Settings.Name);
            }
        }
    }

    private async Task SyncAccountAsync(LdapDirectory directory, DirectoryUser user)
    {
        // A login can be given to another person when its owner leaves.
        var person = await directory.FindPersonAsync(user.Login);
        if (person is not null && person.Id == user.DirectoryId)
        {
            await SaveAccountAsync(directory.Settings, user.Login, person);
            return;
        }

        var wasDisabled = await accountRepository.DisableUserAsync(user.Id);
        if (wasDisabled)
        {
            logger.LogInformation("{Login} wasn't found in the directory {Directory} and lost access", user.Login, directory.Settings.Name);
        }
    }

    /// <summary>
    /// Stores the directory's data of a person, and returns the account. Null when their
    /// email address belongs to an account that they can't take over.
    /// </summary>
    private async Task<User?> SaveAccountAsync(LdapSettings settings, string login, LdapPerson person)
    {
        await using var transaction = await database.BeginTransactionAsync();
        await accountRepository.LockUsersAsync();

        var userId = await FindOrAddUserAsync(settings.Name, person);
        if (userId is null)
        {
            return null;
        }

        var id = userId.Value;
        await accountRepository.SetDirectoryAsync(id, settings.Name, person.Id, login);
        if (person.GroupDns is not null)
        {
            var isOwnerByTeam = GetTeams(settings.TeamGroups, person.GroupDns);
            await teamRepository.SetDirectoryTeamsAsync(id, isOwnerByTeam);
            var rolesBySpace = GetRolesBySpace(settings.SpaceGroups, person.GroupDns);
            await spaceRepository.SetDirectoryRolesAsync(id, rolesBySpace);
        }

        var user = await accountRepository.FindUserAsync(id);
        await transaction.CommitAsync();

        return user;
    }

    private async Task<Guid?> FindOrAddUserAsync(string directory, LdapPerson person)
    {
        var knownUser = await accountRepository.FindUserByDirectoryIdAsync(directory, person.Id);
        if (knownUser is not null)
        {
            return knownUser.Id;
        }

        var userWithEmail = await accountRepository.FindUserByEmailAsync(person.Email);
        if (userWithEmail is not null)
        {
            // An email address must not give access to the account of another directory user. Disabled accounts
            // are allowed, because a returning person can have a new id.
            var canHaveAccount = userWithEmail.Directory is null || userWithEmail.IsDisabled;
            if (!canHaveAccount)
            {
                logger.LogWarning(
                    "Someone from the directory {Directory} can't sign in, because the account {Email} belongs to someone else from a directory",
                    directory, person.Email);

                return null;
            }

            // Whoever used the account before may be someone else, who only knew the address. Administrators
            // were chosen, and need their password when the directory can't be reached.
            if (!userWithEmail.IsAdmin || userWithEmail.IsDisabled)
            {
                await accountRepository.RemoveCredentialsAsync(userWithEmail.Id, person.Name);
            }

            return userWithEmail.Id;
        }

        var isFirstUser = !await accountRepository.HasUsersAsync();
        var newUser = new User(Guid.CreateVersion7(), person.Email, person.Name, PasswordHash: null, IsAdmin: isFirstUser);
        await accountRepository.AddUserAsync(newUser);
        if (isFirstUser)
        {
            await teamRepository.AddOwnerToAllTeamsAsync(newUser.Id);
        }

        return newUser.Id;
    }

    /// <summary>The teams that the groups give access to, by address. The value is true for owners.</summary>
    private static Dictionary<string, bool> GetTeams(LdapTeamGroup[] teamGroups, IReadOnlyList<string> groupDns)
    {
        return teamGroups
            .Where(teamGroup => groupDns.Contains(teamGroup.Group, StringComparer.OrdinalIgnoreCase))
            .GroupBy(teamGroup => teamGroup.Team)
            .ToDictionary(team => team.Key, team => team.Any(teamGroup => teamGroup.IsOwner));
    }

    private static Dictionary<string, Role> GetRolesBySpace(LdapSpaceGroup[] groupRoles, IReadOnlyList<string> groupDns)
    {
        var rolesBySpace = new Dictionary<string, Role>();
        foreach (var groupRole in groupRoles)
        {
            if (!groupDns.Contains(groupRole.Group, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var highestRole = rolesBySpace.GetValueOrDefault(groupRole.Space, Role.None);
            if (groupRole.Role > highestRole)
            {
                rolesBySpace[groupRole.Space] = groupRole.Role;
            }
        }

        return rolesBySpace;
    }

    private static bool IsConnectionProblem(Exception exception)
    {
        return exception is LdapException or IOException or OperationCanceledException or SocketException or AuthenticationException;
    }
}
