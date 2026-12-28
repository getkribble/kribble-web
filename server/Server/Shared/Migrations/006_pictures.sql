-- Pictures are referenced by the hash of the file.
alter table users add picture text;

-- The operator of the server. The table always has one row.
create table organisation (
    only_one boolean primary key default true check (only_one),
    name     text not null default '',  -- '' for the product name
    picture  text
);

insert into organisation default values;
