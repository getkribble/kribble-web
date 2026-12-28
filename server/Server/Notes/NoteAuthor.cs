using Server.Accounts;

namespace Server.Notes;

/// <summary>The author of a version: a user, optionally with an access token, or the author of a git commit.</summary>
public sealed record NoteAuthor(Guid? UserId, string? TokenName = null, string? GitAuthor = null)
{
    /// <summary>For a version from git whose commit is unknown.</summary>
    public static readonly NoteAuthor Git = new(UserId: null, GitAuthor: "Git");

    public static NoteAuthor FromCaller(Caller caller)
    {
        return new NoteAuthor(caller.UserId, caller.TokenName);
    }
}
