# Kribble

Kribble is a self-hosted wiki for teams, based on markdown.

- **Edit pages in place.** Pages are written in markdown, with diagrams, charts, tabs, steps and cards.
- **Publish websites** from a space or folder, on the same server, over SSH or to Cloudflare.
- **Synchronise with git.** Files in a repository become pages, and every save creates a commit.
- **Connect AI agents**, which can read and edit pages over MCP.
- **Export to Word** with your organisation's template.
- **Manage access** with teams, LDAP and Active Directory.

![The web app, with a page about a deployment](docs/_assets/app.png)

## Try it

You need .NET 10, Node.js 26 with pnpm, and Docker.

```sh
node build.mjs
node demo.mjs
```

Open http://localhost:5080 and sign in with the account that the demo prints.

## Documentation

The documentation is available at [getkribble.com/docs](https://getkribble.com/docs/). Its source is in the `docs/` folders of the repositories.

| User guide | |
| --- | --- |
| [Getting started](docs/getting-started.md) | Create, edit and find pages |
| [Markdown syntax](https://github.com/getkribble/kribble-engine/blob/main/docs/language.md) | Formatting, links and callouts |
| [Blocks](https://github.com/getkribble/kribble-blocks/blob/main/docs/blocks.md) | Tabs, steps, cards, diagrams and charts |
| [Teams and permissions](docs/teams-and-permissions.md) | Control access to pages |
| [Publishing sites](docs/publishing-sites.md) | Publish spaces and folders as websites |
| [Import and export](docs/import-and-export.md) | Markdown files and zip archives |
| [Word export](docs/word-export.md) | Documents based on your own template |
| [Git repositories](docs/git-repositories.md) | Synchronise folders with a repository |
| [AI agents](docs/ai-agents.md) | Connect Claude, Codex and other applications |
| [Command line](docs/command-line.md) | Synchronise and check files |

| Administration | |
| --- | --- |
| [Installation](docs/installation.md) | Install script, manual installation, Docker and HTTPS |
| [Updates and backups](docs/updates-and-backups.md) | Update, back up and restore a server |
| [LDAP and Active Directory](docs/ldap.md) | Sign-in with existing accounts |
| [Git hosts](docs/git-hosts.md) | Allow repositories and add webhooks |
| [Publishing targets](docs/publishing-targets.md) | SSH, Cloudflare and site generators |
| [Custom blocks](docs/custom-blocks.md) | Add blocks to a server |

## Build from source

| Output | Command |
| --- | --- |
| The archive for Linux, in `dist/release` | `node build.mjs`, then `node installer/build.mjs` |
| The Docker image | `docker build -t kribble .` |

All settings are documented in [appsettings.example.json](server/Server/appsettings.example.json).

### Release

The version is in [product.json](product.json). The **Release** workflow on GitHub builds `main` and creates a draft release. The same can be done on a computer:

```sh
node release.mjs                  # the archive for Linux, as a draft
node release.mjs --docker --npm   # also publishes the Docker image and the command line, which have no draft
```

This requires the tools for building from source, git and the [GitHub CLI](https://cli.github.com), signed in with `gh auth login --scopes write:packages`. `--npm` also requires `npm login`.

## Development

### The packages

These packages have their own repositories, and are installed from npm.

| Repository | Description |
| --- | --- |
| [kribble-engine](https://github.com/getkribble/kribble-engine) | Reads pages and turns them into HTML, Word documents and sites |
| [kribble-blocks](https://github.com/getkribble/kribble-blocks) | Tabs, steps, cards and the other blocks |
| [kribble-diagrams](https://github.com/getkribble/kribble-diagrams) | Draws diagrams and charts |

### Run

| Command | Description |
| --- | --- |
| `docker compose up -d` | Starts the database |
| `node build.mjs engine` | Builds the command line program, which the server needs. Repeat it after a change in `cli/` |
| `dotnet watch --project server/Server` | Runs the server at http://localhost:5080 |
| `pnpm dev` in `web/` | Runs the web app at http://localhost:5173 |

### Test

| Folder | Command | Notes |
| --- | --- | --- |
| `cli/` | `pnpm test` | |
| `web/` | `pnpm test` | |
| `web/` | `pnpm e2e` | In a browser. Needs `node build.mjs` first |
| `server/` | `dotnet test --project Server.Tests` | Starts its own Postgres |

For an overview of the code, see [Architecture](docs/architecture.md).

## Licence

[GNU AGPL, version 3](LICENSE). You can use, change and share Kribble. If you run a changed version for others, you have to give them its code.

The command line in [`cli/`](cli/LICENSE) is under the MIT licence, with the two style files of the web app that it uses, `colours.css` and `elements.css`. So are the packages and the extensions.

Copyright © 2026 Erik Szabó
