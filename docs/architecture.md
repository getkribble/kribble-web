# Architecture

This page gives an overview of how Kribble is built, for contributors.

```diagram
direction: right
Browser [person] -> Web app
Agent [person] -> Server: MCP
Command line -> Server: pull, push
Web app -> Server: JSON and live events
Web app -> Engine: draws pages
Server -> Postgres [cylinder]
Server -> Files [cylinder]
Server -> Engine: reads pages
Server -> Site generator: builds sites
```

| Folder | Description | Technology |
| --- | --- | --- |
| `server/` | Stores pages and files, and decides who may do what | C#, .NET 10 |
| `web/` | Reading and writing in the browser | TypeScript, Vue |
| `cli/` | The command line program, which contains the engine | TypeScript |
| `generators/` | Turn pages into websites | TypeScript, Vue |
| `installer/` | Packs the archive for Linux servers, with its script | JavaScript, Bash |

## Principles

1. **Only the engine knows what a page means.** All other parts use it, so a page looks the same everywhere.
2. **The markdown text is the page.** The server stores it unchanged. Only links are updated when a page moves.
3. **Only the server checks permissions.** This happens in `SpaceAccess.RequireRoleAsync`, and for visitors with a share link in `ShareLinkService`. `RoleOfUser` in `SpaceRepository` combines [teams](teams-and-permissions.md) and roles.
4. **Every save specifies the version it is based on.** If there is a newer one, the server rejects it, and the client merges the changes and tries again.
5. **The product name is only defined in `product.json`.**

## Terminology

| Term | Meaning |
| --- | --- |
| **Page** | The text and its rendered form. Used in the engine and the web app |
| **Note** | The database record of a page, with its path, version and history. Used on the server |
| **Folder page** | The `index.md` of a folder, or its `README.md` if there is none. The page of a space is the one in its root |

## Packages

The arrows show dependencies:

```diagram
direction: right
Kribble [folder] -> kribble-engine [folder]
Kribble -> kribble-blocks [folder]
kribble-blocks -> kribble-engine
kribble-blocks -> kribble-diagrams [folder]
```

