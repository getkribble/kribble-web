-- Links that show a page, a folder or a space to anyone without an account.
create table share_links (
    id         uuid primary key,
    space_id   uuid not null references spaces on delete cascade,
    path       text not null,               -- of a page or folder, '' for the whole space
    secret     text not null unique,        -- not hashed, so that the link can be copied again
    created_by uuid not null references users on delete cascade,
    created_at timestamptz not null default now(),
    expires_at timestamptz                  -- null for a link that doesn't expire
);
create index on share_links (space_id);
