-- The permanent id of the user in the directory. Login names and email addresses can change or be reused.
alter table users add directory_id text;

create unique index on users (directory, directory_id);
