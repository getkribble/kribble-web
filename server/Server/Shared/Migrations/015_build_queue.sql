alter table sites add queued_at timestamptz not null default now();
