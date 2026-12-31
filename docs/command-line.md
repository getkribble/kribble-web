---
description: Synchronise, check and export pages with the kribble command
order: 3
---

# Command line

The `kribble` command synchronises pages with markdown files on your computer, checks them for errors, exports them, and connects AI applications to your server.

## Installation

On Windows, run this command in PowerShell:

```powershell
irm https://getkribble.com/install.ps1 | iex
```

On macOS and Linux, run this command in a terminal:

```sh
curl -fsSL https://getkribble.com/install.sh | sh
```

Both install the command for your user account and add it to your `PATH`. To update it, run the same command again, then restart your editor and AI applications.

The scripts download [Node.js](https://nodejs.org) and the npm package `@kribble/cli` to `.kribble/program` in your home directory. This copy of Node.js is only used by Kribble. To uninstall the command, delete this directory. The source of both scripts is available on GitHub: [install.ps1](https://github.com/getkribble/kribble-web/blob/main/cli/install.ps1) and [install.sh](https://github.com/getkribble/kribble-web/blob/main/cli/install.sh).

> [!NOTE]
> On Linux, the command requires the library `libatomic`. If it is missing, install it first, for example with `sudo apt install libatomic1`. Alpine Linux is only supported with npm.

### Install with npm

If you already use Node.js 22.22 or later, you can install the command with npm instead:

```sh
npm install -g @kribble/cli
```

Run the same command to update it. With a version manager such as nvm or fnm, the command is only available in the version of Node.js that was active during the installation.

## Sign in

Create an access token in your account settings, then run:

```sh
kribble login work https://kribble.example.com
```

The command asks for the token and saves it together with the address of the server as a profile. `work` is the name of the profile and can be chosen freely. To upload changes, the token needs write access.

To replace an expired token, run `kribble login work`.

### Profiles

Create a profile for each server or account that you use. Commands use the current profile, which is the one you created last or selected with `kribble profile use`.

| Command | Description |
| --- | --- |
| `kribble profile` | List all profiles |
| `kribble profile use work` | Change the current profile |
| `kribble list handbook --profile work` | Use a different profile for a single command |
| `kribble logout work` | Delete a profile |

Folders that you have downloaded stay linked to their server, regardless of the current profile.

Profiles are stored in `.kribble/profiles.json` in your home directory.

### Use in CI

In automated environments, set environment variables instead of creating a profile:

| Variable | Value |
| --- | --- |
| `KRIBBLE_SERVER` | Address of the server, such as `https://kribble.example.com` |
| `KRIBBLE_TOKEN` | Access token |

## Synchronise a space

```sh
kribble pull handbook
kribble push handbook
```

`pull` downloads all pages and files of a space into a folder of the same name. Run it again to get the latest changes. `push` uploads your changes.

`handbook` is the name of the space as it appears in its address, `https://kribble.example.com/s/handbook`.

If someone else has changed the same page in the meantime, the changes are merged. If both changed the same lines or the same image, the command reports a conflict and leaves both versions unchanged. To resolve it, rename your file, run `pull` again and combine the two versions.

Deleting a local file doesn't delete the page on the server.

### Synchronise individual folders

In large spaces, you can download individual folders or pages. Use `list` to see what a space or folder contains, and `--only` to select what to download:

```sh
kribble list handbook
kribble list handbook guides
kribble pull handbook --only guides/api --only start.md
```

Images and other files that the selected pages use are included. To update the pages later, use the same options again. Without `--only`, the whole space is downloaded.

`kribble check` reports links to pages that you haven't downloaded as broken.

## Check pages

```sh
kribble check docs
```

This lists all errors and broken links in a folder, with line numbers. If there are any, the exit code isn't 0, so you can use the command in a CI pipeline.

## Install custom blocks

If your server has [custom blocks](custom-blocks.md), install them to use them on your computer and in your editor:

```sh
kribble blocks install
```

To install blocks without a profile, add the address of the server to the command. Restart your editor afterwards.

> [!WARNING]
> Blocks contain code that runs with your permissions. Only install blocks from servers that you trust. The command lists the blocks and asks for confirmation. Use `--yes` to skip the question in scripts.

Run the command again to update the blocks. They are stored in `.kribble/blocks` in your home directory. To remove a block, delete its folder. To use a different location, set the environment variable `KRIBBLE_BLOCKS`.

## Commands

| Command | Description |
| --- | --- |
| `kribble login <profile> <server>` | [Sign in to a server](#sign-in) |
| `kribble logout <profile>` | Delete a profile |
| `kribble profile` | [List or change profiles](#profiles) |
| `kribble list <space>` | [List folders and pages](#synchronise-individual-folders) |
| `kribble pull <space>` | [Download pages](#synchronise-a-space) |
| `kribble push` | [Upload changes](#synchronise-a-space) |
| `kribble check <folder>` | [Find errors and broken links](#check-pages) |
| `kribble export <page> <docx>` | [Create a Word document](word-export.md#export-from-the-command-line) |
| `kribble blocks install` | [Install custom blocks](#install-custom-blocks) |
| `kribble mcp install` | [Connect AI applications](ai-agents.md#connect-an-application) |
| `kribble mcp docs <address>` | [Give AI agents access to a published site](ai-agents.md#published-sites) |

For all options, run `kribble help`.
