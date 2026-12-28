-- The template for commit messages, with placeholders such as {{Change}}. '' for the default message.
alter table git_connections add commit_message text not null default '';
