-- Folders of spaces that are synced with a folder of a git repository.
create table git_connections (
    id                  uuid primary key,
    space_id            uuid not null references spaces on delete cascade,
    folder              text not null,             -- in the space, '' for the whole space
    address             text not null,             -- of the repository, such as https://github.com/company/backend
    repository_folder   text not null default '',  -- in the repository, '' for the whole repository
    main_branch         text not null,             -- the branch whose pages are in the space itself
    is_main_read_only   boolean not null default false, -- pages can only be changed on other branches
    webhook_received_at timestamptz,
    created_at          timestamptz not null default now(),
    unique (space_id, folder)
);
create index on git_connections (lower(address));

-- The pages of every other branch are in a hidden space with the same paths. The permissions of its parent apply.
alter table spaces add parent_id uuid references spaces on delete cascade;
create index on spaces (parent_id);

create table git_branches (
    id                 uuid primary key,
    connection_id      uuid not null references git_connections on delete cascade,
    name               text not null,
    space_id           uuid not null references spaces on delete cascade, -- the space with the pages of the branch
    commit_hash        text not null default '',     -- the last synced commit
    skipped_files      jsonb not null default '[]',  -- files that can't be in the space, with the reason
    error              text not null default '',     -- the error of the last fetch or commit
    fetch_requested_at timestamptz default now(),    -- null when no fetch is requested
    commit_due_at      timestamptz,                  -- null when there are no uncommitted changes
    checked_at         timestamptz,                  -- the end of the last fetch, including failed ones
    last_used_at       timestamptz not null default now(),
    unique (connection_id, name)
);
create index on git_branches (space_id);

-- The files in the last synced commit of a branch. A page with a different path or text has uncommitted changes.
create table synced_files (
    branch_id             uuid not null references git_branches on delete cascade,
    path                  text not null,              -- relative to the connected folder
    blob_hash             text not null,              -- the hash in git, '' for a file that isn't in git
    note_id               uuid references notes on delete set null,  -- null for files that aren't pages
    note_version          integer not null default 0, -- the version with the text of the commit, 0 for none
    file_hash             text not null default '',   -- as in the table files, '' for pages
    conflicting_blob_hash text,                       -- the hash in git of a version that couldn't be merged
    primary key (branch_id, path)
);
create index on synced_files (note_id);

-- The author of the commit, for versions from git. Their author_id is null.
alter table note_versions add git_author text;

-- The user who moved the page to the trash, or null when it was deleted in git.
alter table notes add deleted_by uuid references users on delete set null;
