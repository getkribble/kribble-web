---
description: Paste formatted content, import markdown files and zip archives, and export pages
order: 4
---

# Import and export

## Paste content

You can paste content from other applications directly into the editor:

| Source | Result |
| --- | --- |
| Word, Excel, Google Docs, websites | Converted to markdown. Headings, lists, tables, links, bold, italic and code are kept, colours and fonts are removed |
| Markdown | Inserted unchanged |
| Images and other files | Uploaded and inserted. You can also drop files on the page |
| A web address, with text selected | The selected text becomes a link |

To paste without formatting, press `Ctrl+Shift+V`.

> [!NOTE]
> Word doesn't include images when you copy text. Copy and paste them separately.

## Import files

To import a markdown file or a zip archive, for example the docs folder of a git repository, choose **Import .md or .zip** in the **···** menu.

An import never overwrites existing pages. If a page with the same name exists, the new one gets a number. If a zip archive conflicts with existing content, all of it is placed in a folder named *Imported*, so that the links between its pages keep working.

During the import, Kribble makes these changes:

- A page without a title gets one from its `title` setting or its file name.
- `README.md` files become `index.md`, the page of their folder.
- Images and files are moved to an `_assets` folder next to the page. Files that no page uses are skipped.
- Characters that aren't allowed in file names on all systems, such as `?` and `#`, are removed from names.
- Links are updated accordingly.

Custom syntax of other tools isn't converted.

To synchronise files regularly, use `pull` and `push` on the [command line](command-line.md), or connect a [git repository](git-repositories.md).

## Export pages

The export options are in the **···** menu in the top right corner, and in the context menu of the sidebar.

| Content | Menu item | Format |
| --- | --- | --- |
| Page | **Download as markdown** | `.md` file |
| Page | **Export to Word** | [Word document](word-export.md) |
| Folder or space | **Download as .zip** | Archive of markdown files and attachments, which can be imported again |
