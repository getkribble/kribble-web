using System.Net.Mail;
using System.Text;
using Server.Ldap;
using Server.Shared;
using Server.Spaces;
using Server.Teams;

namespace Server.Accounts;

public sealed class AccountService(
    AccountRepository accountRepository,
    TeamRepository teamRepository,
    SpaceRepository spaceRepository,
    LdapAccountService ldapAccountService,
    AuditLog auditLog,
    Database database)
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(7);

    private const int MaxNameLength = 100;
    private const int MinPasswordLength = 10;
    private const int MaxPasswordBytes = 72; // bcrypt ignores the rest
    private const int GeneratedPasswordLength = 20;
    private const int MaxTokenDays = 3650;

    // Checked when there is no such account. Otherwise a quicker response would reveal which accounts exist.
    private static readonly string HashOfNoPassword = BCrypt.Net.BCrypt.HashPassword(Secrets.Create());

    /// <summary>
    /// The first account administers the server and owns its first team. All others need an invite to a team or space.
    /// </summary>
    public async Task<User> RegisterAsync(string email, string name, string password, string? invite)
    {
        email = email.Trim();
        name = name.Trim();

        // It also accepts a name around the address, which could look like someone else's in commits.
        var isPlainAddress = MailAddress.TryCreate(email, out var parsedEmail) && parsedEmail.Address == email;
        if (!isPlainAddress)
        {
            throw new InvalidRequestException("Enter a valid email address.");
        }

        if (name.Length is 0 or > MaxNameLength)
        {
            throw new InvalidRequestException("Enter your name.");
        }

        CheckPassword(password);

        await using var transaction = await database.BeginTransactionAsync();

        // Only one request can create the first account.
        await accountRepository.LockUsersAsync();
        var isFirstUser = !await accountRepository.HasUsersAsync();
        var redeemedInvite = invite is null ? null : await accountRepository.RedeemInviteAsync(invite);
        if (!isFirstUser && redeemedInvite is null)
        {
            throw new ForbiddenException("A valid invite is required to create an account. Invites work once and expire after a week.");
        }

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(password);
        var user = new User(Guid.CreateVersion7(), email, name, passwordHash, IsAdmin: isFirstUser);
        try
        {
            await accountRepository.AddUserAsync(user);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException("There is already an account with this email address.");
        }

        if (isFirstUser)
        {
            await teamRepository.AddOwnerToAllTeamsAsync(user.Id);
        }

        if (redeemedInvite?.TeamId is not null)
        {
            await teamRepository.SetMemberAsync(redeemedInvite.TeamId.Value, user.Id, redeemedInvite.IsTeamOwner);
        }

        if (redeemedInvite?.SpaceId is not null && redeemedInvite.Role > Role.None)
        {
            await spaceRepository.SetMemberAsync(redeemedInvite.SpaceId.Value, user.Id, redeemedInvite.Role);
        }

        await transaction.CommitAsync();
        auditLog.Write(user.Email, "created an account");

        return user;
    }

    /// <summary>
    /// Returns the secret for the session cookie. The login is an email address, or any
    /// name that an LDAP directory accepts.
    /// </summary>
    public async Task<string> SignInAsync(string login, string password)
    {
        login = login.Trim();
        var directoryUser = await ldapAccountService.SignInAsync(login, password);
        if (directoryUser is not null)
        {
            auditLog.Write(directoryUser.Email, $"signed in with {directoryUser.Directory}");

            return await StartSessionAsync(directoryUser.Id);
        }

        // Also when a directory can't be reached, so that administrators with a password can still sign in.
        var user = await accountRepository.FindUserByEmailAsync(login);
        var isPasswordCorrect = BCrypt.Net.BCrypt.Verify(password, user?.PasswordHash ?? HashOfNoPassword);
        if (user?.PasswordHash is null || user.IsDisabled || !isPasswordCorrect)
        {
            auditLog.Write(login, "couldn't sign in");

            throw new UnauthorizedException("The username or password is incorrect.");
        }

        auditLog.Write(user.Email, "signed in");

        return await StartSessionAsync(user.Id);
    }

    public async Task<string> StartSessionAsync(Guid userId)
    {
        var session = Secrets.Create();
        await accountRepository.AddSessionAsync(session, userId, SessionLifetime);

        return session;
    }

    public Task EndSessionAsync(string session)
    {
        return accountRepository.DeleteSessionAsync(session);
    }

    public Task<bool> HasUsersAsync()
    {
        return accountRepository.HasUsersAsync();
    }

    /// <summary>Changes the caller's password and ends all their sessions.</summary>
    public async Task ChangePasswordAsync(Caller caller, string currentPassword, string newPassword)
    {
        caller.RequirePerson();
        CheckPassword(newPassword);

        var user = await accountRepository.FindUserByEmailAsync(caller.Email);
        if (user?.Directory is not null && user.PasswordHash is null)
        {
            throw new ForbiddenException($"Your password is managed by {user.Directory}. Change it there.");
        }

        if (user?.PasswordHash is null || !BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
        {
            throw new ForbiddenException("The current password is incorrect.");
        }

        await SetPasswordAsync(user.Id, newPassword);
        auditLog.Write(caller, "changed their password");
    }

    /// <summary>
    /// Sets a random password and returns it. Checks no rights: only for the command line of the server.
    /// </summary>
    public async Task<string> ResetPasswordAsync(string email)
    {
        var user = await accountRepository.FindUserByEmailAsync(email.Trim());
        if (user is null)
        {
            throw new NotFoundException($"There is no account with the address {email}.");
        }

        var password = Secrets.Create()[..GeneratedPasswordLength];
        await SetPasswordAsync(user.Id, password);

        return password;
    }

    private async Task SetPasswordAsync(Guid userId, string password)
    {
        await using var transaction = await database.BeginTransactionAsync();
        await accountRepository.SetPasswordHashAsync(userId, BCrypt.Net.BCrypt.HashPassword(password));
        await accountRepository.DeleteSessionsOfUserAsync(userId);
        await transaction.CommitAsync();
    }

    public Task<List<Administrator>> GetAdministratorsAsync(Caller caller)
    {
        caller.RequireAdmin();

        return accountRepository.GetAdministratorsAsync();
    }

    public async Task AddAdministratorAsync(Caller caller, string email)
    {
        caller.RequireAdmin();
        var user = await AddAdministratorAsync(email);
        auditLog.Write(caller, $"made {user.Email} an administrator");
    }

    /// <summary>Checks no rights: only for the command line of the server.</summary>
    public async Task<User> AddAdministratorAsync(string email)
    {
        var user = await accountRepository.FindUserByEmailAsync(email.Trim());
        if (user is null)
        {
            throw new NotFoundException("There is no account with this email address.");
        }

        if (user.IsDisabled)
        {
            throw new ConflictException("This account is disabled, because its owner was removed from the directory.");
        }

        await accountRepository.SetAdministratorAsync(user.Id, isAdmin: true);

        return user;
    }

    public async Task DeleteAdministratorAsync(Caller caller, Guid userId)
    {
        caller.RequireAdmin();

        await using var transaction = await database.BeginTransactionAsync();

        // Otherwise two administrators could remove each other at the same time.
        await accountRepository.LockUsersAsync();
        var administrators = await accountRepository.GetAdministratorsAsync();
        var administrator = administrators.Find(item => item.UserId == userId);
        if (administrator is null)
        {
            throw new NotFoundException("This user isn't an administrator.");
        }

        if (administrators.Count == 1)
        {
            throw new ConflictException("This is the only administrator. Add another one first.");
        }

        await accountRepository.SetAdministratorAsync(userId, isAdmin: false);
        await transaction.CommitAsync();
        auditLog.Write(caller, $"removed the administrator role of {administrator.Email}");
    }

    /// <summary>Creates an invite for one person. The calling method has to check the rights.</summary>
    public Task<string> AddTeamInviteAsync(Caller caller, Guid teamId, bool isOwner)
    {
        return AddInviteAsync(caller, new Invite(teamId, isOwner, SpaceId: null, Role.None));
    }

    /// <summary>Like <see cref="AddTeamInviteAsync"/>, for a single space.</summary>
    public Task<string> AddSpaceInviteAsync(Caller caller, Guid spaceId, Role role)
    {
        return AddInviteAsync(caller, new Invite(TeamId: null, IsTeamOwner: false, spaceId, role));
    }

    private async Task<string> AddInviteAsync(Caller caller, Invite invite)
    {
        var secret = Secrets.Create();
        await accountRepository.AddInviteAsync(secret, invite, caller.UserId, InviteLifetime);

        return secret;
    }

    public Task<List<AccessToken>> GetTokensAsync(Caller caller)
    {
        caller.RequirePerson();

        return accountRepository.GetTokensAsync(caller.UserId);
    }

    /// <summary>
    /// Returns the token's secret, which isn't stored. Null <paramref name="spaceIds"/>
    /// allow all spaces, and without <paramref name="days"/> the token never expires.
    /// </summary>
    public async Task<string> AddTokenAsync(Caller caller, string name, bool canWrite, Guid[]? spaceIds, int? days)
    {
        caller.RequirePerson();
        name = name.Trim();
        if (name.Length is 0 or > MaxNameLength)
        {
            throw new InvalidRequestException("Enter a name for the token.");
        }

        if (days is < 1 or > MaxTokenDays)
        {
            throw new InvalidRequestException("A token must expire after 1 day to 10 years.");
        }

        DateTime? expiresAt = days is null ? null : DateTime.UtcNow.AddDays(days.Value);

        // The prefix identifies the token for users and secret scanners.
        var token = $"{Product.Current.Command}_{Secrets.Create()}";
        await accountRepository.AddTokenAsync(Guid.CreateVersion7(), caller.UserId, token, name, canWrite, spaceIds, expiresAt);
        auditLog.Write(caller, $"created the access token {name}, which can {(canWrite ? "write" : "read")}");

        return token;
    }

    public async Task DeleteTokenAsync(Caller caller, Guid id)
    {
        caller.RequirePerson();
        await accountRepository.DeleteTokenAsync(id, caller.UserId);
        auditLog.Write(caller, "deleted an access token");
    }

    private static void CheckPassword(string password)
    {
        if (password.Length < MinPasswordLength || Encoding.UTF8.GetByteCount(password) > MaxPasswordBytes)
        {
            throw new InvalidRequestException($"A password must have at least {MinPasswordLength} characters, and at most {MaxPasswordBytes}.");
        }
    }
}
