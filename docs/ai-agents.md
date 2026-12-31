---
description: Connect Claude, Codex and other AI applications to Kribble with MCP
order: 2
---

# AI agents

Kribble has a built-in [MCP](https://modelcontextprotocol.io) server. AI applications that support MCP can use it to search, read and edit pages with the permissions of your account.

## Connect an application

The [command line](command-line.md#installation) can configure Claude Desktop, Claude Code and Codex for you:

```sh
kribble login work https://kribble.example.com
kribble mcp install
```

Quit the applications completely and open them again afterwards.

To configure only one application, add its name: `claude-desktop`, `claude-code` or `codex`.

```sh
kribble mcp install claude-desktop
```

The applications start `kribble` in the background to communicate with your server. The server therefore doesn't have to be accessible from the internet, only from your computer. Your access token is stored in your profile and isn't copied to the settings of the applications.

By default, the applications use your current [profile](command-line.md#profiles), and changing it doesn't require a restart. To always use the same one, add `--profile work`.

To remove Kribble from the applications, run `kribble mcp uninstall`.

> [!NOTE]
> If you installed the command [with npm](command-line.md#install-with-npm) and switch to a different Node.js installation, install `@kribble/cli` there and run `kribble mcp install` again. If your server was unavailable when an application started, restart the application.

## Connect without the command line

Applications that support HTTP headers can connect to the server directly:

1. Go to **Account settings → CLI and agents** and create an access token.
2. Add an MCP server with these details to your application:

   | Setting | Value |
   | --- | --- |
   | Address | `https://kribble.example.com/mcp` |
   | Header | `Authorization: Bearer <token>` |

For example, in Claude Code:

```sh
claude mcp add --transport http kribble https://kribble.example.com/mcp \
  --header "Authorization: Bearer <token>"
```

Cloud-based applications, such as claude.ai, can only connect to servers that are accessible from the internet.

## Permissions

An agent can do the following, within the permissions of your account:

- List spaces, folders and pages
- Search and read pages and comments
- Create, edit, move and delete pages
- Write comments

To prevent an agent from making changes, use a read-only access token.

Pages that an agent deletes stay in the trash for 30 days. After each save, the agent receives a list of errors in the page, such as broken links, so that it can correct them.

## Review changes

Changes made by an agent are recorded under your name together with the name of the access token. You can find them in the **Activity** on the home page and in the **History** of each page, where you can also restore a previous version.

In a folder that is connected to a [git repository](git-repositories.md), each change by an agent also creates a commit.

## Work with files

Agents that work with files, such as coding agents, can use the [command line](command-line.md#synchronise-a-space) instead of MCP. `kribble pull` downloads pages as markdown files, and `kribble push` uploads the changes.

## Published sites

Agents can search and read a public [site](publishing-sites.md) without an account or an access token:

```sh
claude mcp add quest-docs -- kribble mcp docs https://docs.example.com
```
