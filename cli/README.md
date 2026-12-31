# @kribble/cli

The command line for [Kribble](https://getkribble.com), a self-hosted wiki for teams. It synchronises pages with markdown files on your computer, checks them for errors, and connects AI applications to your server.

```sh
npm install -g @kribble/cli
```

Requires Node.js 22.22 or later. To install it without Node.js, see the [documentation](https://github.com/getkribble/kribble-web/blob/main/docs/command-line.md#installation).

## Usage

| Command | Description |
| --- | --- |
| `kribble login work https://kribble.example.com` | Sign in to a server |
| `kribble pull my-space` | Download the pages of a space |
| `kribble push my-space` | Upload your changes |
| `kribble mcp install` | Connect Claude and Codex to your server |
| `kribble check docs` | Find errors and broken links |

For all commands, see the [documentation](https://github.com/getkribble/kribble-web/blob/main/docs/command-line.md).

## Use in CI

Set the environment variables `KRIBBLE_SERVER` and `KRIBBLE_TOKEN` instead of signing in:

```sh
npx @kribble/cli pull my-space
```

## Licence

MIT
