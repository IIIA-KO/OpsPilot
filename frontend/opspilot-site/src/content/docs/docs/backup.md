---
title: Back up and update
description: Save the database and the key, restore them, and install a new version.
---

:::note
If you start OpsPilot with `-f` options, as in [the installation](/docs/install/), put the same options after `docker compose` in every command on this page, for example `docker compose -f docker-compose.yml -f docker-compose.dev.yml ps`. Without them, Docker applies other settings and restarts containers with them.
:::

## What to save

| What                                                          | Why                                                         |
| ------------------------------------------------------------- | ----------------------------------------------------------- |
| The database                                                  | Accounts, settings, investigations and RCA documents        |
| `secrets/credential_encryption_key`                           | Without it, the stored passwords and AI keys cannot be read |
| `.env`, `docker-compose.override.yml` and your proxy settings | To start the same installation again                        |

Keep the key and the database backup in different places. Together they give access to your data sources and AI accounts.

## Save the database

Keep backups outside the folder with the code, where Git cannot pick them up:

```bash
mkdir -p ~/opspilot-backup && chmod 700 ~/opspilot-backup
docker compose exec -T postgres pg_dump -U opspilot -d opspilot -Fc \
  > ~/opspilot-backup/opspilot.dump
```

OpsPilot can keep running. The file contains log lines, email addresses, password hashes and the texts that were sent to the AI, so store it encrypted. OpsPilot makes no backups by itself: run this command regularly, for example with `cron`.

## Restore the database

:::caution
This deletes everything in the current database first. Save the current state if you might need it.
:::

First check that the backup can be read. This must print a list of tables:

```bash
docker compose exec -T postgres pg_restore --list < ~/opspilot-backup/opspilot.dump
```

Then stop the programs that use the database, empty it, and restore:

```bash
docker compose stop api worker
docker compose exec -T postgres psql -U opspilot -d opspilot -v ON_ERROR_STOP=1 \
  -c "DROP SCHEMA public CASCADE" -c "CREATE SCHEMA public"
docker compose exec -T postgres pg_restore -U opspilot -d opspilot \
  --no-owner --single-transaction < ~/opspilot-backup/opspilot.dump
```

If `pg_restore` reports an error, the database stays empty. Solve the problem and run the restore again. Only when it reports no error, start OpsPilot:

```bash
docker compose up -d
```

On a new server, first copy the key and the settings, start only the database with `docker compose up -d --wait postgres`, and then run the commands above. Use `docker compose up -d --build` for the last one.

A restore also brings back what you changed since the backup. Check disabled and removed people, roles, passwords and whether an AI provider may receive evidence.

Try a restore on another computer before you need it.

## Install a new version

1. Save the database and the key.
2. Get the new code, for example with `git pull`.
3. Build and start it:

   ```bash
   docker compose up -d --build
   docker compose ps -a
   ```

   `migrate` updates the database first. The API and the Worker start only if that worked.

4. Sign in, open **Integrations** and choose **Test connection** for one data source.

## Go back to an old version

An old version may not understand a database that a newer one has updated, so you also need the backup from before the update:

1. Stop OpsPilot with `docker compose stop api worker`.
2. Check out the old code and build it with `docker compose build`. Do not start it yet.
3. [Restore the backup](#restore-the-database). Its last step starts the old version.
