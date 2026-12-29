---
description: Update Kribble, create backups, restore them, and move to a different server
order: 2
---

# Updates and backups

## Update with the install script

Download the new version from the [releases page](https://github.com/getkribble/kribble-web/releases), extract it and run its install script. Replace `<version>` with the number of the new version:

```sh
tar -xzf kribble-<version>-linux-x64.tar.gz
cd kribble-<version>-linux-x64
sudo ./install.sh
```

If the database is on the same server, the script creates a backup in `/var/backups/kribble` first and keeps the last five. If the new version doesn't start, the script restores the previous version and its database.

A database on a different server isn't backed up or restored by the script. [Back it up](#create-a-backup) before the update.

## Update manually

[Create a backup](#create-a-backup), then replace the program files:

```sh
sudo systemctl stop kribble
sudo mv /opt/kribble /opt/kribble.previous
sudo install -d /opt/kribble
sudo tar -xzf kribble-<version>-linux-x64.tar.gz -C /opt/kribble --strip-components=1 --no-same-owner
sudo install -d -o kribble -g kribble /opt/kribble/generators/vitepress/work
sudo ln -s /etc/kribble/appsettings.json /opt/kribble/server/appsettings.Production.json
sudo cp /opt/kribble/kribble.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl start kribble
curl --silent --retry 10 --retry-connrefused http://127.0.0.1:5080/health
```

When the new version works, delete `/opt/kribble.previous`.

## Update with Docker

Back up the database and the volume, then download the new image and restart the container:

```sh
docker compose pull kribble
docker compose up -d
```

## Return to the previous version

A new version can change the database, so you have to restore the backup together with the previous program files. Follow these steps as well if an update with the script was interrupted, for example by a power failure.

1. Restore the program files:

   ```sh
   sudo systemctl stop kribble
   sudo rm -r /opt/kribble
   sudo mv /opt/kribble.previous /opt/kribble
   sudo cp /opt/kribble/kribble.service /etc/systemd/system/
   sudo systemctl daemon-reload
   ```

2. [Restore the database](#restore-a-backup). The install script stores its backups in `/var/backups/kribble`.
3. Start the service with `sudo systemctl start kribble`.

## Create a backup

A complete backup consists of the database, the files and the configuration:

```sh
umask 077
sudo -u kribble pg_dump --format=custom kribble > kribble.dump
sudo tar -cz --exclude=./repositories -C /var/lib/kribble . > kribble-files.tar.gz
sudo cp /etc/kribble/appsettings.json kribble-settings.json
```

Copies of git repositories are excluded because Kribble downloads them again.

> [!IMPORTANT]
> Store backups in a secure location. They contain all pages, password hashes and access tokens.

## Restore a backup

```sh
sudo systemctl stop kribble
sudo -u postgres dropdb kribble
sudo -u postgres createdb --owner=kribble --encoding=UTF8 --template=template0 kribble
sudo -u kribble pg_restore --exit-on-error --no-comments --dbname=kribble < kribble.dump
sudo tar -xzf kribble-files.tar.gz -C /var/lib/kribble
sudo chown -R kribble:kribble /var/lib/kribble
sudo install -o root -g kribble -m 640 kribble-settings.json /etc/kribble/appsettings.json
sudo systemctl start kribble
```

To move Kribble to a different server, install the same version there and then restore the backup.
