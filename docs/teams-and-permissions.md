---
description: How teams, spaces and roles control access to pages
order: 2
---

# Teams and permissions

Access in Kribble is based on teams and spaces. A team has members and any number of spaces, and each space belongs to one team. Only members and guests can see a team.

```diagram
direction: right
Backend [folder]:
  Services [document]
  Runbooks [document]
Sales [folder]:
  Offers [document]
Anna [person] -> Backend: member
Bela [person] -> Sales: owner
Bela -> Runbooks: guest
```

The sidebar, home page and search show one team at a time. To switch teams, click the team name in the top left corner.

A team can have its own picture, which is shown in the top left corner instead of the organisation's. Team owners can add it under **Team settings → General**. To open the team settings, click the team name in the top left corner.

## Roles

| Role | Permissions |
| --- | --- |
| **Team member** | Has the access that each space grants to the team. Can create spaces |
| **Team owner** | Manages the team's name, picture, members, [Word templates](word-export.md) and all spaces that are visible to the team |
| **Space guest** | Has access to a single space, with the role that was assigned there. With the *manage* role, a guest can also add people to the space |
| **Administrator** | Creates teams and manages the members of every team, in **Organisation settings → Teams** in the profile menu. The role gives no additional access to pages. A server can have [several administrators](#manage-administrators) |

## Set up teams

1. **Create the teams.** As an administrator, click the team name in the top left corner and select **New team**. A new server has one team, which you can rename.
2. **Invite people.** As a team owner, go to **Team settings → People**. An invitation link adds a new person to the team, can be used once and expires after a week. If you use [LDAP or Active Directory](ldap.md), groups can assign people to teams automatically.
3. **Create spaces.** Click **+** next to *Spaces*. By default, all team members can read and edit a new space.

To share pages with the whole company, create a team that everyone is a member of.

## Manage administrators

The first account on a server is an administrator. To add more, open the profile menu and go to **Organisation settings → Administrators**. The person needs an account.

Administrators can remove each other, but one always has to remain. If no administrator can sign in anymore, [add one on the server](installation.md#maintenance).

## Manage access to a space

In most cases, team membership is enough and spaces need no additional configuration. Change the settings of a space if you want to:

- **Give someone more access** than the rest of the team.
- **Invite a guest**, for example a customer. Guests are people from outside who only have access to this space. In **Space settings → People**, click **Invite by link** and select one of the guest roles. Invite colleagues as members of the team instead.
- **Hide the space from the team.** Only the people on the space's own list can then see it. This also applies to team owners.

## Share links

A share link shows a page, a folder or a whole space to anyone who has the link, without an account. Visitors can only read. They always see the latest saved version, but no comments, history or names of authors.

1. Right-click the page, folder or space and select **Share with a link**.
2. Select when the link expires, or **Never**.
3. Click **Create link**. The link is copied to your clipboard.

The same dialog lists the existing links, including those of folders around the page and of pages in the folder. You can copy a link again, or remove it so that it stops working. The dialog of a space lists all of its links.

Everyone who can edit a space can create and remove its links. Keep the following in mind:

- A link to a folder or space also shows pages that are added later.
- Visitors can open the pages under the shared path and the files that these pages use. The names of the folders around it are hidden. If a page links to other pages, visitors can see the address of the link, but can't open it.
- A link follows its page or folder when it is moved or renamed, and is removed when it is deleted.
- A link doesn't work while the person who created it can't edit the space, for example after leaving the team.

Share links are for giving someone access to a few pages. To publish documentation for the public, use a [site](publishing-sites.md).

## Personal spaces

Every team member can also have personal spaces, for private notes and drafts. Click the team name in the top left corner and select **Personal**. The first time, Kribble creates a space called *Notes*, and you can add more.

Personal spaces can't have members, guests, sites or git repositories. Unless you create a share link, other users can't open them or find them in the search. This also applies to administrators. As with all pages, people with access to the server's database or backups can read the content.

[Access tokens](ai-agents.md) that you create for agents and programs also have access to your personal spaces.

To share a personal space with a team, open its settings and select the team. A space can't be moved back from a team to your personal spaces.

## Move a space to another team

Open the settings of the space and select the new team. You have to be a member of both teams.

## Leave a team or remove someone

A person who is removed from a team loses access to all of its spaces. If they were the only one managing a space, it is transferred to the person who removed them.

To leave a team yourself, go to **Team settings → People** and click **Leave**. Spaces that only you manage are transferred to the team's owners. You can't leave while you are the only one managing a space that is hidden from the team, or if the team has no other owner to take over your spaces. In that case, let someone else manage the space first, or delete it.
