---
description: Install Kribble on a Linux server with the install script, manually or with Docker
order: 1
---

# Installation

Kribble runs on your own Linux server. You can install it in three ways:

- **[Install script](#install-script):** recommended for a dedicated Ubuntu server or virtual machine.
- **[Manual installation](#manual-installation):** for other distributions, or if your organisation has its own rules for users, directories and services.
- **[Docker](#docker):** for Docker, Podman and Kubernetes.

The script and the manual installation produce the same setup, so you can switch between them later.

## Requirements

| Component | Version |
| --- | --- |
| Operating system | Linux on x86-64 with glibc and systemd. Tested on Ubuntu 24.04 and 26.04 |
| ASP.NET Core Runtime | 10 |
| Node.js | 26 recommended, 22.22 or later supported |
| PostgreSQL | 16 or later, on the same or a different server |
| Git | Only required for [git repositories](https://github.com/getkribble/kribble-web/blob/main/docs/git-repositories.md) |

The server needs at least 1 GB of memory and 250 MB of disk space, plus space for uploaded files. The Docker image already contains .NET, Node.js and Git.

### Install .NET, Git and PostgreSQL

On Ubuntu:

```sh
sudo apt update
sudo apt install aspnetcore-runtime-10.0 git curl fontconfig postgresql
```

If you use a database on a different server, leave out `postgresql`.

### Install Node.js

Download Node.js from [nodejs.org](https://nodejs.org/en/download) and install it in `/usr/local`:

```sh
sudo apt install libatomic1 xz-utils
curl -fsSLO https://nodejs.org/dist/v26.15.1/node-v26.15.1-linux-x64.tar.xz
curl -fsSL https://nodejs.org/dist/v26.15.1/SHASUMS256.txt | sha256sum --check --ignore-missing
sudo tar -xJf node-v26.15.1-linux-x64.tar.xz -C /usr/local --strip-components=1
node --version
```

> [!NOTE]
> Version managers such as nvm and fnm install Node.js for a single user. The Kribble service can't use these installations.

## Install script

Download `kribble-<version>-linux-x64.tar.gz` from the [releases page](https://github.com/getkribble/kribble-web/releases) and run the script:

```sh
tar -xzf kribble-*-linux-x64.tar.gz
cd kribble-*-linux-x64
sudo ./install.sh
```

The script checks the requirements before it changes anything. It then creates the user, the directories, the database and the service.

To use an existing database, pass a connection string:

```sh
sudo ./install.sh --database "Host=db.example.com;Database=kribble;Username=kribble;Password=…"
```

Continue with [Configure HTTPS](#configure-https).

## Manual installation

Kribble uses these directories:

| Directory | Content |
| --- | --- |
| `/opt/kribble` | Program files. Replaced by updates. The service only needs write access to `generators/vitepress/work` |
| `/etc/kribble` | Configuration |
| `/var/lib/kribble` | Uploaded files, published sites and copies of git repositories. The service needs write access |

### 1. Create the user and directories

```sh
sudo useradd --system --user-group --home-dir /var/lib/kribble --shell /usr/sbin/nologin kribble
sudo install -d -o kribble -g kribble -m 750 /var/lib/kribble
sudo install -d /opt/kribble /etc/kribble
```

### 2. Extract the archive

Download `kribble-<version>-linux-x64.tar.gz` from the [releases page](https://github.com/getkribble/kribble-web/releases) and extract it:

```sh
sudo tar -xzf kribble-*-linux-x64.tar.gz -C /opt/kribble --strip-components=1 --no-same-owner
sudo install -d -o kribble -g kribble /opt/kribble/generators/vitepress/work
```

### 3. Create the database

If PostgreSQL runs on the same server, the service can sign in without a password:

```sh
sudo -u postgres createuser kribble
sudo -u postgres createdb --owner=kribble --encoding=UTF8 --template=template0 kribble
```

If the database is on a different server, run these statements there:

```sql
create role kribble login password '…';
create database kribble owner kribble encoding 'UTF8' template template0;
\connect kribble
create extension if not exists pg_trgm;
create extension if not exists unaccent;
```

Kribble creates and updates its tables automatically when it starts. The `kribble` role therefore has to own the database.

### 4. Configure the server

Copy the configuration file and restrict access to it, because it can contain passwords:

```sh
sudo install -o root -g kribble -m 640 /opt/kribble/appsettings.json /etc/kribble/appsettings.json
sudo ln -s /etc/kribble/appsettings.json /opt/kribble/server/appsettings.Production.json
```

If the database is on a different server, change `Database` in `/etc/kribble/appsettings.json`:

```json
"Database": "Host=db.example.com;Database=kribble;Username=kribble;Password=…;SSL Mode=VerifyFull"
```

### 5. Start the service

```sh
sudo cp /opt/kribble/kribble.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now kribble
curl --silent --retry 10 --retry-connrefused http://127.0.0.1:5080/health
```

The last command prints `ok` when the server is running. If it doesn't, check the log with `sudo journalctl -u kribble`.

To customise the service, use `sudo systemctl edit kribble`. These changes are kept during updates.

### Use different directories

To install Kribble in a different location, change the paths in `kribble.service` and add them to the configuration:

```json
{
  "Data": "/srv/kribble/data",
  "Engine": "/srv/kribble/program/engine/bin/engine.mjs",
  "Generators": [{ "Name": "VitePress", "Folder": "/srv/kribble/program/generators/vitepress" }]
}
```

The install script doesn't support custom directories. You have to install updates manually.

## Docker

The image requires a PostgreSQL database and a volume for files. This Compose file starts both:

```yaml
services:
  kribble:
    image: ghcr.io/getkribble/kribble:latest
    restart: unless-stopped
    ports: ['127.0.0.1:5080:8080']
    environment:
      Database: Host=database;Database=kribble;Username=kribble;Password=${DATABASE_PASSWORD}
      Address: https://kribble.example.com
    volumes: [files:/data]
    depends_on:
      database: { condition: service_healthy }

  database:
    image: postgres:18-alpine
    restart: unless-stopped
    environment:
      POSTGRES_DB: kribble
      POSTGRES_USER: kribble
      POSTGRES_PASSWORD: ${DATABASE_PASSWORD}
    volumes: [database:/var/lib/postgresql]
    healthcheck:
      test: pg_isready -h 127.0.0.1 -U kribble
      interval: 2s
      retries: 30

volumes:
  files:
  database:
```

Each version also has its own tag, for example `ghcr.io/getkribble/kribble:0.3.0`. The image runs on x86-64 processors.

To build the image yourself, see the [README](https://github.com/getkribble/kribble-web#build-from-source).

### Kubernetes

- Use a single replica with the `Recreate` strategy.
- Mount a persistent volume at `/data` and set `fsGroup: 1654`, the user ID of the container.
- Use `/health` on port 8080 for liveness and readiness probes.
- Store the `Database` setting in a secret and pass it as an environment variable. See [Configuration](#configuration).

## Configure HTTPS

By default, Kribble listens on `127.0.0.1:5080`. Use a reverse proxy to make it available over HTTPS.

> [!IMPORTANT]
> Use HTTPS on internal networks as well. Without it, browsers don't allow the app to be installed, and it runs 10 to 30 times slower on iPhones.

### Caddy

Caddy obtains a certificate from Let's Encrypt automatically. Add this to `/etc/caddy/Caddyfile`:

```
kribble.example.com {
	reverse_proxy 127.0.0.1:5080
}
```

To use your own certificate, add `tls /etc/ssl/kribble.crt /etc/ssl/kribble.key`.

### nginx

Create `/etc/nginx/sites-available/kribble` and link it in `sites-enabled`:

```nginx
server {
    listen 443 ssl;
    server_name kribble.example.com;
    ssl_certificate /etc/ssl/kribble.crt;
    ssl_certificate_key /etc/ssl/kribble.key;

    # The largest file that can be uploaded.
    client_max_body_size 100m;

    location / {
        proxy_pass http://127.0.0.1:5080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;

        # Without these, the changes of others only show after a reload.
        proxy_buffering off;
        proxy_read_timeout 1h;
    }
}
```

### Set the public address

Add the address to `/etc/kribble/appsettings.json`, then restart the service with `sudo systemctl restart kribble`:

```json
"Address": "https://kribble.example.com",
```

### Use a reverse proxy on a different server

To accept connections from other servers, change the address that Kribble listens on:

```json
"Urls": "http://0.0.0.0:5080",
```

Configure your firewall so that only the reverse proxy can access port 5080.

Kribble uses the client address that the proxy forwards for its log and to limit sign-in attempts. By default, it trusts proxies in private networks. To trust only specific ones, or a proxy with a public address, set:

```json
"Proxies": ["10.0.0.5/32"],
```

## Create the administrator account

Open the address of your server and create an account. **The first account becomes the administrator**, so do this directly after the installation. All other users need an invitation or an account in your [LDAP directory](https://github.com/getkribble/kribble-web/blob/main/docs/ldap.md).

## Configuration

The configuration file is `/etc/kribble/appsettings.json`. After a change, restart the service. You can also set environment variables, with two underscores for nested settings, such as `GitHosts__0__Token`.

All available settings are documented in [appsettings.example.json](https://github.com/getkribble/kribble-web/blob/main/server/Server/appsettings.example.json), which is also installed in `/opt/kribble/server`.

## Network connections

Kribble works without internet access. Depending on the features you use, your firewall has to allow these connections:

| Source | Destination | Purpose |
| --- | --- | --- |
| Reverse proxy | Kribble, port 5080 | Web access |
| Kribble | PostgreSQL, port 5432 | Database |
| Kribble | LDAP server, port 636 or 389 | [Sign-in with LDAP](https://github.com/getkribble/kribble-web/blob/main/docs/ldap.md) |
| Kribble | Git host, port 443 | [Git repositories](https://github.com/getkribble/kribble-web/blob/main/docs/git-repositories.md) |
| Git host | Kribble, port 443 | Webhooks for git repositories |
| Kribble | Web server, port 22 | [Publishing over SSH](https://github.com/getkribble/kribble-web/blob/main/docs/publishing-targets.md#ssh) |
| Kribble | `api.cloudflare.com`, port 443 | [Publishing to Cloudflare](https://github.com/getkribble/kribble-web/blob/main/docs/publishing-targets.md#cloudflare) |

## Maintenance

| Task | Command |
| --- | --- |
| Show the log | `sudo journalctl -u kribble` |
| Show the audit log for accounts, permissions and sites | `sudo journalctl -u kribble \| grep -A1 AuditLog` |
| Reset a password | `cd /opt/kribble/server && sudo -u kribble dotnet Server.dll set-password ann@example.com` |
| Make an account an administrator | `cd /opt/kribble/server && sudo -u kribble dotnet Server.dll add-administrator ann@example.com` |

For updates, backups and moving to a different server, see [Updates and backups](https://github.com/getkribble/kribble-web/blob/main/docs/updates-and-backups.md).

## Uninstall

> [!CAUTION]
> These commands delete all pages and files.

```sh
sudo systemctl disable --now kribble
sudo rm -r /etc/systemd/system/kribble.service /opt/kribble /etc/kribble /var/lib/kribble
sudo -u postgres dropdb kribble
sudo -u postgres dropuser kribble
sudo userdel kribble
```

Backups in `/var/backups/kribble` aren't deleted.
