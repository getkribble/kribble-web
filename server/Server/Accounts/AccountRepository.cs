using Dapper;
using Server.Shared;
using Server.Spaces;

namespace Server.Accounts;

/// <summary>PasswordHash is null for users who sign in with a directory.</summary>
public sealed record User(Guid Id, string Email, string Name, string? PasswordHash, bool IsAdmin, bool IsDisabled = false, string? Directory = null);

public sealed record Administrator(Guid UserId, string Name, string Email);

/// <summary>
/// A user from an LDAP directory. Login is the name used at the last sign-in, and
/// DirectoryId is the entry's id in the directory.
/// </summary>
public sealed record DirectoryUser(Guid Id, string DirectoryId, string Login);

// Dapper finds the constructor of a record with an array in it only with this attribute.
[method: ExplicitConstructor]
public sealed record AccessToken(Guid Id, string Name, bool CanWrite, Guid[]? SpaceIds, DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt);

/// <summary>What an invite gives besides an account: a membership in a team, or a role in a single space.</summary>
public sealed record Invite(Guid? TeamId, bool IsTeamOwner, Guid? SpaceId, Role Role);

public sealed class AccountRepository(Database database)
{
    private const string UserColumns = """
        id, email, name, password_hash as PasswordHash, is_admin as IsAdmin,
        disabled_at is not null as IsDisabled, directory
        """;

    /// <summary>Prevents other requests from adding an account until the transaction ends.</summary>
    public Task LockUsersAsync()
    {
        return database.ExecuteAsync("lock table users in share row exclusive mode");
    }

    public Task<bool> HasUsersAsync()
    {
        return database.QueryFirstOrDefaultAsync<bool>("select exists (select from users)");
    }

    public Task<User?> FindUserAsync(Guid id)
    {
        return database.QueryFirstOrDefaultAsync<User>($"select {UserColumns} from users where id = @id", new { id });
    }

    public Task<User?> FindUserByEmailAsync(string email)
    {
        var sql = $"select {UserColumns} from users where lower(email) = lower(@email)";

        return database.QueryFirstOrDefaultAsync<User>(sql, new { email });
    }

    public Task AddUserAsync(User user)
    {
        const string sql =
            """
            insert into users (id, email, name, password_hash, is_admin)
            values (@Id, @Email, @Name, @PasswordHash, @IsAdmin)
            """;

        return database.ExecuteAsync(sql, user);
    }

    public Task SetPasswordHashAsync(Guid userId, string passwordHash)
    {
        const string sql = "update users set password_hash = @passwordHash where id = @userId";

        return database.ExecuteAsync(sql, new { userId, passwordHash });
    }

    // ---- administrators ----

    public Task<List<Administrator>> GetAdministratorsAsync()
    {
        const string sql =
            """
            select id as UserId, name, email from users
            where is_admin and disabled_at is null
            order by lower(name)
            """;

        return database.QueryAsync<Administrator>(sql);
    }

    public Task SetAdministratorAsync(Guid userId, bool isAdmin)
    {
        return database.ExecuteAsync("update users set is_admin = @isAdmin where id = @userId", new { userId, isAdmin });
    }

    // ---- LDAP directories ----

    public Task<List<DirectoryUser>> GetDirectoryUsersAsync(string directory)
    {
        const string sql = "select id, directory_id as DirectoryId, directory_login as Login from users where directory = @directory";

        return database.QueryAsync<DirectoryUser>(sql, new { directory });
    }

    public Task<User?> FindUserByDirectoryIdAsync(string directory, string directoryId)
    {
        const string sql = $"select {UserColumns} from users where directory = @directory and directory_id = @directoryId";

        return database.QueryFirstOrDefaultAsync<User>(sql, new { directory, directoryId });
    }

    /// <summary>Links an account to a directory entry, and enables it when it was disabled.</summary>
    public Task SetDirectoryAsync(Guid userId, string directory, string directoryId, string login)
    {
        const string sql =
            """
            update users set directory = @directory, directory_id = @directoryId, directory_login = @login, disabled_at = null
            where id = @userId
            """;

        return database.ExecuteAsync(sql, new { userId, directory, directoryId, login });
    }

    /// <summary>
    /// Removes everything that gives access to an account, and its administrator role, so that only the directory gives access.
    /// </summary>
    public Task RemoveCredentialsAsync(Guid userId, string name)
    {
        const string sql =
            """
            update users set password_hash = null, name = @name, is_admin = false where id = @userId;
            delete from sessions where user_id = @userId;
            delete from tokens where user_id = @userId;
            delete from invites where created_by = @userId
            """;

        return database.ExecuteAsync(sql, new { userId, name });
    }

    /// <summary>
    /// Disables all users of directories that aren't in the list and who have no password. Returns their logins.
    /// </summary>
    public Task<List<string>> DisableUsersOfOtherDirectoriesAsync(string[] directories)
    {
        const string sql =
            """
            update users set disabled_at = now()
            where directory <> all(@directories) and password_hash is null and disabled_at is null
            returning directory_login
            """;

        return database.QueryAsync<string>(sql, new { directories });
    }

    /// <summary>
    /// Disables an account with its password, sessions and tokens. Returns false when it was disabled already.
    /// </summary>
    public async Task<bool> DisableUserAsync(Guid userId)
    {
        const string sql = "update users set disabled_at = now() where id = @userId and disabled_at is null";
        var changedRows = await database.ExecuteAsync(sql, new { userId });

        return changedRows > 0;
    }

