using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Ldap;

/// <summary>The LDAP directories in the settings. Invalid settings stop the start of the server.</summary>
public sealed class LdapDirectories
{
    public LdapDirectories(IOptions<Settings> settings, ILogger<LdapDirectories> logger)
    {
        var directories = new List<LdapDirectory>();
        foreach (var ldapSettings in settings.Value.Directories)
        {
            Validate(ldapSettings, logger);
            directories.Add(new LdapDirectory(ldapSettings, logger));
        }

        All = directories;
    }

    public IReadOnlyList<LdapDirectory> All { get; }

    private static void Validate(LdapSettings settings, ILogger logger)
    {
        var isUrl = Uri.TryCreate(settings.Url, UriKind.Absolute, out var url);
        var isLdapUrl = isUrl && url!.Scheme is LdapDirectory.PlainScheme or LdapDirectory.TlsScheme;
        if (settings.Name == "" || settings.UserBaseDn == "" || !isLdapUrl)
        {
            throw new InvalidOperationException(
                $"The directory \"{settings.Name}\" needs a Name, a Url that starts with ldaps:// or ldap://, and UserBaseDn.");
        }

        if (url!.Scheme == LdapDirectory.PlainScheme && !settings.StartTls)
        {
            logger.LogWarning("The directory {Directory} gets passwords unencrypted. Use ldaps:// or StartTls.", settings.Name);
        }
    }
}
