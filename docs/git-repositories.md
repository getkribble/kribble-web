---
description: Synchronise a folder with the markdown files of a git repository
order: 1
---

# Git repositories

You can connect a folder in a space to a git repository. Changes that are pushed to the repository appear in Kribble, and every save in Kribble creates a commit.

```diagram
direction: right
Developer [person] -> Repository [cylinder]: push
Repository -> Folder in a space: webhook, then fetch
Person [person] -> Folder in a space: read, search, write
Folder in a space -> Repository: a commit for each save
```

Search, comments, version history and AI agents work the same way as for other pages. A space can contain several connected folders as well as regular ones.

## Connect a repository

Before you start, an administrator has to [allow the git host](git-hosts.md). You also need to be an owner of the space.

1. Go to **Space settings → Git** and click **Connect a repository**. The context menu of a folder has the same option.
2. Enter the connection details:

   | Field | Description |
   | --- | --- |
   | **Repository URL** | HTTPS address of the repository |
   | **Folder in the repository** | Folder that contains the pages, such as `docs`. Leave it empty to use the whole repository |
   | **Branch** | Leave it empty to use the default branch |
   | **Folder in this space** | The pages in this folder are moved to the trash and replaced with those from the repository. Leave it empty to use the whole space |

Every markdown file becomes a page. `README.md` becomes the page of its folder. Images and other files are included if a page links to them. Files that can't be imported are listed in the settings, with the reason.

To add existing pages to the repository, drag them into the connected folder.

## Commits

Kribble creates a commit shortly after each change, using the name and email address of the person who made it.

| Action | Commits |
| --- | --- |
| Saving a page, including new images | One |
| Moving, deleting or restoring a page | One |
| Moving a folder | One for all of its pages |
| Saving with an AI agent or the command line | One, on behalf of the owner of the [access token](command-line.md#sign-in). The name of the token is part of the commit message |

> [!TIP]
> To avoid running your CI pipeline for every change, exclude the folder with the pages. In GitHub Actions, use `paths-ignore`.

### Commit messages

By default, a commit message describes the change, for example *Update Setup guide*. To follow your own conventions, edit the template in **Space settings → Git → Edit**. The template `docs: {{change}}`, for example, produces *docs: update Setup guide*.

| Placeholder | Example |
| --- | --- |
| `{{Change}}` | Update Setup guide |
| `{{change}}` | update Setup guide |
| `{{Author}}` | Name of the person who saved the page |
| `{{Branch}}` | main |

A template can have several lines and must contain `{{Change}}` or `{{change}}`.

### Failed commits

If the repository can't be reached or rejects a commit, the page is still saved in Kribble. It is marked as *not in git yet* and has a dot in the sidebar, and the reason is shown when you hover over the label. The server retries every minute.

### Conflicts

If a page was changed in Kribble and in the repository, Kribble merges the changes. If both changed the same lines, the page is marked as *conflict with git*. Click the label to choose which version to keep. Other pages aren't affected.

## Branches

To work on a different branch, click the branch name at the top of a page and choose **Open another branch**. The sidebar and the search then show the content of that branch, and every save is committed to it.

Switching branches only affects you. To share a branch with others, send them a link to a page on it. To return to the main branch, click **Leave**.

Branches that haven't been opened for 30 days are closed in Kribble. They remain in the repository and can be opened again. Kribble doesn't close branches that have a published site or uncommitted pages.

### Protected branches

If the main branch only accepts pull requests, enable **Protected branch** in the connection settings. Its pages are then read-only in Kribble. To change a page:

1. Click **Edit on a branch**. Kribble creates a new branch.
2. Edit and save the page.
3. Click **Open a pull request** in the sidebar to continue on the git host.

To combine all saves into a single commit, use the squash option of your git host when you merge the pull request.

If pages are already marked as *not in git yet* because the branch is protected, restore their last committed version from the **History** before you enable the setting.

### Publish a site for a branch

Each branch can have its own [site](publishing-sites.md). You can use this to publish the documentation of several versions, for example `main` at `docs.example.com` and the branch `v1` at `docs.example.com/v1`.

Open the branch, then choose **Branch sites** in the menu of the space. Like other sites, a branch site is only updated when you click **Publish again**.

## Limitations

- A connected folder can contain up to 10,000 pages.
- Repositories have to be accessible over HTTPS. SSH isn't supported.
- Git LFS and submodules aren't supported.
- Pages have to be encoded in UTF-8.
- Comments are stored in Kribble only. Comments on a branch are deleted together with the branch.
- An image that is replaced with `kribble push` is committed the next time a page that uses it is saved.
