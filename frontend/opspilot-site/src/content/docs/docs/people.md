---
title: Invite people
description: Roles, invitations and what each person can do.
---

People work together in a workspace. It has its own data sources, AI settings and investigations. Nobody sees a workspace they do not belong to.

## Roles

| What a person may do                            | Owner | Admin | Member | Viewer |
| ----------------------------------------------- | :---: | :---: | :----: | :----: |
| Read investigations, evidence and RCA documents |  Yes  |  Yes  |  Yes   |  Yes   |
| Start investigations, analyze again             |  Yes  |  Yes  |  Yes   |   No   |
| Cancel an investigation, edit its RCA document  |  Yes  |  Yes  |  Own   |   No   |
| Approve RCA documents                           |  Yes  |  Yes  |   No   |   No   |
| Manage data sources and AI settings             |  Yes  |  Yes  |   No   |   No   |
| Invite people and change roles                  |  Yes  |  Yes  |   No   |   No   |
| See the events and rename the workspace         |  Yes  |  Yes  |   No   |   No   |
| Change or remove an owner                       |  Yes  |  No   |   No   |   No   |

"Own" means the investigations that this person started.

## Invite a person

1. Open **People** and choose **Invite a person**.
2. Enter the email address, choose a role and choose **Create the link**.
3. Copy the link and send it yourself, in a private message to this person only. OpsPilot sends no email.

The link works once and for 7 days. OpsPilot shows it only this one time.

:::caution
Whoever opens the link first can create the account and choose its password. If the link gets lost or somebody else may have seen it, invite the same address again. The old link then stops working.
:::

## Change or remove a person

Change a role or remove a person on the same page. It takes effect at once. The last owner of a workspace cannot be removed.

**Events** shows who changed what.

## On the server

The person who runs the server can manage accounts with commands. They help if somebody is locked out. The short name of the workspace is under **Workspace settings**.

If you start OpsPilot with `-f` options, as in [the installation](/docs/install/), put the same options after `docker compose` in every command below, for example `docker compose -f docker-compose.yml -f docker-compose.dev.yml ps`. Without them, Docker applies other settings and restarts containers with them.

```bash
docker compose run --rm migrate reset-password --email you@example.com
docker compose run --rm migrate disable-user --email old@example.com
docker compose run --rm migrate enable-user --email old@example.com
docker compose run --rm migrate add-user --email new@example.com \
  --name "New Person" --workspace my-team --role Member
docker compose run --rm migrate add-member --email you@example.com --workspace other-team --role Admin
```

`reset-password` and `add-user` ask for a password. After `enable-user` the old password works again, so run `reset-password` first if somebody else may know it. To add one more workspace, `create-owner` creates it together with a new account that owns it:

```bash
docker compose run --rm migrate create-owner --email new@example.com \
  --name "New Owner" --workspace "Other team"
```

After five wrong passwords an account is locked for 15 minutes. A browser in which this person signed in before can still sign in. `reset-password` removes the lock.
