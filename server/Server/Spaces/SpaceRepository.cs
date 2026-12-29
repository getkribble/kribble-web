using System.Text.Json.Serialization;
using Server.Shared;

namespace Server.Spaces;

/// <summary>
/// Team is the address of the team, TeamRole the role of its members in the space, and Role the caller's role. A
/// hidden space has the pages of a git branch and a ParentId. Everything besides its pages is that of its parent.
/// A personal space belongs to a single user.
/// </summary>
public sealed record Space(
    Guid Id, string Slug, string Name, string Team, bool IsPersonal, Role TeamRole, Role Role, Guid? ParentId = null, string? Parent = null)
{
    /// <summary>The space whose members and team also apply to this one.</summary>
    [JsonIgnore]
    public Guid PermissionSpaceId => ParentId ?? Id;

    /// <summary>Throws for a personal space, which has no other members, sites or git repositories.</summary>
    public void RequireNotPersonal()
    {
        if (IsPersonal)
        {
            throw new InvalidRequestException($"{Name} is a personal space. Move it to a team first.");
        }
    }
}

public sealed record Member(Guid UserId, string Name, string Email, Role Role);

public sealed class SpaceRepository(Database database)
{
    /// <summary>
    /// The higher one of the user's own role and the role through the team. An owner of
    /// the team also owns its spaces (3), except those that are hidden from the team (0).
    /// </summary>
    private const string RoleOfUser =
        """
        greatest(coalesce(m.role, 0), case
            when tm.user_id is null then 0
            when tm.is_owner and parent.team_role > 0 then 3
            else parent.team_role
        end)::smallint
        """;

    private const string SelectSpaces =
        $"""
        select s.id, s.slug, parent.name, t.slug as Team, t.personal_user_id is not null as IsPersonal,
            parent.team_role as TeamRole, {RoleOfUser} as Role, s.parent_id as ParentId,
            case when s.parent_id is not null then parent.slug end as Parent
        from spaces s
        join spaces parent on parent.id = coalesce(s.parent_id, s.id)
        join teams t on t.id = parent.team_id
        left join team_members tm on tm.team_id = parent.team_id and tm.user_id = @userId
        left join space_members m on m.space_id = parent.id and m.user_id = @userId
        """;

    public Task<List<Space>> GetSpacesAsync(Guid userId)
    {
        const string sql =
            $"{SelectSpaces} where s.parent_id is null and {RoleOfUser} > 0 order by lower(s.name)";

        return database.QueryAsync<Space>(sql, new { userId });
    }

    /// <summary>Also finds a space in which the user has no role.</summary>
    public Task<Space?> FindSpaceAsync(string slug, Guid userId)
    {
        const string sql = $"{SelectSpaces} where s.slug = @slug";

        return database.QueryFirstOrDefaultAsync<Space>(sql, new { slug, userId });
    }

    /// <summary>Also finds a space in which the user has no role.</summary>
    public Task<Space?> FindSpaceAsync(Guid id, Guid userId)
    {
        const string sql = $"{SelectSpaces} where s.id = @id";

        return database.QueryFirstOrDefaultAsync<Space>(sql, new { id, userId });
    }

    /// <summary>
    /// The address of a space, or of its parent for the hidden space of a git branch, as used in the settings.
    /// </summary>
    public Task<string?> FindSlugInSettingsAsync(Guid spaceId)
    {
        const string sql = "select parent.slug from spaces s join spaces parent on parent.id = coalesce(s.parent_id, s.id) where s.id = @spaceId";

        return database.QueryFirstOrDefaultAsync<string>(sql, new { spaceId });
    }

    public Task<bool> CanReadAsync(Guid spaceId, Guid userId)
    {
        const string sql = $"select exists ({SelectSpaces} where s.id = @spaceId and {RoleOfUser} > 0)";

        return database.QueryFirstOrDefaultAsync<bool>(sql, new { spaceId, userId });
    }

