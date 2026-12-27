# 0025. How evidence is collected

- **Status:** Accepted, 2026-12-27. Implemented in Phase 4
- **Related:** ADR 0004, 0005, 0030; DATA_MODEL.md §5.6, §8.6; CONFIGURATION.md §11, §13.4; D-29, D-60, D-65, D-66, D-67; also covers the planned ADR 0032 (evidence retention and size limits)

## Context

An investigation asks several systems for data. Some of them will be slow, down or misconfigured, often because of the very incident under investigation. A job can also run more than once. The result must be bounded, free of secrets, and honest about what is missing.

## Decision

- **Fixed signals.** The Application asks for request rate, error rate, latency and error logs. Each adapter turns a signal into its own query.
- **One row per question.** `evidence_collections` stores the outcome of every signal of every integration: collected, no data or failed, with the error code, the query and whether the answer was cut. The evidence and its row are saved in one transaction, and only while the job still holds its lease.
- **Retries keep what they have.** A temporary failure fails the attempt. The next attempt asks only for what is missing. `Retry-After` can make the wait longer, up to the job system's maximum.
- **Partial results are results.** After the last attempt, or at once when a failure is permanent, the investigation continues and the gap stays recorded. It fails only if every source failed. A retry by the user asks the failed sources again.
- **Fixed shares.** The limits on items, log lines and bytes are divided between the planned queries before the first one runs, so the result does not depend on which source answers first.
- **Redact, then cut, then store.** Cutting first could leave half a secret that no pattern recognizes. An item that cannot be redacted, or that lies outside the time range, is left out and counted. Removing secrets has a time limit per answer.
- **Checked before every query.** The integration is read again each time, so disabling or deleting it works at once. A source that times out is not asked again in the same attempt.
- **Room for other workspaces.** One workspace can run at most two jobs at a time by default, one less than the Worker has, so slow sources of one workspace cannot stop the others.
- **Retention.** Evidence is deleted 90 days after its investigation finished. The investigation stays.

## Alternatives considered

- **Fail the investigation when any source fails.** Rejected: metrics without logs still help, and an incident is when sources fail.
- **Collect everything again on each attempt.** Rejected: more load on systems that are already in trouble, and duplicates to clean up.
- **One shared budget, first come, first served.** Rejected: one noisy source could use all of it, and two runs could give different results.

## Consequences

- With many integrations, each one's share is small. An unused share is not given to the others.
- Services whose metrics have other names produce "no data" for metrics. Custom names need a new decision.
- The Worker now needs the encryption key and a network route to the customer's systems.
