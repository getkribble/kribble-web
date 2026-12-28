using Server.Shared;

namespace Server.Pictures;

public sealed record Organisation(string Name, string? Picture);

public sealed record UserPicture(Guid UserId, string Picture);

public sealed class PictureRepository(Database database)
{
    public async Task<Organisation> GetOrganisationAsync()
    {
        // The table always has exactly one row.
        var organisation = await database.QueryFirstOrDefaultAsync<Organisation>("select name, picture from organisation");

        return organisation!;
    }

    public Task SetOrganisationNameAsync(string name)
    {
        return database.ExecuteAsync("update organisation set name = @name", new { name });
    }

    public Task SetOrganisationPictureAsync(string? hash)
    {
        return database.ExecuteAsync("update organisation set picture = @hash", new { hash });
    }

    public Task<List<UserPicture>> GetUserPicturesAsync()
    {
        return database.QueryAsync<UserPicture>("select id as UserId, picture from users where picture is not null");
    }

    public Task SetUserPictureAsync(Guid userId, string? hash)
    {
        return database.ExecuteAsync("update users set picture = @hash where id = @userId", new { userId, hash });
    }

    /// <summary>The picture of the team that a space belongs to, or else of the organisation. Null when neither has one.</summary>
    public Task<string?> FindPictureForSpaceAsync(Guid spaceId)
    {
        const string sql =
            """
            select coalesce(t.picture, organisation.picture)
            from spaces s join teams t on t.id = s.team_id cross join organisation
            where s.id = @spaceId
            """;

        return database.QueryFirstOrDefaultAsync<string>(sql, new { spaceId });
    }

    /// <summary>True when the hash is used by the picture of a user, a team or the organisation.</summary>
    public Task<bool> IsPictureAsync(string hash)
    {
        const string sql =
            """
            select exists (select from users where picture = @hash)
                or exists (select from teams where picture = @hash)
                or exists (select from organisation where picture = @hash)
            """;

        return database.QueryFirstOrDefaultAsync<bool>(sql, new { hash });
    }
}
