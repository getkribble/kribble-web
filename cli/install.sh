#!/bin/sh
# Installs or updates the kribble command for the current user, with its own copy of Node.js:
#
#   curl -fsSL https://getkribble.com/install.sh | sh
set -eu

NODE_DOWNLOADS=https://nodejs.org/dist/latest-v26.x
PACKAGE=@kribble/cli
PROGRAM="$HOME/.kribble/program"
NEW_PROGRAM="$PROGRAM.new"
OLD_PROGRAM="$PROGRAM.old"
PATH_LINE='export PATH="$HOME/.kribble/program/bin:$PATH"'

main() {
  system=$(get_system)
  processor=$(get_processor)
  rm -rf "$NEW_PROGRAM" "$OLD_PROGRAM"
  mkdir -p "$NEW_PROGRAM/node" "$NEW_PROGRAM/cli" "$NEW_PROGRAM/bin"
  trap 'rm -rf "$NEW_PROGRAM"' EXIT

  download_node
  echo "Installing $PACKAGE"
  # Its programs look for node in the PATH. Without /dev/null, they could read the rest of this script.
  PATH="$NEW_PROGRAM/node/bin:$PATH" npm install --prefix "$NEW_PROGRAM/cli" --no-audit --no-fund --no-update-notifier \
    --loglevel=error "$PACKAGE@latest" < /dev/null
  write_command
  version=$("$NEW_PROGRAM/bin/kribble" version)

  if [ -d "$PROGRAM" ]; then mv "$PROGRAM" "$OLD_PROGRAM"; fi
  mv "$NEW_PROGRAM" "$PROGRAM"
  rm -rf "$OLD_PROGRAM"

  echo "Kribble $version is installed."
  warn_about_other_copy
  add_to_path
}

get_system() {
  case $(uname -s) in
    Linux) echo linux ;;
    Darwin) echo darwin ;;
    *) fail "This system isn't supported. On Windows, use the command for PowerShell." ;;
  esac
}

get_processor() {
  case $(uname -m) in
    x86_64 | amd64) echo x64 ;;
    arm64 | aarch64) echo arm64 ;;
    *) fail "The processor $(uname -m) isn't supported." ;;
  esac
}

download_node() {
  # A line has the checksum and the name, such as node-v26.15.1-linux-x64.tar.gz.
  line=$(curl -fsSL "$NODE_DOWNLOADS/SHASUMS256.txt" | grep -- "-$system-$processor.tar.gz\$")
  archive=${line##* }
  file="$NEW_PROGRAM/$archive"
  echo "Downloading $archive"
  curl -fL --progress-bar -o "$file" "$NODE_DOWNLOADS/$archive"

  # macOS has no sha256sum.
  if command -v sha256sum > /dev/null; then checksum=$(sha256sum "$file"); else checksum=$(shasum -a 256 "$file"); fi
  [ "${checksum%% *}" = "${line%% *}" ] || fail "The download is damaged. Try again."

  tar -xzf "$file" -C "$NEW_PROGRAM/node" --strip-components=1
  rm "$file"
  "$NEW_PROGRAM/node/bin/node" --version > /dev/null || fail_to_start
}

write_command() {
  cat > "$NEW_PROGRAM/bin/kribble" << 'END'
#!/bin/sh
program=$(dirname "$0")/..
exec "$program/node/bin/node" "$program/cli/node_modules/@kribble/cli/bin/engine.mjs" "$@"
END
  chmod +x "$NEW_PROGRAM/bin/kribble"
}

fail_to_start() {
  fail "Node.js doesn't start on this system.
If libatomic is missing, install it: sudo apt install libatomic1
On Alpine Linux, use npm instead: npm install -g $PACKAGE"
}

# Such as one that was installed with npm.
warn_about_other_copy() {
  other=$(command -v kribble || true)
  if [ -n "$other" ] && [ "$other" != "$PROGRAM/bin/kribble" ]; then
    echo "There is another copy, which your terminal may use instead: $other"
    echo "If you installed it with npm, remove it: npm uninstall -g $PACKAGE"
  fi
}

add_to_path() {
  case ":$PATH:" in *":$PROGRAM/bin:"*) return ;; esac

  case "${SHELL:-}" in
    */zsh) settings="${ZDOTDIR:-$HOME}/.zshrc" ;;
    # Terminals on a Mac start login shells, which don't read .bashrc.
    */bash) if [ "$(uname -s)" = Darwin ]; then settings="$HOME/.bash_profile"; else settings="$HOME/.bashrc"; fi ;;
    *)
      echo "Add $PROGRAM/bin to your PATH."
      return
      ;;
  esac
  if ! grep -qxF "$PATH_LINE" "$settings" 2> /dev/null; then
    printf '\n%s\n' "$PATH_LINE" >> "$settings"
  fi
  echo "The command was added to $settings. Open a new terminal to use it."
}

fail() {
  echo "$1" >&2
  exit 1
}

# At the end, so that an interrupted download of this script runs nothing.
main
