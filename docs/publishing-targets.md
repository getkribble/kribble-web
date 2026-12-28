---
description: Publish sites to a web server, over SSH or to Cloudflare, and add site generators
order: 5
---

# Publishing targets

By default, [sites](publishing-sites.md) are hosted on the Kribble server. You can configure additional targets, which space owners can then select when they publish a site.

> [!WARNING]
> Sites on other targets are public, even if their space is private.

Add the targets to the [server configuration](installation.md#configuration). These settings apply to all types:

| Setting | Description |
| --- | --- |
| `Name` | Name that is displayed to space owners. Sites are linked to this name, so don't change it later |
| `Kind` | `Ssh`, `Cloudflare` or `Folder` |
| `Spaces` | Short names of the spaces that can use the target, or `*` for all spaces |
| `Address` | Public address of a site. `{site}` is replaced with the address that was entered for the site |

The server validates the targets at startup and doesn't start if a setting is invalid.

## SSH

Copies the files to a different server:

```json
"Targets": [{
  "Name": "docs server",
  "Kind": "Ssh",
  "Spaces": ["*"],
  "Address": "https://docs.example.com/{site}/",
  "Host": "docs.example.com",
  "User": "deploy",
  "KeyFile": "/keys/docs",
  "HostKey": "ssh-ed25519 AAAA…",
  "Folder": "/var/www/docs"
}]
```

`HostKey` is the public key of the server. To get it, run `ssh-keyscan -t ed25519 docs.example.com` and copy the part after the host name. Verify it on the server before you use it.

`Port` and `Passphrase` are optional.

## Cloudflare

Publishes each site as a Cloudflare Worker with static assets:

```json
"Targets": [{
  "Name": "cloudflare",
  "Kind": "Cloudflare",
  "Spaces": ["handbook", "plugins"],
  "Account": "…",
  "Token": "…",
  "Prefix": "docs-"
}]
```

The token needs the *Workers Scripts: Edit* permission.

Sites are available at `https://<prefix><site>.<subdomain>.workers.dev/`. To use your own domain, set `Address`, for example to `https://{site}.example.com/`, and add the domain to each Worker in the Cloudflare dashboard.

Cloudflare's free plan allows 100 Workers, each with up to 20,000 files of 25 MB.

## Folder

Copies the files to a directory on the same server, for example for a separate web server:

```json
"Targets": [{
  "Name": "intranet",
  "Kind": "Folder",
  "Spaces": ["*"],
  "Address": "https://intranet.example.com/{site}/",
  "Folder": "/var/www/docs"
}]
```

With Docker, mount the directory into the container.

## Configure the web server

For the SSH and folder targets, the web server has to serve addresses without the `.html` extension. For example, `/guides/first-steps` has to return `guides/first-steps.html`. In nginx:

```nginx
location / {
  try_files $uri $uri.html $uri/ =404;
}
```

## Deployed files

Kribble creates a separate directory for each site and only transfers files that have changed. The file `.published.json` lists all files that belong to the site. Kribble doesn't change or delete any others.

To prevent data loss, Kribble doesn't publish to a directory that already contains other files, or to a Worker that it didn't create.

When a site is unpublished or its space is deleted, its files are removed from the target. If this fails, the site stays in the list with an error message. If a target has been removed from the configuration, you can still delete its sites in Kribble, but have to remove the files from the target manually.

## Site generators

A site generator creates the website from the pages, including its navigation, search and design. Kribble includes a generator that is based on [VitePress](https://vitepress.dev). You can [add your own](../generators/README.md):

```json
"Generators": [
  { "Name": "VitePress", "Folder": "/opt/kribble/generators/vitepress" }
]
```

The first generator is the default. If there are several, space owners can select one for each site. Sites are linked to the name of the generator, so don't change it later. Without a generator, publishing is disabled.