    public Task AddSpaceAsync(Guid id, string slug, string name, Guid teamId, Role teamRole)
    {
        const string sql =
            "insert into spaces (id, slug, name, team_id, team_role) values (@id, @slug, @name, @teamId, @teamRole)";

        return database.ExecuteAsync(sql, new { id, slug, name, teamId, teamRole = (short)teamRole });
    }

    public Task AddHiddenSpaceAsync(Guid id, string slug, Guid parentId)
    {
        const string sql =
            """
            insert into spaces (id, slug, name, team_id, team_role, parent_id)
            select @id, @slug, name, team_id, team_role, id from spaces where id = @parentId
            """;

        return database.ExecuteAsync(sql, new { id, slug, parentId });
    }

    public Task<List<Guid>> GetHiddenSpaceIdsAsync(Guid parentId)
    {
        return database.QueryAsync<Guid>("select id from spaces where parent_id = @parentId", new { parentId });
    }

    /// <summary>Also updates its hidden spaces. Otherwise their old team could never be deleted.</summary>
    public Task UpdateSpaceAsync(Guid id, string name, Guid teamId, Role teamRole)
    {
        const string sql = "update spaces set name = @name, team_id = @teamId, team_role = @teamRole where id = @id or parent_id = @id";

        return database.ExecuteAsync(sql, new { id, name, teamId, teamRole = (short)teamRole });
    }

    public Task DeleteSpaceAsync(Guid id)
    {
        return database.ExecuteAsync("delete from spaces where id = @id", new { id });
    }

    // ---- members ----

    public Task<List<Member>> GetMembersAsync(Guid spaceId)
    {
        const string sql =
            """
            select u.id as UserId, u.name, u.email, m.role
            from space_members m join users u on u.id = m.user_id
            where m.space_id = @spaceId order by m.role desc, lower(u.name)
            """;

        return database.QueryAsync<Member>(sql, new { spaceId });
    }

    /// <summary>
    /// Adds a member, or changes the role of one. The LDAP sync doesn't change a role that was set with this method.
    /// </summary>
    public Task SetMemberAsync(Guid spaceId, Guid userId, Role role)
    {
        const string sql =
            """
            insert into space_members (space_id, user_id, role) values (@spaceId, @userId, @role)
            on conflict (space_id, user_id) do update set role = excluded.role, from_directory = false
            """;

        return database.ExecuteAsync(sql, new { spaceId, userId, role = (short)role });
    }

    /// <summary>
    /// Sets the roles that a user has from LDAP groups, by the space's address, and
    /// removes other roles that came from groups. Manually set roles are kept.
    /// </summary>
    public Task SetDirectoryRolesAsync(Guid userId, IReadOnlyDictionary<string, Role> rolesBySpace)
    {
        const string sql =
            """
            delete from space_members m using spaces s
            where s.id = m.space_id and m.user_id = @userId and m.from_directory and s.slug <> all(@slugs);

            insert into space_members (space_id, user_id, role, from_directory)
            select s.id, @userId, wanted.role, true
            from unnest(@slugs, @roles) as wanted(slug, role) join spaces s on s.slug = wanted.slug
            on conflict (space_id, user_id) do update set role = excluded.role where space_members.from_directory
            """;
        var slugs = rolesBySpace.Keys.ToArray();
        var roles = rolesBySpace.Values.Select(role => (short)role).ToArray();

        return database.ExecuteAsync(sql, new { userId, slugs, roles });
    }

    public Task DeleteMemberAsync(Guid spaceId, Guid userId)
    {
        const string sql = "delete from space_members where space_id = @spaceId and user_id = @userId";

        return database.ExecuteAsync(sql, new { spaceId, userId });
    }

    public Task<bool> HasOwnerAsync(Guid spaceId)
    {
        const string sql = "select exists (select from space_members where space_id = @spaceId and role = @ownerRole)";

        return database.QueryFirstOrDefaultAsync<bool>(sql, new { spaceId, ownerRole = (short)Role.Owner });
    }
}
