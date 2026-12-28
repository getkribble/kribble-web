using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// The git hosts in the settings. Others are refused, to prevent requests into the server's internal network.
/// </summary>
public sealed class GitHosts
{
    private readonly GitHostSettings[] hosts;
    private readonly string clonesFolder;

    public GitHosts(IOptions<Settings> settings)
    {
        hosts = settings.Value.GitHosts;
        clonesFolder = Path.Combine(Path.GetFullPath(settings.Value.Data), "repositories");
        foreach (var host in hosts)
        {
            host.Validate();
        }
    }

    public bool AreThereAny => hosts.Length > 0;

    public bool AcceptWebhooks => hosts.Any(host => host.WebhookSecret != "");

    public string[] GetAddressesFor(string team)
    {
        return hosts.Where(host => host.IsAllowedFor(team)).Select(host => GitHostSettings.CleanAddress(host.Address)).Distinct().ToArray();
    }

    /// <summary>Normalizes the address of a repository. Throws when the team isn't allowed to use it.</summary>
    public string CheckAddress(string address, string team)
    {
        var cleaned = GitHostSettings.CleanAddress(address);

        // Other characters could make the address lead elsewhere than its beginning says.
        var isPlain = Uri.TryCreate(cleaned, UriKind.Absolute, out var url)
            && url.UserInfo == "" && url.Query == "" && url.Fragment == ""
            && !cleaned.Contains('%') && !cleaned.Contains('\\') && !cleaned.Split('/').Contains("..");
        if (!isPlain)
        {
            throw new InvalidRequestException("Enter the URL of the repository, such as https://github.com/company/project.");
        }

        if (!hosts.Any(host => host.IsAllowedFor(team) && host.Contains(cleaned)))
        {
            var allowed = string.Join(", ", GetAddressesFor(team));

            throw new InvalidRequestException(allowed == ""
                ? "This server allows no repositories for this team."
                : $"This team can only connect repositories from {allowed}.");
        }

        return cleaned;
    }

    /// <summary>
    /// Opens the server's clone of a repository, with the token for this team. Throws when the settings
    /// don't allow the repository for the team, which can happen after a space moved to another team.
    /// </summary>
    public Task<GitClone> OpenCloneAsync(string repositoryAddress, string team)
    {
        var host = hosts.FirstOrDefault(host => host.IsAllowedFor(team) && host.Contains(repositoryAddress));
        if (host is null)
        {
            throw new GitException("This server no longer allows this repository for this team.");
        }

        return GitClone.OpenAsync(clonesFolder, repositoryAddress, host.Token);
    }

    /// <summary>
    /// The git hosts whose secret matches the signature of a webhook. GitHub and Gitea
    /// both sign the body with HMAC-SHA256.
    /// </summary>
    public List<GitHostSettings> GetSendersOfWebhook(byte[] body, string signature)
    {
        return hosts.Where(host => host.WebhookSecret != "" && HasSignature(body, signature, host.WebhookSecret)).ToList();
    }

    private static bool HasSignature(byte[] body, string signature, string secret)
    {
        var expected = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));

        // A comparison in constant time, so that the signature can't be guessed step by step.
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }
}
