using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Publishing;

public sealed class SiteTargets
{
    /// <summary>The <see cref="Site.Target"/> of a site on this server.</summary>
    public const string ThisServer = "";

    private sealed record ConfiguredTarget(TargetSettings Settings, ISiteTarget Target);

    private readonly ThisServerTarget thisServerTarget;
    private readonly Dictionary<string, ConfiguredTarget> configuredTargets = [];

    /// <summary>Throws when the settings of a target are invalid, which stops the start of the server.</summary>
    public SiteTargets(ThisServerTarget thisServerTarget, IOptions<Settings> settings)
    {
        this.thisServerTarget = thisServerTarget;
        ValidateServerAddress(settings.Value.Address);

        foreach (var targetSettings in settings.Value.Targets)
        {
            targetSettings.Validate();
            var target = new ConfiguredTarget(targetSettings, CreateTarget(targetSettings));
            if (!configuredTargets.TryAdd(targetSettings.Name, target))
            {
                throw new InvalidOperationException($"Two targets have the name {targetSettings.Name}.");
            }
        }
    }

    private static void ValidateServerAddress(string address)
    {
        if (address == "")
        {
            return;
        }

        var isUrl = Uri.TryCreate(address, UriKind.Absolute, out var url);
        var isWebsite = isUrl && (url!.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp);
        if (!isWebsite || url!.PathAndQuery != "/")
        {
            throw new InvalidOperationException("The Address in the settings must be like https://kribble.example.com, without a path.");
        }
    }

    private static ISiteTarget CreateTarget(TargetSettings settings)
    {
        if (settings.Kind == TargetKind.Cloudflare)
        {
            return new CloudflareTarget(settings);
        }

        return new FolderTarget(settings);
    }

    public List<string> GetNamesForSpace(string spaceSlug)
    {
        var names = new List<string>();
        foreach (var target in configuredTargets.Values)
        {
            if (target.Settings.IsAllowedFor(spaceSlug))
            {
                names.Add(target.Settings.Name);
            }
        }

        return names;
    }

    /// <summary>Null when the target isn't in the settings any more.</summary>
    public ISiteTarget? FindTarget(string name)
    {
        if (name == ThisServer)
        {
            return thisServerTarget;
        }

        return configuredTargets.GetValueOrDefault(name)?.Target;
    }
}
