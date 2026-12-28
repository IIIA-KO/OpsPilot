# 0040. The analysis is its own job, and what was sent is stored

- **Status:** Accepted, 2026-12-27. Implemented in Phase 5
- **Related:** DATA_MODEL.md §5.7, §5.8; AI_DESIGN.md §12; D-19, D-21, D-30, D-43, D-69; ADR 0004, 0019

## Context

Collecting evidence takes seconds, a model can take minutes, and both fail in different ways. In one job a model error would use up the attempts of the collection. Customers also ask afterwards which data left their server, and the logs must not contain it.

## Decision

- **Two jobs.** `RunInvestigation` collects the evidence. The write that finishes it also queues `AnalyzeInvestigation`, so there is never a finished collection without its analysis. The second job has its own attempts and time limit.
- **Stored before it is sent.** The exact redacted context, the evidence IDs, the model and the prompt version are saved first. A crash or a failed call cannot hide what left the server.
- **Redacted again.** The stored evidence was redacted when it was collected. It is redacted once more before it is sent, because the operator can add a rule in between. One gap remains: a long log message or label is stored cut, and if the cut falls inside a secret that only the new rule knows, the rule may not recognise the part that is left.
- **Consent is read last.** An analysis first waits for a free slot, then reads the consent, then stores and sends. Consent that is withdrawn during the wait counts.
- **Members can read it.** It is deleted together with the evidence, after `Retention:EvidenceDays`. The result stays.
- **Checked before it is kept.** The answer must match the schema, and every cited ID must be one that was sent. After one rejected correction the investigation fails. An invalid answer is never stored.
- **The RCA draft is computed** from the stored result when it is read, so the two cannot differ.

## Amendment, 2026-12-28 (D-78)

- **A further analysis is a job of its own.** `ReanalyzeInvestigation` belongs to an `AnalysisRun`, which has the status. The investigation stays completed, so a failed comparison cannot damage a finished one.
- **The job names its provider.** A changed default does not move a queued analysis or its retries to another provider.
- **One at a time.** An investigation has at most one active job, and the operator limits how many analyses it can have.
- **Evidence waits.** Retention does not delete the evidence of an investigation while a job of it is active.

## Alternatives considered

- **Store only a hash or the evidence IDs.** Rejected: neither shows what was sent after a rule for redaction or context size changes.
- **Store the request as an audit event.** Rejected: audit events live longer than evidence and are not meant for content.

## Consequences

- The evidence text exists twice until retention removes both copies.
- A correction repeats the evidence and adds the model's own answer. Only the context is stored, not the answer.
- When a Worker is updated from a version before Phase 5, stop the old one first. It takes an analysis job, does nothing and marks the investigation as completed.
- A model call can repeat after a crash. The lease and the unique result version keep one result, but the provider may charge twice.
