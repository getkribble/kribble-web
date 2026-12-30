---
description: Create your first space and page, and learn how editing, search and version history work
order: 1
---

# Getting started

This guide covers the basics of Kribble: creating a page, editing it, finding it again and restoring an older version.

If you don't have a server yet, see [Installation](installation.md).

## Create a page

Pages are organised in spaces. A space holds the pages of one topic, for example a project or a department, and can contain folders.

1. Click **+** next to *Spaces* in the sidebar and enter a name for the space.
2. Click **+** next to the new space. An empty page opens in the editor.
3. Enter the title after the `#`, and the content below it.
4. Click **Save**.

## Edit a page

Double-click the text you want to change. The page switches to the editor with the cursor at that position. You can also click **Edit** or press `E`.

Pages are written in markdown. The editor shows formatting as you type and hides the markup on all lines except the current one. To add an image or a file, paste it or drop it on the page.

| Shortcut | Action |
| --- | --- |
| `E` | Edit the page |
| `Ctrl S` | Save and continue editing |
| `Ctrl B` | Bold |
| `Ctrl I` | Italic |
| `Ctrl E` | Code |
| `Esc` | Close the editor. Kribble asks before it discards unsaved changes |

On macOS, use `⌘` instead of `Ctrl`.

For the full syntax, see [Markdown syntax](https://github.com/getkribble/kribble-engine/blob/main/docs/language.md) and [Blocks](https://github.com/getkribble/kribble-blocks/blob/main/docs/blocks.md).

## Search

Press `Ctrl K` and enter part of a title or some text. The search covers every space of the current team that you have access to.

To search in one space or folder, enter `in:` and choose a space from the list. Enter a slash after its name to choose one of its folders, for example `in:Handbook/Onboarding`.

## Organise pages

Drag pages and folders in the sidebar to reorder or move them. Links to a moved page are updated automatically.

Right-click a page, folder or space for more actions, such as **Move or rename**.

## Restore an older version

Kribble keeps a version for every save. To see them, open a page and click **History** in the top right corner. Select a version to view its changes, and click **Restore** to make it the current one.

## Comment on a page

Select some text to quote it in a comment. Others can reply to the comment or mark it as done.

## Use Kribble on a phone

Kribble runs in the browser on phones and tablets. To add it to your home screen, open your server's address and choose **Add to Home Screen** in the browser menu.

To open the sidebar, swipe right anywhere on the page. Swipe left to close it.
