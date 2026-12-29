using Server.Shared;

namespace Server.Teams;

/// <summary>
/// A team, with the hash of its picture and the caller's membership. Users with a role in one of its spaces also see the team, but aren't members.
/// A personal team has the private spaces of its only member.
/// </summary>
public sealed record Team(Guid Id, string Slug, string Name, string? Picture, bool IsPersonal, bool IsMember, bool IsOwner);

public sealed record TeamMember(Guid UserId, string Name, string Email, bool IsOwner);

public sealed record TeamSize(string Slug, string Name, int Members, int Spaces);

public sealed class TeamRepository(Database database)
{
    private const string SelectTeams =
        """
        select t.id, t.slug, t.name, t.picture, t.personal_user_id is not null as IsPersonal, m.user_id is not null as IsMember, coalesce(m.is_owner, false) as IsOwner
        from teams t left join team_members m on m.team_id = t.id and m.user_id = @userId
        """;

    /// <summary>The teams that a user is a member of, or has a role in a space of.</summary>
    public Task<List<Team>> GetTeamsAsync(Guid userId)
    {
        const string sql =
            $"""
            {SelectTeams}
            where m.user_id is not null or exists (
                select from space_members sm join spaces s on s.id = sm.space_id
                where s.team_id = t.id and sm.user_id = @userId)
            order by lower(t.name)
            """;

        return database.QueryAsync<Team>(sql, new { userId });
    }

    /// <summary>All except the personal ones.</summary>
    public Task<List<TeamSize>> GetAllTeamsAsync()
    {
        const string sql =
            """
            select slug, name,
                (select count(*)::int from team_members where team_id = t.id) as Members,
                (select count(*)::int from spaces where team_id = t.id and parent_id is null) as Spaces
            from teams t where personal_user_id is null order by lower(name)
            """;

        return database.QueryAsync<TeamSize>(sql);
    }

    /// <summary>Also finds a team that the user isn't in.</summary>
    public Task<Team?> FindTeamAsync(string slug, Guid userId)
    {
        return database.QueryFirstOrDefaultAsync<Team>($"{SelectTeams} where t.slug = @slug", new { slug, userId });
    }

    public Task AddTeamAsync(Guid id, string slug, string name)
    {
        return database.ExecuteAsync("insert into teams (id, slug, name) values (@id, @slug, @name)", new { id, slug, name });
    }

    /// <summary>Throws when the user already has a personal team.</summary>
    public Task AddPersonalTeamAsync(Guid id, string slug, string name, Guid userId)
    {
        const string sql = "insert into teams (id, slug, name, personal_user_id) values (@id, @slug, @name, @userId)";

        return database.ExecuteAsync(sql, new { id, slug, name, userId });
    }

    public Task RenameTeamAsync(Guid id, string name)
    {
        return database.ExecuteAsync("update teams set name = @name where id = @id", new { id, name });
    }

    public Task SetTeamPictureAsync(Guid id, string? hash)
    {
        return database.ExecuteAsync("update teams set picture = @hash where id = @id", new { id, hash });
    }

    /// <summary>Throws when the team has spaces.</summary>
    public Task DeleteTeamAsync(Guid id)
    {
        return database.ExecuteAsync("delete from teams where id = @id", new { id });
    }

    // ---- members ----

    public Task<List<TeamMember>> GetMembersAsync(Guid teamId)
    {
        const string sql =
            """
            select u.id as UserId, u.name, u.email, m.is_owner as IsOwner
            from team_members m join users u on u.id = m.user_id
            where m.team_id = @teamId order by m.is_owner desc, lower(u.name)
            """;

        return database.QueryAsync<TeamMember>(sql, new { teamId });
    }

