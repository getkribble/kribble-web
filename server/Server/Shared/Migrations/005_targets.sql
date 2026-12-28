alter table sites
    add target   text not null default '',  -- the name of the publish target in the settings, '' for this server
    add address  text not null default '',  -- the public address, '' before the first build
    add taken_at timestamptz;               -- when a server started the build, null when no build is running

update sites set address = '/sites/' || slug || '/';
