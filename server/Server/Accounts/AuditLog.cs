namespace Server.Accounts;

/// <summary>
/// Logs sign-ins and changes to accounts, rights and sites, and permanent deletions. Changes of pages are
/// in their history instead. The log category is the name of this class, so it can be filtered separately.
/// </summary>
public sealed class AuditLog(IHttpContextAccessor httpContextAccessor, ILogger<AuditLog> logger)
{
    /// <param name="action">The action in the past tense, such as "deleted the space handbook".</param>
    public void Write(Caller caller, string action)
    {
        Write(caller.Email, action);
    }

    /// <summary>For actions without a signed-in user.</summary>
    public void Write(string person, string action)
    {
        var address = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "this server";

        // A login can contain any text, including a line break followed by a forged entry.
        logger.LogInformation("{Person} from {Address} {Action}", WithoutLineBreaks(person), address, WithoutLineBreaks(action));
    }

    private static string WithoutLineBreaks(string text)
    {
        return text.ReplaceLineEndings(" ");
    }
}
