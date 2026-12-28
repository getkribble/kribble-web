create extension if not exists pg_trgm;
create extension if not exists unaccent;

-- An index requires an immutable function, and unaccent() isn't declared as one because its
-- dictionary could be replaced.
create function plain(text) returns text
    language sql immutable strict parallel safe
    as $$ select lower(public.unaccent('public.unaccent', $1)) $$;

-- The words as written, and their English and Hungarian stems.
create function search_words(title text, body text) returns tsvector
    language sql immutable strict parallel safe
    as $$
        select setweight(to_tsvector('simple', plain(title)), 'A')
            || setweight(to_tsvector('english', title), 'A')
            || setweight(to_tsvector('hungarian', title), 'A')
            || to_tsvector('simple', plain(left(body, 500000)))
            || to_tsvector('english', left(body, 500000))
            || to_tsvector('hungarian', left(body, 500000))
    $$;

-- Highlights matches in search results, ignoring accents.
create text search configuration shown (copy = simple);
alter text search configuration shown
    alter mapping for word, hword, hword_part with unaccent, simple;

create table users (
    id            uuid primary key,
    email         text not null,
    name          text not null,
    password_hash text,                      -- null without a password
    is_admin      boolean not null default false,
    created_at    timestamptz not null default now()
);
create unique index on users (lower(email));

create table sessions (
    hash       bytea primary key,            -- of the cookie, which isn't stored
    user_id    uuid not null references users on delete cascade,
    expires_at timestamptz not null
);

create table spaces (
    id            uuid primary key,
    slug          text not null unique,
    name          text not null,
    everyone_role smallint not null default 0, -- the role of every user with an account
    created_at    timestamptz not null default now()
);

-- Roles: 0 none, 1 reader, 2 writer, 3 owner.
create table space_members (
    space_id uuid not null references spaces on delete cascade,
    user_id  uuid not null references users on delete cascade,
    role     smallint not null check (role between 1 and 3),
    primary key (space_id, user_id)
);
create index on space_members (user_id);

create table invites (
    hash       bytea primary key,
    space_id   uuid references spaces on delete cascade,
    role       smallint not null default 0,
    created_by uuid references users on delete set null,
    expires_at timestamptz not null
);

-- Access tokens for the command line, editors and agents. A token has the rights of its user, optionally
-- limited to some spaces or to reading.
create table tokens (
    id           uuid primary key,
    hash         bytea not null unique,
    user_id      uuid not null references users on delete cascade,
    name         text not null,
    can_write    boolean not null,
    space_ids    uuid[],                     -- null for all spaces
    created_at   timestamptz not null default now(),
    expires_at   timestamptz,
    last_used_at timestamptz
);
create index on tokens (user_id);

-- Pages. The columns from title to links are derived from the text by the engine, for lists and search.
create table notes (
    id          uuid primary key,
    space_id    uuid not null references spaces on delete cascade,
    path        text not null,               -- relative to the space, such as guides/quests.md
    text        text not null,
    version     integer not null,
    title       text not null,
    description text not null default '',
    icon        text not null default '',
    sort        integer,                     -- the order in the settings of the page
    body        text not null default '',    -- the text without markup
    links       text[] not null default '{}',
    words       tsvector generated always as (search_words(title, body)) stored,
    created_at  timestamptz not null default now(),
    updated_at  timestamptz not null default now(),
    deleted_at  timestamptz                  -- set for pages in the trash
);
-- File names on Windows and macOS are case-insensitive.
create unique index on notes (space_id, lower(path)) where deleted_at is null;
create index on notes using gin (words);
create index on notes using gin (plain(title) gin_trgm_ops);
create index on notes using gin (plain(left(body, 100000)) gin_trgm_ops);
create index on notes using gin (links);

-- All versions of the pages, including the current one.
create table note_versions (
    note_id    uuid not null references notes on delete cascade,
    version    integer not null,
    path       text not null,
    text       text not null,
    links      text[] not null default '{}', -- files linked from old versions aren't deleted
    author_id  uuid references users on delete set null,
    token_name text,                         -- set for changes made with an access token
    note       text not null default '',     -- the reason for the change, such as "Moved from a.md"
    created_at timestamptz not null default now(),
    primary key (note_id, version)
);
create index on note_versions using gin (links);

create table comments (
    id          uuid primary key,
    note_id     uuid not null references notes on delete cascade,
    reply_to    uuid references comments on delete cascade,
    author_id   uuid references users on delete set null,
    token_name  text,
    text        text not null,
    created_at  timestamptz not null default now(),
    edited_at   timestamptz,
    resolved_at timestamptz
);
create index on comments (note_id);

-- The contents of files are stored in the data folder, named after their hash.
create table files (
    space_id   uuid not null references spaces on delete cascade,
    path       text not null,
    hash       text not null,
    size       bigint not null,
    created_by uuid references users on delete set null,
    created_at timestamptz not null default now(),
    primary key (space_id, path)
);
create unique index on files (space_id, lower(path));
create index on files (hash);

create table sites (
    id          uuid primary key,
    space_id    uuid not null references spaces on delete cascade,
    folder      text not null default '',    -- '' for the whole space
    slug        text not null unique,
    settings    jsonb not null,              -- in the format of site.json
    is_public   boolean not null,
    status      text not null default 'new', -- new, waiting, building, ready or failed
    log         text not null default '',
    build       integer not null default 0,  -- the number of the published build
    built_at    timestamptz,
    created_at  timestamptz not null default now()
);
create index on sites (space_id);
