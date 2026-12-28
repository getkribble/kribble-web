using System.Text;
using Novell.Directory.Ldap;

namespace Server.Ldap;

/// <summary>
/// Id is permanent and unique, unlike the login and email address. GroupDns is null when
/// the directory doesn't allow reading groups.
/// </summary>
public sealed record LdapPerson(string Id, string Email, string Name, IReadOnlyList<string>? GroupDns);

/// <summary>
/// Finds people in one LDAP directory and checks their passwords. The methods throw an
/// <see cref="LdapException"/> or a network exception when the directory can't be queried.
/// </summary>
public sealed class LdapDirectory(LdapSettings settings, ILogger logger)
{
    public const string PlainScheme = "ldap";
    public const string TlsScheme = "ldaps";
    private const int DefaultPlainPort = 389;
    private const int DefaultTlsPort = 636;

    private const string CommonNameAttribute = "cn";

    /// <summary>The id of an entry in Active Directory. Its value is binary.</summary>
    private const string ActiveDirectoryIdAttribute = "objectGUID";

    /// <summary>The id of an entry elsewhere (RFC 4530).</summary>
    private const string StandardIdAttribute = "entryUUID";

    /// <summary>The value of <see cref="LdapSettings.MemberValueAttribute"/> for groups that list DNs.</summary>
    private const string MemberIsDn = "dn";

    public LdapSettings Settings => settings;

    /// <summary>Null when the directory doesn't accept the login and password.</summary>
    public async Task<LdapPerson?> CheckPasswordAsync(string login, string password)
    {
        // LDAP treats an empty password as an anonymous sign-in, which succeeds.
        if (password == "")
        {
            return null;
        }

        using var timeout = CreateTimeout();
        using var connection = await ConnectAsync(timeout.Token);
        var entry = await FindEntryAsync(connection, login, timeout.Token);
        if (entry is null)
        {
            return null;
        }

        try
        {
            await connection.BindAsync(entry.Dn, password, timeout.Token);
        }
        catch (LdapException exception) when (exception.ResultCode == LdapException.InvalidCredentials)
        {
            return null;
        }

        // Users usually have no permission to read groups themselves.
        await BindServiceAccountAsync(connection, timeout.Token);

        return await ReadPersonAsync(connection, entry, timeout.Token);
    }

    /// <summary>Null when there is no person with this login.</summary>
    public async Task<LdapPerson?> FindPersonAsync(string login)
    {
        using var timeout = CreateTimeout();
        using var connection = await ConnectAsync(timeout.Token);
        var entry = await FindEntryAsync(connection, login, timeout.Token);
        if (entry is null)
        {
            return null;
        }

        return await ReadPersonAsync(connection, entry, timeout.Token);
    }

