alter table sites add pages_read_at timestamptz; -- when the pages of the published build were read
update sites set pages_read_at = built_at where build > 0;
