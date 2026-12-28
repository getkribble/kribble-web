using Server.Spaces;

namespace Server.Ldap;

/// <summary>
/// One LDAP directory, from "Directories" in the settings. Signing in tries them in
/// order. The property names are the names of the settings.
/// </summary>
public sealed class LdapSettings
{
    /// <summary>Accounts store this name, so it must not change later.</summary>
    public string Name { get; set; } = "";

    /// <summary>ldaps://host, or ldap://host together with <see cref="StartTls"/>.</summary>
    public string Url { get; set; } = "";
    public bool StartTls { get; set; }

    /// <summary>Accepts any certificate. Only for testing, because passwords could be intercepted.</summary>
    public bool AcceptAnyCertificate { get; set; }

    /// <summary>The account for searching the directory. Only needs read access.</summary>
    public string BindDn { get; set; } = "";
    public string BindPassword { get; set; } = "";

    /// <summary>The DN of the entry that contains the users, such as ou=people,dc=example,dc=com.</summary>
    public string UserBaseDn { get; set; } = "";

    /// <summary>
    /// Finds users who may sign in. {0} is the entered login. Users who no longer match lose access within an hour.
    /// </summary>
    public string UserFilter { get; set; } = "(|(uid={0})(mail={0}))";
    public string EmailAttribute { get; set; } = "mail";
    public string NameAttribute { get; set; } = "displayName";

    /// <summary>The DN of the entry that contains the groups. Empty to ignore groups.</summary>
    public string GroupBaseDn { get; set; } = "";

    public string MemberAttribute { get; set; } = "member";

    /// <summary>What the member list contains: the name of an attribute of the users, or "dn" for their DN.</summary>
    public string MemberValueAttribute { get; set; } = "dn";

    public LdapTeamGroup[] TeamGroups { get; set; } = [];

    public LdapSpaceGroup[] SpaceGroups { get; set; } = [];

    public int TimeoutSeconds { get; set; } = 5;
}

public sealed class LdapTeamGroup
{
    /// <summary>The group's DN, such as cn=developers,ou=groups,dc=example,dc=com.</summary>
    public string Group { get; set; } = "";

    /// <summary>The team's address, such as "backend".</summary>
    public string Team { get; set; } = "";
    public bool IsOwner { get; set; }
}

public sealed class LdapSpaceGroup
{
    public string Group { get; set; } = "";

    /// <summary>The space's address, such as "handbook".</summary>
    public string Space { get; set; } = "";
    public Role Role { get; set; } = Role.Reader;
}
