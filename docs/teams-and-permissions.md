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
| **Administrator** | Creates teams and manages the members of every team, in **Organisation settings → Teams** in the profile menu. The role gives no additional access to pages |

## Set up teams

1. **Create the teams.** As an administrator, click the team name in the top left corner and select **New team**. A new server has one team, which you can rename.
2. **Invite people.** As a team owner, go to **Team settings → People**. An invitation link adds a new person to the team, can be used once and expires after a week. If you use [LDAP or Active Directory](ldap.md), groups can assign people to teams automatically.
3. **Create spaces.** Click **+** next to *Spaces*. By default, all team members can read and edit a new space.

To share pages with the whole company, create a team that everyone is a member of.

## Manage access to a space

In most cases, team membership is enough and spaces need no additional configuration. Change the settings of a space if you want to:

- **Give someone more access** than the rest of the team.
- **Invite a guest**, for example a customer. Guests are people from outside who only have access to this space. In **Space settings → People**, click **Invite by link** and select one of the guest roles. Invite colleagues as members of the team instead.
- **Hide the space from the team.** Only the people on the space's own list can then see it. This also applies to team owners.

## Move a space to another team

Open the settings of the space and select the new team. You have to be a member of both teams.

## Leave a team or remove someone

A person who is removed from a team loses access to all of its spaces. If they were the only one managing a space, it is transferred to the person who removed them.

To leave a team yourself, go to **Team settings → People** and click **Leave**. Spaces that only you manage are transferred to the team's owners. You can't leave while you are the only one managing a space that is hidden from the team, or if the team has no other owner to take over your spaces. In that case, let someone else manage the space first, or delete it.