    // ---- sessions ----

    public Task<User?> FindUserBySessionAsync(string session)
    {
        var sql =
            $"""
            select {UserColumns}
            from users join sessions on user_id = id
            where hash = @hash and expires_at > now() and disabled_at is null
            """;

        return database.QueryFirstOrDefaultAsync<User>(sql, new { hash = Secrets.Hash(session) });
    }

    /// <summary>Adds a session, and removes all that have expired.</summary>
    public Task AddSessionAsync(string session, Guid userId, TimeSpan lifetime)
    {
        const string sql =
            """
            delete from sessions where expires_at < now();
            insert into sessions (hash, user_id, expires_at) values (@hash, @userId, now() + @lifetime)
            """;

        return database.ExecuteAsync(sql, new { hash = Secrets.Hash(session), userId, lifetime });
    }

    public Task DeleteSessionAsync(string session)
    {
        const string sql = "delete from sessions where hash = @hash";

        return database.ExecuteAsync(sql, new { hash = Secrets.Hash(session) });
    }

    public Task DeleteSessionsOfUserAsync(Guid userId)
    {
        const string sql = "delete from sessions where user_id = @userId";

        return database.ExecuteAsync(sql, new { userId });
    }

    // ---- access tokens ----

    /// <summary>Finds the caller that a token acts for, and stores that the token was used.</summary>
    public async Task<Caller?> FindCallerByTokenAsync(string token)
    {
        const string sql =
            """
            with used as (
                update tokens set last_used_at = now()
                where hash = @hash and (last_used_at is null or last_used_at < now() - interval '1 minute')
            )
            select u.id as UserId, u.name as UserName, u.email, t.name as TokenName, t.can_write as CanWrite, t.space_ids as SpaceIds
            from tokens t join users u on u.id = t.user_id
            where t.hash = @hash and u.disabled_at is null and (t.expires_at is null or t.expires_at > now())
            """;
        var row = await database.QueryFirstOrDefaultAsync<TokenRow>(sql, new { hash = Secrets.Hash(token) });
        if (row is null)
        {
            return null;
        }

        // A token never has administrator rights, even when an administrator created it.
        return new Caller(row.UserId, row.UserName, row.Email, IsAdmin: false)
        {
            TokenName = row.TokenName,
            CanWrite = row.CanWrite,
            SpaceIds = row.SpaceIds,
        };
    }

    [method: ExplicitConstructor]
    private sealed record TokenRow(Guid UserId, string UserName, string Email, string TokenName, bool CanWrite, Guid[]? SpaceIds);

    public Task<List<AccessToken>> GetTokensAsync(Guid userId)
    {
        const string sql =
            """
            select id, name, can_write as CanWrite, space_ids as SpaceIds, created_at as CreatedAt,
                expires_at as ExpiresAt, last_used_at as LastUsedAt
            from tokens where user_id = @userId order by created_at desc
            """;

        return database.QueryAsync<AccessToken>(sql, new { userId });
    }

    public Task AddTokenAsync(Guid id, Guid userId, string token, string name, bool canWrite, Guid[]? spaceIds, DateTime? expiresAt)
    {
        const string sql =
            """
            insert into tokens (id, user_id, hash, name, can_write, space_ids, expires_at)
            values (@id, @userId, @hash, @name, @canWrite, @spaceIds, @expiresAt)
            """;

        return database.ExecuteAsync(sql, new { id, userId, hash = Secrets.Hash(token), name, canWrite, spaceIds, expiresAt });
    }

    public Task DeleteTokenAsync(Guid id, Guid userId)
    {
        const string sql = "delete from tokens where id = @id and user_id = @userId";

        return database.ExecuteAsync(sql, new { id, userId });
    }

    // ---- invites ----

    public Task AddInviteAsync(string secret, Invite invite, Guid createdBy, TimeSpan lifetime)
    {
        const string sql =
            """
            insert into invites (hash, team_id, is_team_owner, space_id, role, created_by, expires_at)
            values (@hash, @TeamId, @IsTeamOwner, @SpaceId, @role, @createdBy, now() + @lifetime)
            """;
        var hash = Secrets.Hash(secret);
        var role = (short)invite.Role;

        return database.ExecuteAsync(sql, new { hash, invite.TeamId, invite.IsTeamOwner, invite.SpaceId, role, createdBy, lifetime });
    }

    /// <summary>
    /// Deletes an invite and returns what it gives, so each works only once. Null when the invite doesn't exist,
    /// has expired, or comes from someone who couldn't invite to this team or space any more.
    /// </summary>
    public Task<Invite?> RedeemInviteAsync(string secret)
    {
        const string sql =
            """
            delete from invites i using users u
            where i.hash = @hash and i.expires_at > now() and u.id = i.created_by and u.disabled_at is null and (
                (i.team_id is not null and u.is_admin)
                or exists (select from team_members m where m.team_id = i.team_id and m.user_id = u.id and m.is_owner)
                or exists (select from space_members m where m.space_id = i.space_id and m.user_id = u.id and m.role = 3)
                or exists (
                    select from spaces s join team_members m on m.team_id = s.team_id
                    where s.id = i.space_id and s.team_role > 0 and m.user_id = u.id and m.is_owner))
            returning team_id as TeamId, is_team_owner as IsTeamOwner, space_id as SpaceId, role
            """;

        return database.QueryFirstOrDefaultAsync<Invite>(sql, new { hash = Secrets.Hash(secret) });
    }
}
