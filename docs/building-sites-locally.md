---
description: Build a website from a folder of markdown files without a Kribble server
---

# Building sites locally

You can build a [site](publishing-sites.md) from a folder of markdown files on your computer or in a CI pipeline, without a Kribble server.

## Build a site

You need the [command line](command-line.md) and the site generator, which is part of the [kribble-web](https://github.com/getkribble/kribble-web#build-from-source) repository. After you have built the repository, run:

```sh
kribble site prepare docs content
node generators/vitepress/build.mjs content website
```

The first command converts the pages in `docs` to HTML and writes the result to `content`. The second one creates the website in `website`.

## Configuration

Add a `site.json` file to the folder with the pages to configure the site. All fields are optional. They correspond to the settings in the web app.

```json site.json
{
  "title": "Game plugins",
  "logo": "_assets/logo.svg",
  "colour": "#d97706",
  "background": "#fffdf9",
  "darkBackground": "#1a1c22",
  "headingFont": "sans",
  "socialLinks": ["https://github.com/…"],
  "footer": "© Example",
  "nav": [
    { "folder": "quests" },
    { "folder": "player-levels", "text": "Levels" },
    { "text": "Discord", "link": "https://discord.gg/…" }
  ],
  "landing": {
    "title": "Game plugins",
    "text": "Get them at [Modrinth](https://modrinth.com).",
    "picture": "_assets/banner.png",
    "buttons": [{ "folder": "quests", "text": "Start" }],
    "cards": [
      { "folder": "quests", "picture": "_assets/quests.png" },
      { "text": "Discord", "link": "https://discord.gg/…", "description": "Ask us anything" }
    ]
  }
}
```

## Custom themes

To customise the site beyond these settings, add a `_site` folder with a VitePress theme. It can contain `theme.ts`, `config.ts` and CSS files.

Themes contain code, so they are only used in local builds. Kribble servers ignore the `_site` folder.