    /// <summary>
    /// Adds a member, or changes whether one is an owner. The LDAP sync doesn't change a
    /// membership that was set with this method.
    /// </summary>
    public Task SetMemberAsync(Guid teamId, Guid userId, bool isOwner)
    {
        const string sql =
            """
            insert into team_members (team_id, user_id, is_owner) values (@teamId, @userId, @isOwner)
            on conflict (team_id, user_id) do update set is_owner = excluded.is_owner, from_directory = false
            """;

        return database.ExecuteAsync(sql, new { teamId, userId, isOwner });
    }

    /// <summary>For the first account on a server, which has only one team at that time.</summary>
    public Task AddOwnerToAllTeamsAsync(Guid userId)
    {
        const string sql = "insert into team_members (team_id, user_id, is_owner) select id, @userId, true from teams";

        return database.ExecuteAsync(sql, new { userId });
    }

    /// <summary>
    /// Sets the teams that a user is in because of LDAP groups, by the team's address, and
    /// removes other memberships that came from groups. Manually set memberships are kept.
    /// </summary>
    public Task SetDirectoryTeamsAsync(Guid userId, IReadOnlyDictionary<string, bool> isOwnerByTeam)
    {
        const string sql =
            """
            delete from team_members m using teams t
            where t.id = m.team_id and m.user_id = @userId and m.from_directory and t.slug <> all(@slugs);

            insert into team_members (team_id, user_id, is_owner, from_directory)
            select t.id, @userId, wanted.is_owner, true
            from unnest(@slugs, @areOwners) as wanted(slug, is_owner) join teams t on t.slug = wanted.slug
            on conflict (team_id, user_id) do update set is_owner = excluded.is_owner where team_members.from_directory
            """;

        return database.ExecuteAsync(sql, new { userId, slugs = isOwnerByTeam.Keys.ToArray(), areOwners = isOwnerByTeam.Values.ToArray() });
    }

    public Task<List<string>> GetSpacesOwnedAloneAsync(Guid teamId, Guid userId)
    {
        return database.QueryAsync<string>($"select s.name {FromSpacesOwnedAlone} order by s.name", new { teamId, userId });
    }

    /// <summary>Adds another owner to the spaces that only this user owns.</summary>
    public Task AddOwnerToSpacesOwnedAloneAsync(Guid teamId, Guid userId, Guid newOwnerId)
    {
        const string sql =
            $"""
            insert into space_members (space_id, user_id, role) select s.id, @newOwnerId, 3 {FromSpacesOwnedAlone}
            on conflict (space_id, user_id) do update set role = 3, from_directory = false
            """;

        return database.ExecuteAsync(sql, new { teamId, userId, newOwnerId });
    }

    /// <summary>
    /// Adds the other owners of the team to the spaces that only this user owns. Leaves out spaces that are
    /// hidden from the team, because its owners can't see them.
    /// </summary>
    public Task AddTeamOwnersToSpacesOwnedAloneAsync(Guid teamId, Guid userId)
    {
        const string sql =
            $"""
            insert into space_members (space_id, user_id, role)
            select space.id, team_owner.user_id, 3
            from (select s.id {FromSpacesOwnedAlone} and s.team_role > 0) space cross join team_members team_owner
            where team_owner.team_id = @teamId and team_owner.is_owner and team_owner.user_id <> @userId
            on conflict (space_id, user_id) do update set role = 3, from_directory = false
            """;

        return database.ExecuteAsync(sql, new { teamId, userId });
    }

    private const string FromSpacesOwnedAlone =
        """
        from spaces s join space_members m on m.space_id = s.id and m.user_id = @userId and m.role = 3
        where s.team_id = @teamId and not exists (
            select from space_members other where other.space_id = s.id and other.role = 3 and other.user_id <> @userId)
        """;

    /// <summary>Removes a member from a team and all its spaces.</summary>
    public Task DeleteMemberAsync(Guid teamId, Guid userId)
    {
        const string sql =
            """
            delete from team_members where team_id = @teamId and user_id = @userId;

            delete from space_members m using spaces s
            where s.id = m.space_id and s.team_id = @teamId and m.user_id = @userId
            """;

        return database.ExecuteAsync(sql, new { teamId, userId });
    }
}
