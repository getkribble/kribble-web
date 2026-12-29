-- Set for the team with the private spaces of a single user. Nobody else can become a member of it.
alter table teams add personal_user_id uuid unique references users;
