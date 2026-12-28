-- Users of an LDAP directory, such as Active Directory.
alter table users
    add directory       text,          -- the name of the directory in the settings, null for other users
    add directory_login text,          -- the login name in the directory
    add disabled_at     timestamptz;   -- set when the user is no longer in the directory

-- True for roles from directory groups, which are removed together with the group membership.
alter table space_members add from_directory boolean not null default false;
