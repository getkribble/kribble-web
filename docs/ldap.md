---
description: Let users sign in with their LDAP or Active Directory account, and assign teams by group
order: 3
---

# LDAP and Active Directory

Users can sign in with an existing account from Active Directory, OpenLDAP or FreeIPA. Directory groups can assign them to teams and spaces.

Add your directory to the [server configuration](installation.md#configuration) and restart the service.

## Active Directory

```json
"Directories": [{
  "Name": "company",
  "Url": "ldaps://dc1.example.com",
  "BindDn": "kribble@example.com",
  "BindPassword": "…",
  "UserBaseDn": "DC=example,DC=com",
  "UserFilter": "(&(objectClass=user)(|(sAMAccountName={0})(mail={0}))(!(userAccountControl:1.2.840.113556.1.4.803:=2)))",
  "GroupBaseDn": "DC=example,DC=com",
  "MemberAttribute": "member:1.2.840.113556.1.4.1941:",
  "TeamGroups": [
    { "Group": "CN=Backend,OU=Groups,DC=example,DC=com", "Team": "backend" },
    { "Group": "CN=Backend leads,OU=Groups,DC=example,DC=com", "Team": "backend", "IsOwner": true }
  ]
}]
```

The `UserFilter` in this example excludes disabled accounts, and the `MemberAttribute` includes nested groups. Copy the numeric identifiers unchanged.

## OpenLDAP

```json
"Directories": [{
  "Name": "company",
  "Url": "ldaps://ldap.example.com",
  "BindDn": "cn=reader,dc=example,dc=com",
  "BindPassword": "…",
  "UserBaseDn": "ou=people,dc=example,dc=com",
  "GroupBaseDn": "ou=groups,dc=example,dc=com",
  "MemberAttribute": "memberUid",
  "MemberValueAttribute": "uid",
  "TeamGroups": [
    { "Group": "cn=backend,ou=groups,dc=example,dc=com", "Team": "backend" },
    { "Group": "cn=leads,ou=groups,dc=example,dc=com", "Team": "backend", "IsOwner": true }
  ]
}]
```

If your groups list the full DN of their members (`groupOfNames`), leave out `MemberAttribute` and `MemberValueAttribute`.

## Assign groups

| Setting | Description |
| --- | --- |
| `TeamGroups` | Adds the members of a group to a [team](teams-and-permissions.md). `Team` is the short name of the team, which you can find in its settings. Set `IsOwner` to make them team owners |
| `SpaceGroups` | Gives the members of a group access to a single space, even if they aren't in its team |

```json
"SpaceGroups": [
  { "Group": "cn=auditors,ou=groups,dc=example,dc=com", "Space": "handbook", "Role": "Reader" }
]
```

## Accounts and permissions

**First sign-in.** Kribble creates an account automatically, no invitation is needed. If an account with the same email address already exists, it is linked to the directory, and its password, sessions and access tokens become invalid. Administrators keep them, so that they can also sign in with their Kribble password.

> [!WARNING]
> Accounts are matched by email address. Make sure that users can't change their own email address in the directory. Otherwise, someone could enter the address of an administrator and take over the account.

**Group changes.** Teams and roles are updated at the next sign-in, or within an hour. Permissions that were assigned in Kribble aren't changed. Users who aren't in any of the configured groups can sign in, but have no access until someone adds them to a team.

**Changed details.** Users keep their account if their login name or email address changes.

**Removed users.** Users who are removed from the directory, or no longer match the `UserFilter`, are signed out within an hour, and their access tokens stop working. Their pages are kept. If they return, their access is restored. If their directory entry was recreated, they have to create new access tokens.

**Unavailable directory.** If the directory can't be reached, accounts and permissions stay unchanged, but directory users can't sign in.

> [!TIP]
> Keep at least one administrator account with a password in Kribble, so that you can sign in if the directory is unavailable.

## Encryption

Use `ldaps://`, or `ldap://` with `"StartTls": true`. Otherwise, passwords are transmitted unencrypted, and the server logs a warning at startup.

If your directory uses a private certificate authority, set the environment variable `SSL_CERT_FILE` to the path of its certificate. With Docker, mount the certificate into the container.

To disable certificate validation in a test environment, set `"AcceptAnyCertificate": true`.
