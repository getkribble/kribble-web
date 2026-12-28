#!/usr/bin/env bash
# Installs or updates Kribble on this server. The instructions are in installation.md next to this file.
#
#   sudo ./install.sh                                    with a database in the local Postgres
#   sudo ./install.sh --database "Host=…;Database=…;…"   with a database elsewhere
#
# An update keeps the settings and the data. If the new version doesn't start, the old one is restored.
set -euo pipefail

PROGRAM=/opt/kribble
PREVIOUS_PROGRAM=/opt/kribble.previous
SETTINGS=/etc/kribble/appsettings.json
DATA=/var/lib/kribble
BACKUPS=/var/backups/kribble
SERVICE=/etc/systemd/system/kribble.service
LOCAL_DATABASE="Host=/var/run/postgresql;Database=kribble;Username=kribble"

BACKUPS_TO_KEEP=5
SECONDS_TO_START=120
MAX_RESTARTS=2

release=$(dirname "$(readlink -f "$0")")
database=$LOCAL_DATABASE
backup=

main() {
  read_options "$@"
  check_requirements
  cd / # other users can't access this folder

  if [ -d "$PROGRAM" ]; then
    [ "$database" = "$LOCAL_DATABASE" ] || fail "--database is only for the first installation. To change the database, edit $SETTINGS."
    update
  else
    install_first_time
  fi
}

read_options() {
  while [ $# -gt 0 ]; do
    case $1 in
      --database)
        [ $# -ge 2 ] || fail "--database needs a connection string."
        database=$2
        shift 2
        ;;
      *) fail "Unknown option: $1. Use: sudo ./install.sh [--database \"<connection string>\"]" ;;
    esac
  done
}

