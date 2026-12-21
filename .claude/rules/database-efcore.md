---
paths:
  - "src/OpsPilot.Domain/**"
  - "src/OpsPilot.Infrastructure/**"
  - "src/OpsPilot.Worker/**"
  - "**/Migrations/**"
  - "**/*DbContext*.cs"
  - "**/*Configuration.cs"
---

# Database, EF Core and background jobs

Source: `docs/DATA_MODEL.md` (§3, §5, §7, §10–§13), `ARCHITECTURE.md` §8, `AI_AGENT_GUIDE.md` §11. The SQL and C# samples in DATA_MODEL are illustrative (DM §8 intro).

Workspace scoping
- Every workspace-owned entity has `WorkspaceId`. Every query filters by workspace; never load a workspace-owned row by primary key alone (DM §10.1). A global query filter is extra protection, not the control (DM §10.2).
- Use composite keys/FKs `(workspace_id, id)` where DM specifies them. Delete and retention semantics have open issues (D-38).

Modelling and EF Core
- `Guid` IDs generated in the application; `DateTimeOffset` stored as `timestamptz` in UTC.
- One `IEntityTypeConfiguration<T>` per entity, in Infrastructure. No EF attributes or EF types in Domain.
- Enums persisted as strings. JSONB only through typed models, never for secrets.
- No generic repository. Read paths use `AsNoTracking`. Investigation status changes go through an explicit transition method (status set is open: D-26).
- Evidence is immutable once written. Result versions are append-only (`UNIQUE(InvestigationId, Version)`).

Migrations
- Every schema change has a committed migration with a meaningful name. Review the generated SQL.
- Never auto-apply migrations at startup in non-development environments; never run a destructive migration against persistent data without explicit approval.
- Test migrations against real PostgreSQL (Testcontainers), not the in-memory provider.

Transactions and jobs
- Keep transactions short. Never hold one open across Prometheus, Loki, AI or other network calls.
- Job queue: atomic claim (`FOR UPDATE SKIP LOCKED`), lease with expiry, heartbeat for long work, bounded retries with backoff, cancellation honoured.
- Handlers are idempotent: a job can run more than once. Assume no exactly-once delivery.
- A job handler re-establishes workspace context from the referenced entity; a job ID or payload is never authorization (SEC §14, AUTH §10.5; D-37).
- Job payloads hold identifiers only, never credentials or telemetry.
