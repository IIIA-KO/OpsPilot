# 0046. The API and the Worker use a database account that can only read and write rows

- **Status:** Accepted, 2026-12-30. Built in Phase 8
- **Related:** SECURITY.md §13.1; DEPLOYMENT.md §7.11; CI_CD.md §14.3; D-62; ADR 0047

## Context

The API, the Worker and `migrate` shared one account that owned the database. An error in the API or the Worker, or a stolen password of theirs, could have changed or deleted tables.

## Decision

- **Two roles.** `opspilot` owns the database and is used by `migrate` and by backups. `opspilot_app` is used by the API and the Worker. Neither is a superuser.
- **The second role can read and write rows, and nothing else.** It cannot create, change, empty (`TRUNCATE`) or delete tables, become the owner, or write to the list of migrations.
- **`migrate` gives the permissions after every run,** for all tables. A new table therefore needs no extra step, and a restored backup is repaired by the next start.
- **One script creates both roles** (`deploy/docker/postgres/init-app-role.sh`). It runs on an empty volume, on the database of an older installation, and with the administrator of a managed database that is no superuser. Running it again changes only the passwords.
- **The API and the Worker still migrate by themselves in Development,** but only if something is missing. In Compose `migrate` has run before, so they never need the permission.

## Alternatives considered

- **Keep one account.** Rejected: a public demo and other people's installations start with this phase.
- **Default privileges (`ALTER DEFAULT PRIVILEGES`) instead of a step in `migrate`.** Rejected: they do not cover tables that exist already, so an update would need both.
- **One role for each program.** Rejected: both use nearly all tables, so it would add a password and protect little.

## Consequences

- `.env` needs a second password, `POSTGRES_APP_PASSWORD`. An older installation needs the script once: `./setup.sh` does it, and the guide shows the steps for a server.
- `opspilot_app` can still read and delete all rows. Separation between workspaces stays the task of the application.
- The old version still works after an update, because the account `opspilot` keeps its password.
