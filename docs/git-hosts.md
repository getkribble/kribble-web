---
description: Allow teams to connect git repositories, and set up webhooks
order: 4
---

# Git hosts

Before space owners can [connect a git repository](git-repositories.md), you have to allow the git host in the [server configuration](installation.md#configuration). Git has to be installed on the server. The Docker image already contains it.

## Allow a git host

One entry can cover all repositories of an organisation:

```json
"GitHosts": [{
  "Address": "https://github.com/our-company",
  "Token": "…",
  "WebhookSecret": "a long random text",
  "Teams": ["backend"]
}]
```

| Setting | Description |
| --- | --- |
| `Address` | Address prefix of the allowed repositories. The server doesn't connect to any others |
| `Token` | Access token of the git host, with read and write access to repository contents |
| `WebhookSecret` | Secret for the [webhook](#add-a-webhook) |
| `Teams` | Short names of the [teams](teams-and-permissions.md) that can use these repositories, or `*` for all teams |

> [!WARNING]
> Space owners of these teams can connect every repository that the token has access to. Use a token that is limited to the repositories the teams are allowed to read.

The token is only stored in the configuration file. It isn't saved in the database or displayed in the web app.

## Add a webhook

With a webhook, changes in a repository appear in Kribble within seconds. Without one, the server checks for changes once an hour. Space owners can also click **Fetch now**.

Create the webhook in the settings of your organisation:

- **GitHub:** Settings → Webhooks → Add webhook
- **Gitea:** Settings → Webhooks → Add Webhook → Gitea

| Field | Value |
| --- | --- |
| Address | `https://kribble.example.com/api/git/webhook`. You can copy it from the git settings of a space |
| Content type | `application/json` |
| Secret | Value of `WebhookSecret` |
| Events | Push events only |

The git settings of a space show when the last webhook was received.

### Gitea doesn't send the webhook

By default, Gitea doesn't send webhooks to addresses in private networks. Add the IP address of your Kribble server to Gitea's `app.ini` and restart Gitea. Recent versions don't accept a host name here.

```ini
[webhook]
ALLOWED_HOST_LIST = 192.168.1.20/32
```

### The webhook arrives, but nothing changes

Gitea's webhooks contain the address from `ROOT_URL` in its `app.ini`. The repository has to be connected with the same address. Webhooks for other addresses are ignored.

## Disk space

The server keeps a copy of the pages and the latest commits of each connected repository, not its complete history.
