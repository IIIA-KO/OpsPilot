# 0003. PostgreSQL as the primary database

- **Status:** Accepted, 2026-12-22 (Phase 2)
- **Related:** DATA_MODEL.md §3, §11, §13; DEPLOYMENT.md §7.8; OPEN_DECISIONS.md D-04, D-38, D-39, D-61

## Context

OpsPilot stores investigations, memberships and job state, and customers host it themselves. One small, common database keeps their setup simple.

## Decision

- PostgreSQL is the only data store, accessed through EF Core and Npgsql. All mapping lives in Infrastructure; Domain has no EF types.
- One `SaveChanges` is the transaction boundary for a use case. An investigation, its job and its idempotency record are saved together or not at all.
- Workspace consistency is enforced by composite foreign keys as well as by queries.
- Concurrent edits of an investigation are detected through PostgreSQL's `xmin`, so no extra version column is needed.
- Timestamps are UTC and cut to microseconds, the precision PostgreSQL stores.
- The API and Worker never change the schema when they start. A separate one-shot command applies migrations, and both processes start after it succeeds.

## Alternatives considered

- **SQLite.** Simpler to host. Rejected: two processes write at the same time, and there is no `SKIP LOCKED`.
- **Migrate on startup.** One step fewer. Rejected: several instances would race, and every process would need schema rights permanently.
- **A separate version column.** Works on any database. Rejected: `xmin` does the same without extra code.

## Consequences

- Persistence tests need Docker, because they run against real PostgreSQL.
- Upgrading OpsPilot means running the migration step first.
- `xmin` ties concurrency handling to PostgreSQL.
- For now the API, Worker and migration command share one role. It is not a superuser, but it owns the database and so keeps schema rights; splitting it is open as D-62.