| Repository | Responsible for | Independent of |
| --- | --- | --- |
| This one | Users, teams, spaces, git, publishing targets | The syntax of pages |
| [`kribble-engine`](https://github.com/getkribble/kribble-engine) | Pages: HTML, Word documents, sites, a language server | Accounts, servers and specific blocks |
| [`kribble-blocks`](https://github.com/getkribble/kribble-blocks) | Tabs, steps, cards and all other blocks | The rest of a page |
| [`kribble-diagrams`](https://github.com/getkribble/kribble-diagrams) | Converting diagrams and charts to SVG | Pages |

Applications register the blocks at startup: see `cli/src/blocks.ts`, `web/src/engine.ts` and `web/src/page-ui.ts`.

The packages are installed from npm. `cli/`, `web/` and `generators/vitepress/` each have them in their `package.json`.

### Use of the engine

| Environment | Integration |
| --- | --- |
| Web app | As a module in the browser |
| Server | As a Node process (`kribble serve`) that answers one JSON message per line. `EngineProcess.cs` and `cli/src/serve.ts` are the two sides, so change them together |
| Editors | As a language server (`kribble lsp`) |
| VS Code's Markdown preview | As a module in the extension (`cli/src/vscode-preview`) |

`node build.mjs engine` writes the command line program, with the engine in it, to `dist/engine`. The server uses this folder, and it is also the npm package `@kribble/cli`. `sharp`, which makes PNGs, isn't in the files in `bin` because it depends on the platform.

### Custom blocks

The server doesn't run [custom blocks](custom-blocks.md) itself. `AddedBlocks.cs` makes them available to other parts:

| Destination | Method |
| --- | --- |
| The engine | The environment variable `KRIBBLE_BLOCKS` contains the path of the folder |
| Browsers | `/api/me` lists the files. `web/src/added-blocks.ts` loads them before the app shows |
| Other computers | `kribble blocks install` copies them to `.kribble/blocks`, from the list of `BlocksController.cs` |
| Sites | The files are part of the site's content |

## Web app

Each folder in `web/src/` contains a part of the user interface, with its views, actions and state:

| Folder | Content |
| --- | --- |
| `space/` | The open space: its pages, rights, settings and trash |
| `page/` | The open page, with drafts, comments and history |
| `editor/` | The [editor](#editor) |
| `layout/` | The bar at the top, and the sidebar |
| `home/`, `search/`, `git/`, `sites/`, `teams/`, `account/` | The views of these names |
| `ui/` | Shared parts that know nothing about pages: dialogs, menus, messages, colours |

| Topic | Location |
| --- | --- |
| Requests to the server | `api.ts` |
| Imports from the engine | `engine.ts` |
| Routes | `router.ts`, and `getPathOfAddress` in `space/space.ts` for pages |
| Menu items | `page/page-menu.ts`, `space/space-menu.ts` |
| Actions such as moving a page | `page/page-actions.ts`, `git/git-actions.ts` |
| The text of a page until it is saved | `page/draft.ts` |
| Colours and fonts | `ui/colours.css` |
| Basics of HTML elements, such as the base size | `ui/elements.css` |
| Shared components: buttons, fields, menus | `ui/app.css` |
| Styles of pages | `page.css` in the engine, also for sites |

An action is a plain function that gets the open space. It doesn't catch errors: `main.ts` shows them.

### Editor

The editor is based on CodeMirror and edits the markdown text directly. It displays each part of a page in one of two ways:

1. As styled text, based on the information from the engine.
2. As HTML from the engine, until the cursor is placed in it.

| File in `editor/` | Purpose |
| --- | --- |
| `page-state.ts` | Gets the structure of the text from the engine |
| `decorations.ts` | Styles those parts, and hides markup away from the cursor |
| `widgets.ts` | Shows HTML in place of text |
| `line-breaks.ts` | Handles *Enter* |
| `steady-cursor.ts` | Keeps the text still while the cursor moves |
| `pasting.ts`, `html-to-markdown.ts`, `uploads.ts` | Pasting and dropping |

Guidelines for changes:

- **No controls for a single kind of block.** Tabs, steps and cards are edited as text. If a block is hard to write, improve how its text looks first. The one exception is full screen, which works for every drawing.
- **No menu for blocks, and no brackets that close themselves.** Errors are listed below the editor, with the correct syntax.
- **The layout stays the same when the editor opens.** The spacing in `editor.css` has to match `page.css`. A test in `app.spec.ts` compares them.
- **Typing has to be fast.** Only the structure of the text and the colours of visible code are updated on every keystroke. The outline and the errors are updated after a pause (`ui/typing-pause.ts`).
- **A paragraph on several lines shows as one.** *Enter* starts a new paragraph, and *Shift+Enter* a new line.
- **Tables stay tables while a column is typed.** The rows don't match for a moment then, so the engine still reports a table, and the page says what is missing.

`web/patches/` fixes a bug in CodeMirror 6.44.4 that loses words typed right before a table or a drawing. Remove it when a newer version has the fix.

### Saving

- A page is saved with *Save* or `Ctrl+S`. Until then, the text is in the browser's localStorage.
- **New pages** are only in the browser until the first save (`page/unsaved-drafts.ts`). They get their file name from the first heading, and keep it when the heading changes.
- **Changes by others** to other lines are merged into the text when they are saved. For the same lines, the user chooses when saving.
- **While a file uploads,** its place is marked in the editor but not in the text, so a half-finished link can't be saved.

### Reading

- `page/page-html.ts` shows the engine's HTML, and colours code when its language has loaded. It leaves the rest of the DOM unchanged, which keeps the selection and open blocks.
- The HTML has line numbers (`data-line`). `page/page-place.ts` uses them to open the editor at the clicked line.
- Dragging in the sidebar writes an `order` into the page, and into its neighbours only when there is no number left in between.

## Sites

```diagram
direction: right
Pages [folder] -> Engine
Engine -> Content [folder]: HTML, menus, files
Content -> Generator
Generator -> Website
Website -> Target: this server, SSH, Cloudflare
```

| Step | Implementation | Customisation |
| --- | --- | --- |
| Pages to content | `kribble site prepare`, in the engine | Same for all generators, see [Site content format](https://github.com/getkribble/kribble-engine/blob/main/docs/site-content.md) |
| Content to website | A generator, started by `SiteGenerator.cs` | [Add a generator](../generators/README.md) |
| Publishing the website | An `ISiteTarget` | Add a class |

- **The server doesn't depend on VitePress.** `TinyGenerator` in the tests checks that.
- **Pages can't run code.** The VitePress generator marks texts so that Vue doesn't compile them. The server also ignores a site's own theme (`_site/`).
- The server writes the `site.json` from the form, and adds the address of the site and the dates of its pages.
- If the page of a folder contains only a title, its address on the site redirects to the first page in the folder.

| File in `generators/vitepress/` | Purpose |
| --- | --- |
| `build.mjs` | Converts the content to the input of VitePress |
| `.vitepress/menus.ts` | Converts the menus |
| `.vitepress/theme/` | Layout and design |
| `.vitepress/search.ts` | Adds the location of each search result |

## Word documents

1. `print.ts` in the engine turns a page into the parts that a printed document has: headings, text, lists, tables, boxes and pictures.
2. `docx/` writes those into a template. It doesn't depend on the blocks.

## Editor extensions

The extensions are in [`kribble-ide-extensions`](https://github.com/getkribble/kribble-ide-extensions). Each contains `dist/engine` and starts it as a language server. `cli/` adds the blocks and the styles of the live page.
