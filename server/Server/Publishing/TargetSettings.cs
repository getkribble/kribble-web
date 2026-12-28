namespace Server.Publishing;

public enum TargetKind
{
    Folder,

    Ssh,

    /// <summary>Each site becomes a Cloudflare Worker.</summary>
    Cloudflare,
}

/// <summary>
/// One publish target, from "Targets" in the settings. The property names are the names of the settings.
/// </summary>
public sealed class TargetSettings
{
    /// <summary>Replaced by the site's address in <see cref="Address"/>.</summary>
    private const string SitePlaceholder = "{site}";

    /// <summary>Sites store this name, so it must not change later.</summary>
    public string Name { get; set; } = "";

    public TargetKind Kind { get; set; }

    /// <summary>The addresses of the spaces that may publish there, or * for all.</summary>
    public string[] Spaces { get; set; } = [];

    /// <summary>
    /// The address of a site, such as https://docs.example.com/{site}/ or
    /// https://{site}.example.com/. For Cloudflare, only needed with an own domain.
    /// </summary>
    public string Address { get; set; } = "";

    // ---- Folder and Ssh ----

    public string Folder { get; set; } = "";

    // ---- Ssh ----

    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string User { get; set; } = "";
    public string KeyFile { get; set; } = "";
    public string Passphrase { get; set; } = "";

    /// <summary>The server's public key in the format of ssh-keyscan: ssh-ed25519 AAAA…</summary>
    public string HostKey { get; set; } = "";

    // ---- Cloudflare ----

    public string Account { get; set; } = "";
    public string Token { get; set; } = "";

    /// <summary>The beginning of the Workers' names.</summary>
    public string Prefix { get; set; } = "";

    public string Api { get; set; } = "https://api.cloudflare.com/client/v4";

    public bool IsAllowedFor(string spaceSlug)
    {
        return Spaces.Contains("*") || Spaces.Contains(spaceSlug);
    }

    /// <summary>Empty when there is no <see cref="Address"/>.</summary>
    public string GetSiteAddress(string siteSlug)
    {
        return Address.Replace(SitePlaceholder, siteSlug);
    }

    public void Validate()
    {
        RequireValue(Name, nameof(Name));

        if (Kind == TargetKind.Cloudflare)
        {
            RequireValue(Account, nameof(Account));
            RequireValue(Token, nameof(Token));
        }
        else
        {
            RequireValue(Folder, nameof(Folder));
            RequireValue(Address, nameof(Address));
        }

        if (Kind == TargetKind.Ssh)
        {
            RequireValue(Host, nameof(Host));
            RequireValue(User, nameof(User));
            RequireValue(KeyFile, nameof(KeyFile));
            RequireValue(HostKey, nameof(HostKey));
        }

        if (Address != "")
        {
            ValidateAddress();
        }
    }

    private void ValidateAddress()
    {
        var isUrl = Uri.TryCreate(GetSiteAddress("a"), UriKind.Absolute, out var url);
        if (!isUrl || !url!.AbsolutePath.EndsWith('/'))
        {
            throw new InvalidOperationException($"The Address of the target {Name} must be a full URL that ends in /.");
        }

        // Without it, all sites would have the same address.
        if (!Address.Contains(SitePlaceholder))
        {
            throw new InvalidOperationException($"The Address of the target {Name} needs {SitePlaceholder} in it.");
        }
    }

    private void RequireValue(string value, string settingName)
    {
        if (value == "")
        {
            var targetName = Name == "" ? "without a name" : Name;

            throw new InvalidOperationException($"The target {targetName} needs {settingName} in the settings.");
        }
    }
}
