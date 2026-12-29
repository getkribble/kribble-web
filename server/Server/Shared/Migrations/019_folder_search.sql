-- For searches in a folder. The pattern operators let starts_with use the index.
create index on notes (space_id, path text_pattern_ops);