    private CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(settings.TimeoutSeconds));
    }

    private async Task<LdapConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        var url = new Uri(settings.Url);
        var isTls = url.Scheme == TlsScheme;

        var options = new LdapConnectionOptions();
        if (isTls)
        {
            options.UseSsl();
        }

        if (settings.AcceptAnyCertificate)
        {
            options.ConfigureRemoteCertificateValidationCallback((_, _, _, _) => true);
        }

        var port = isTls ? DefaultTlsPort : DefaultPlainPort;
        if (url.Port > 0)
        {
            port = url.Port;
        }

        var connection = new LdapConnection(options);
        try
        {
            await connection.ConnectAsync(url.Host, port, cancellationToken);
            if (settings.StartTls)
            {
                await connection.StartTlsAsync(cancellationToken);
            }

            await BindServiceAccountAsync(connection, cancellationToken);
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        return connection;
    }

    private async Task BindServiceAccountAsync(LdapConnection connection, CancellationToken cancellationToken)
    {
        if (settings.BindDn != "")
        {
            await connection.BindAsync(settings.BindDn, settings.BindPassword, cancellationToken);
        }
    }

    private async Task<LdapEntry?> FindEntryAsync(LdapConnection connection, string login, CancellationToken cancellationToken)
    {
        string[] attributes =
        [
            settings.EmailAttribute, settings.NameAttribute, CommonNameAttribute, settings.MemberValueAttribute,
            ActiveDirectoryIdAttribute, StandardIdAttribute,
        ];
        var filter = settings.UserFilter.Replace("{0}", EscapeForFilter(login));
        var entries = await SearchAsync(connection, settings.UserBaseDn, filter, attributes, cancellationToken);

        if (entries.Count > 1)
        {
            var message = $"{entries.Count} people match \"{login}\"; the filter must find one";
            throw new AmbiguousLoginException(message);
        }

        return entries.FirstOrDefault();
    }

    /// <summary>Null when the person has no email address, because an account needs one.</summary>
    private async Task<LdapPerson?> ReadPersonAsync(LdapConnection connection, LdapEntry entry, CancellationToken cancellationToken)
    {
        var email = FindAttribute(entry, settings.EmailAttribute);
        if (email is null)
        {
            logger.LogWarning("{Person} in the directory {Directory} has no {Field}, so can't have an account", entry.Dn, settings.Name, settings.EmailAttribute);

            return null;
        }

        var name = FindAttribute(entry, settings.NameAttribute) ?? FindAttribute(entry, CommonNameAttribute) ?? email;
        var groupDns = await FindGroupDnsAsync(connection, entry, cancellationToken);

        return new LdapPerson(GetId(entry), email, name, groupDns);
    }

    private static string GetId(LdapEntry entry)
    {
        if (entry.GetAttributeSet().TryGetValue(ActiveDirectoryIdAttribute, out var binaryId))
        {
            return Convert.ToHexStringLower(binaryId.ByteValue);
        }

        // Without an id attribute, the DN is the fallback: it is unique, but can change.
        return FindAttribute(entry, StandardIdAttribute) ?? entry.Dn;
    }

    /// <summary>The DNs of a person's groups, or null when the directory doesn't allow reading them.</summary>
    private async Task<IReadOnlyList<string>?> FindGroupDnsAsync(LdapConnection connection, LdapEntry person, CancellationToken cancellationToken)
    {
        if (settings.GroupBaseDn == "")
        {
            return [];
        }

        var isListedByDn = settings.MemberValueAttribute.Equals(MemberIsDn, StringComparison.OrdinalIgnoreCase);
        var memberValue = isListedByDn ? person.Dn : FindAttribute(person, settings.MemberValueAttribute);
        if (memberValue is null)
        {
            return [];
        }

        try
        {
            var filter = $"({settings.MemberAttribute}={EscapeForFilter(memberValue)})";
            var groups = await SearchAsync(connection, settings.GroupBaseDn, filter, [CommonNameAttribute], cancellationToken);

            return groups.ConvertAll(group => group.Dn);
        }
        catch (LdapException exception)
        {
            logger.LogWarning(exception, "The groups of {Person} can't be read from the directory {Directory}", person.Dn, settings.Name);

            return null;
        }
    }

    private static async Task<List<LdapEntry>> SearchAsync(
        LdapConnection connection, string baseDn, string filter, string[] attributes, CancellationToken cancellationToken)
    {
        var results = await connection.SearchAsync(baseDn, LdapConnection.ScopeSub, filter, attributes, typesOnly: false, cancellationToken);

        var entries = new List<LdapEntry>();
        while (await results.HasMoreAsync(cancellationToken))
        {
            try
            {
                entries.Add(await results.NextAsync(cancellationToken));
            }
            catch (LdapReferralException)
            {
                // Active Directory refers to its other partitions, which aren't searched.
            }
        }

        return entries;
    }

    private static string? FindAttribute(LdapEntry entry, string name)
    {
        if (!entry.GetAttributeSet().TryGetValue(name, out var attribute))
        {
            return null;
        }

        var value = attribute.StringValue.Trim();

        return value == "" ? null : value;
    }

    /// <summary>
    /// Escapes special characters of LDAP filters (RFC 4515), so that a login such as "*" matches nothing.
    /// </summary>
    private static string EscapeForFilter(string text)
    {
        var escaped = new StringBuilder();
        foreach (var character in text)
        {
            if (character is '\\' or '*' or '(' or ')' or '\0')
            {
                escaped.Append($"\\{(int)character:x2}");
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }
}

/// <summary>More than one person has the login. The connection itself works.</summary>
public sealed class AmbiguousLoginException(string message) : LdapException(message, OperationsError, serverMsg: null);
