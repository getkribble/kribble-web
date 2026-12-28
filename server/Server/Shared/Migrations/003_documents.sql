-- Word templates for exporting pages.
create table templates (
    id         uuid primary key,
    name       text not null unique,
    fields     text[] not null,        -- names of the values to enter, such as a document number
    file       bytea not null,
    created_at timestamptz not null default now()
);
