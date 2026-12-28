-- pg_dump restores with an empty search_path, so functions need the prefix "public.". Otherwise the rows of
-- the table notes can't be restored.
create or replace function search_words(title text, body text) returns tsvector
    language sql immutable strict parallel safe
    as $$
        select setweight(to_tsvector('simple', public.plain(title)), 'A')
            || setweight(to_tsvector('english', title), 'A')
            || setweight(to_tsvector('hungarian', title), 'A')
            || to_tsvector('simple', public.plain(left(body, 500000)))
            || to_tsvector('english', left(body, 500000))
            || to_tsvector('hungarian', left(body, 500000))
    $$;
