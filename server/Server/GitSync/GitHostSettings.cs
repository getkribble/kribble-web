using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// Repositories that owners of spaces may connect, from "GitHosts" in the settings. The
/// property names are the names of the settings.
/// </summary>
public sealed class GitHostSettings
{
    /// <summary>The beginning of the repository addresses, such as https://github.com/our-company.</summary>
    public string Address { get; set; } = "";

    /// <summary>An access token of the git host. Commits need write access.</summary>
    public string Token { get; set; } = "";

    /// <summary>The git host signs its webhooks with this secret.</summary>
    public string WebhookSecret { get; set; } = "";

    /// <summary>The addresses of the teams whose spaces can connect these repositories, or * for all.</summary>
    public string[] Teams { get; set; } = [];

    public bool IsAllowedFor(string team)
    {
        return Teams.Contains("*") || Teams.Contains(team);
    }

    /// <summary>
    /// True for the repositories below the address. github.com/our doesn't include github.com/our-other.
    /// </summary>
    public bool Contains(string repositoryAddress)
    {
        var address = CleanAddress(Address);

        return repositoryAddress.Equals(address, StringComparison.OrdinalIgnoreCase)
            || repositoryAddress.StartsWith(address + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Removes a slash or .git at the end, so that addresses can be compared.</summary>
    public static string CleanAddress(string address)
    {
        var cleaned = address.Trim().TrimEnd('/');

        return cleaned.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? cleaned[..^".git".Length] : cleaned;
    }

    public void Validate()
    {
        if (!Uri.TryCreate(Address, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Every entry in GitHosts needs an Address, such as https://github.com/our-company.");
        }

        var scheme = new Uri(Address).Scheme;
        if (scheme != Uri.UriSchemeHttps && scheme != Uri.UriSchemeHttp && scheme != Uri.UriSchemeFile)
        {
            throw new InvalidOperationException($"{Address} in GitHosts must start with https://. A token doesn't work with ssh.");
        }

        if (Teams.Length == 0)
        {
            throw new InvalidOperationException($"{Address} in GitHosts needs Teams: their addresses, or * for all.");
        }
    }
}
