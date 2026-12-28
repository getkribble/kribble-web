using Server.Shared;

namespace Server.Accounts;

public sealed record Caller(Guid UserId, string Name, string Email, bool IsAdmin)
{
    /// <summary>Null when the request isn't made with an access token.</summary>
    public string? TokenName { get; init; }

    /// <summary>False only for a read-only access token.</summary>
    public bool CanWrite { get; init; } = true;

    /// <summary>The spaces that the access token is limited to, or null for all.</summary>
    public Guid[]? SpaceIds { get; init; }

    /// <summary>
    /// Refuses access tokens. Accounts, tokens and members can't be managed with a token,
    /// so a stolen one can't get more rights.
    /// </summary>
    public void RequirePerson()
    {
        if (TokenName is not null)
        {
            throw new ForbiddenException("An access token can't do this. Sign in as yourself.");
        }
    }

    public void RequireAdmin()
    {
        RequirePerson();
        if (!IsAdmin)
        {
            throw new ForbiddenException("Only an administrator can do this.");
        }
    }
}
