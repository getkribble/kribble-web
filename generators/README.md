# Site generators

A site generator creates a website from the pages of a space or folder, including its navigation, search and design. Kribble includes a generator that is based on VitePress, in the folder [`vitepress`](vitepress). You can add your own, and space owners can [select one for each site](../docs/publishing-targets.md#site-generators).

## Create a generator

1. Create a folder with a file named `build.mjs`.
2. Read the content and create the website. The input is described in [Site content format](https://github.com/getkribble/kribble-engine/blob/main/docs/site-content.md).
3. Add the folder to `Generators` in the server configuration.

For a minimal example, see [`TinyGenerator`](../server/Server.Tests/TinyGenerator/build.mjs), which has about 40 lines.

## Requirements for build.mjs

The server runs the generator with two arguments:

```sh
node build.mjs <content folder> <target folder>
```

- **Output:** Write the complete website to the target folder. The folder doesn't exist before.
- **Log:** Space owners can see the console output of the generator next to their site.
- **Errors:** If the build fails, exit with a code other than 0.
- **Time limit:** A build is cancelled after ten minutes.
- **Temporary files:** Several builds can run at the same time, so use a separate folder for each.
- **Error page:** Create a `404.html` for pages that don't exist. Otherwise, the browser displays its own error page.
- **Caching:** Browsers cache files in `assets/` permanently. Include a hash in their names.

The server doesn't pass custom themes (`custom/`) to the generator, because they contain code.
