# 0004. PostgreSQL-backed job queue

- **Status:** Accepted, 2026-12-22 (Phase 2)
- **Related:** DATA_MODEL.md §5.8, §8.8; CONFIGURATION.md §13; OPEN_DECISIONS.md D-15, D-37

## Context

Investigations run in the Worker, a separate process. Work must survive restarts, must not run twice at the same time, and must not need another service that customers have to operate.

## Decision

- Jobs are rows in `background_jobs`, written in the same transaction as the investigation.
- Workers claim jobs with `FOR UPDATE SKIP LOCKED`. A claim sets a lease that the Worker keeps renewing; when a Worker dies, the lease expires and another Worker takes over.
- Each claim gets a unique lease token. Every later write by the Worker first checks that token in the same transaction, so a Worker that lost its lease cannot change anything.
- A job may run more than once. Processing continues from the investigation's saved state instead of assuming a fresh start.
- Temporary failures are retried a limited number of times with growing delays. Permanent failures are not retried.
- Cancelling writes only to the investigation. The Worker notices, stops, and closes the job.
- The Worker rechecks the initiating user's access on every claim.
- A job has typed columns instead of a JSON payload, so foreign keys guarantee that it points at an investigation in its own workspace.

## Alternatives considered

- **RabbitMQ or SQS.** Rejected: another service to run, and saving the investigation and sending the message would no longer be one transaction (D-15).
- **Hangfire or Quartz.** Rejected: they bring their own schema and lifecycle, while leases, cancellation and access checks would still be ours to write.
- **Holding a row lock while the job runs.** Rejected: it keeps a transaction open during external calls.

## Consequences

- Polling adds up to one interval of delay and a small constant database load.
- Steps added in Phases 4 and 5 must be safe to repeat.
- Worker clocks need to agree to well within the lease time.
- Finished jobs are kept; removing old ones is not implemented yet.
