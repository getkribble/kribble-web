alter table sites
    add generator text not null default '';  -- the name of the generator in the settings, '' for the default