# Runs before any change.
check_requirements() {
  [ "$(id -u)" = 0 ] || fail "Run it as root: sudo ./install.sh"
  [ "$(uname -m)" = x86_64 ] || fail "This version requires an x86-64 processor. This server has $(uname -m)."
  [ -d /run/systemd/system ] || fail "This server doesn't run systemd, which is required."
  [ ! -e "$PREVIOUS_PROGRAM" ] || fail "$PREVIOUS_PROGRAM is left over from an interrupted update. See updates-and-backups.md."

  local missing=()
  has_dotnet || missing+=("ASP.NET Core 10: sudo apt install aspnetcore-runtime-10.0")
  has_node || missing+=("Node.js 26, or at least 22.22: see installation.md")
  has git || missing+=("git: sudo apt install git")
  has curl || missing+=("curl: sudo apt install curl")
  if is_database_local; then
    has psql && has pg_dump || missing+=("PostgreSQL: sudo apt install postgresql, or use --database")
  fi

  if [ ${#missing[@]} -gt 0 ]; then
    echo "Install these first:" >&2
    printf '  - %s\n' "${missing[@]}" >&2
    exit 1
  fi
}

has() {
  command -v "$1" > /dev/null
}

has_dotnet() {
  has dotnet && dotnet --list-runtimes | grep -q '^Microsoft\.AspNetCore\.App 10\.'
}

has_node() {
  has node && node -e 'const [major, minor] = process.versions.node.split("."); process.exit(major > 22 || (major == 22 && minor >= 22) ? 0 : 1)'
}

# After the first installation, the settings have the database.
is_database_local() {
  if [ -f "$SETTINGS" ]; then
    grep -qF "$LOCAL_DATABASE" "$SETTINGS"
  else
    [ "$database" = "$LOCAL_DATABASE" ]
  fi
}

install_first_time() {
  echo "Installing Kribble $(get_version "$release")"
  add_user
  [ -f "$SETTINGS" ] || add_settings
  if is_database_local; then add_database; fi
  copy_program
  start_service

  if ! wait_until_running; then
    show_log
    fail "Kribble didn't start. Check the settings in $SETTINGS, then run: sudo systemctl restart kribble"
  fi

  echo
  echo "Kribble is running at $(get_local_address) and only accepts local connections."
  echo "To set up HTTPS, see installation.md."
  echo "Create the first account immediately afterwards. It becomes the administrator."
}

update() {
  echo "Updating Kribble from $(get_version "$PROGRAM") to $(get_version "$release")"
  if ! is_database_local; then ask_for_backup; fi
  systemctl stop kribble
  # From this point, any exit restores the old version.
  trap go_back EXIT
  if is_database_local; then back_up_database; fi
  mv "$PROGRAM" "$PREVIOUS_PROGRAM"
  copy_program
  start_service

  if ! wait_until_running; then
    show_log
    echo "The new version didn't start." >&2
    exit 1
  fi

  trap - EXIT
  rm -rf "$PREVIOUS_PROGRAM"
  echo "Kribble $(get_version "$PROGRAM") is running."
}

go_back() {
  trap - EXIT
  echo "Restoring the previous version." >&2
  systemctl stop kribble || true
  if [ -d "$PREVIOUS_PROGRAM" ]; then
    # The new version may have migrated the database already.
    if is_database_local; then restore_database; fi
    rm -rf "$PROGRAM"
    mv "$PREVIOUS_PROGRAM" "$PROGRAM"
  fi
  start_service

  wait_until_running || fail "The previous version didn't start either. To see the log, run: sudo journalctl -u kribble"
  fail "The update failed. Kribble $(get_version "$PROGRAM") is running again."
}

add_user() {
  if ! id kribble > /dev/null 2>&1; then
    useradd --system --user-group --home-dir "$DATA" --shell /usr/sbin/nologin kribble
  fi
  install -d -o kribble -g kribble -m 750 "$DATA"
}

# Readable only by root and the service, because they can contain passwords.
add_settings() {
  install -d "$(dirname "$SETTINGS")"
  install -o root -g kribble -m 640 /dev/null "$SETTINGS"
  node -e '
    const [template, localDatabase, database] = process.argv.slice(1)
    const text = require("fs").readFileSync(template, "utf8")
    process.stdout.write(text.replace(JSON.stringify(localDatabase), () => JSON.stringify(database)))
  ' "$release/appsettings.json" "$LOCAL_DATABASE" "$database" > "$SETTINGS"
}

# Postgres authenticates the service by its user name, so there is no password.
add_database() {
  if [ -z "$(run_sql "select 1 from pg_roles where rolname = 'kribble'")" ]; then
    run_as postgres createuser kribble
  fi
  if [ -z "$(run_sql "select 1 from pg_database where datname = 'kribble'")" ]; then
    run_as postgres createdb --owner=kribble --encoding=UTF8 --template=template0 kribble
  fi
}

copy_program() {
  install -d "$PROGRAM"
  cp -r "$release"/{server,engine,generators,kribble.service,LICENSE} "$PROGRAM/"
  chown -R root:root "$PROGRAM"
  chmod -R u=rwX,go=rX "$PROGRAM"
  # Generators write temporary files next to their packages.
  for generator in "$PROGRAM"/generators/*/; do
    install -d -o kribble -g kribble "$generator/work"
  done
  # ASP.NET Core reads this file after the appsettings.json next to it.
  ln -s "$SETTINGS" "$PROGRAM/server/appsettings.Production.json"
}

start_service() {
  install -m 644 "$PROGRAM/kribble.service" "$SERVICE"
  systemctl daemon-reload
  systemctl enable --quiet kribble
  systemctl reset-failed kribble
  systemctl restart kribble
}

wait_until_running() {
  local address
  address=$(get_local_address)
  for ((i = 0; i < SECONDS_TO_START; i++)); do
    if [ "$(curl --silent --max-time 5 "$address/health")" = ok ]; then return 0; fi
    # systemd keeps restarting it, also when that can't help.
    if [ "$(systemctl show kribble --property=NRestarts --value)" -gt "$MAX_RESTARTS" ]; then return 1; fi
    sleep 1
  done
  return 1
}

show_log() {
  journalctl --unit=kribble --lines=20 --no-pager --output=cat >&2
}

ask_for_backup() {
  read -r -p "This script doesn't back up a database that is elsewhere. Have you done that? [y/N] " answer || true
  [ "$answer" = y ] || fail "Update cancelled. Back up the database first."
}

back_up_database() {
  install -d -m 700 "$BACKUPS"
  backup="$BACKUPS/$(date +%Y-%m-%d-%H%M%S).dump"
  run_as kribble pg_dump --format=custom kribble > "$backup"
  echo "Database backup: $backup"
  find "$BACKUPS" -name '*.dump' | sort --reverse | tail -n +$((BACKUPS_TO_KEEP + 1)) | xargs --no-run-if-empty rm
}

# The current database is deleted only after the restore.
restore_database() {
  run_as postgres dropdb --if-exists kribble_restored
  run_as postgres createdb --owner=kribble --encoding=UTF8 --template=template0 kribble_restored
  run_as kribble pg_restore --exit-on-error --no-comments --dbname=kribble_restored < "$backup"
  run_as postgres dropdb --force kribble
  run_sql "alter database kribble_restored rename to kribble"
}

get_version() {
  node -p 'JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")).version' "$1/server/product.json"
}

# Such as http://127.0.0.1:5080, also when it listens on all addresses.
get_local_address() {
  sed -nE 's/^ *"Urls": *"([^";]*).*/\1/p' "$SETTINGS" | sed -E 's#//(\+|\*|0\.0\.0\.0|\[::\])#//127.0.0.1#'
}

run_sql() {
  run_as postgres psql --no-psqlrc --tuples-only --no-align --command="$1"
}

run_as() {
  local user=$1
  shift
  runuser -u "$user" -- "$@"
}

fail() {
  echo "$1" >&2
  exit 1
}

main "$@"
