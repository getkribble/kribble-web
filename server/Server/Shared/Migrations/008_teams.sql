create table teams (
    id         uuid primary key,
    slug       text not null unique,         -- used in the settings and in addresses
    name       text not null,
    created_at timestamptz not null default now()
);

create table team_members (
    team_id        uuid not null references teams on delete cascade,
    user_id        uuid not null references users on delete cascade,
    is_owner       boolean not null,
    from_directory boolean not null default false, -- as in space_members
    primary key (team_id, user_id)
);
create index on team_members (user_id);

-- Existing users and spaces are assigned to a first team.
insert into teams (id, slug, name)
select gen_random_uuid(), 'team', coalesce(nullif(name, ''), 'Team') from organisation;

insert into team_members (team_id, user_id, is_owner)
select teams.id, users.id, users.is_admin from teams cross join users;

alter table spaces add team_id uuid references teams; -- prevents deleting a team with spaces
update spaces set team_id = (select id from teams);
alter table spaces alter column team_id set not null;
create index on spaces (team_id);

-- The role now applies to the members of the team instead of all users.
alter table spaces rename column everyone_role to team_role;

-- An invite is either for a team or for a single space.
alter table invites
    add team_id       uuid references teams on delete cascade,
    add is_team_owner boolean not null default false;
