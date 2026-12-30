---
description: Publish a space or folder as a website, with your own design, navigation and landing page
order: 3
---

# Publishing sites

You can publish a space or a folder as a website, for example as the documentation of a product. Sites have a navigation, a search, and light and dark themes.

## Publish a site

You need to be an owner of the space.

1. Go to **Space settings → Sites** and click **Publish a site**.
2. Select the content to publish, and enter a title and an address.
3. Click **Publish**.

By default, the site is hosted on your Kribble server at `/sites/<address>/`. You can make it public or restrict it to people who have access to the space. If an administrator has configured other [publishing targets](publishing-targets.md), you can select one of them instead.

## Update a site

Changes to pages don't appear on the site automatically. If a page has changed since its site was last published, **Unpublished changes** is shown above the page. To update the site:

1. Click **Unpublished changes**, or choose **Sites** in the menu of the space.
2. Click **Publish again** next to the site.

Visitors see the previous version until the new one is ready. If a space has several sites, each one is updated separately and only counts the changes in its own folder.

## Design

Each site can have its own **icon**, which is shown next to the title and in the browser tab. Select a PNG, JPEG, WebP or SVG image in the settings of the site. Images are scaled to 256 × 256 pixels, except for SVG images. By default, the site uses the picture of the team, or of the organisation if the team has none.

You can customise the design further under **Appearance**:

| Setting | Description |
| --- | --- |
| **Colours** | Accent colour for links and buttons, and background colours for the light and dark theme. Combinations with insufficient contrast are rejected |
| **Headings** | Serif or sans-serif font |
| **Social links** | Icons in the top right corner, for example for GitHub or Discord |
| **Footer** | Text at the bottom of the page, for example a copyright notice |

## Landing page

By default, a site opens with the main page of the space or folder (`index.md` or `README.md`), or with its first page if there is none.

To show a separate landing page instead, enable **Landing page** in the settings of the site. It has a title, a text, an image, buttons and cards. A new landing page contains a card for each folder. Cards that link to a folder use its title and description.

If a site has several languages, only the main language has a landing page.

## Top navigation

Under **Top navigation**, you can add two types of entries:

- **Links** to an external website, such as `https://discord.gg/…`, or to an address on the site, such as `/guides/`.
- **Folders**, which become separate sections with their own sidebar. This is useful if a site covers several products.

Pages that aren't in one of these folders share a common sidebar. If a site has several languages, each language has the same sections.

## Page addresses

The address of a page is derived from its path, in lowercase and with hyphens instead of spaces. For example, `Player levels/Getting started.md` is published as `/player-levels/getting-started`.

The address changes when you rename or move a page.

## Search engines and AI tools

Every site includes:

- **Link previews** with the title, the description and an image, for chat applications and social media.
- **`sitemap.xml`** for search engines.
- **`llms.txt` and `llms-full.txt`** for AI tools, with a list of all pages and their full content.
- **A markdown version of each page**, available by adding `.md` to its address or by clicking **Copy page**.

Link previews and the sitemap require the public address of the site. For sites on your Kribble server, an administrator has to set `Address` in the [server settings](installation.md#set-the-public-address).

## Sites for branches

If a folder is connected to a git repository, you can publish a separate site for each branch, for example to keep the documentation of older versions online. See [Git repositories](git-repositories.md#publish-a-site-for-a-branch).

## Remove a site

Click **Unpublish** in the site settings. The site is also removed when you delete its space.
