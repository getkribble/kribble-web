-- Templates were shared by all teams, so each team gets a copy.
alter table templates
    add team_id uuid references teams on delete cascade,
    drop constraint templates_name_key;

insert into templates (id, team_id, name, fields, file, created_at)
select gen_random_uuid(), teams.id, templates.name, fields, file, templates.created_at
from templates cross join teams;

delete from templates where team_id is null;

alter table templates
    alter column team_id set not null,
    add unique (team_id, name);
