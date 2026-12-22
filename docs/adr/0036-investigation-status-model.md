# 0036. Seven domain states, five public API statuses

- **Status:** Accepted, 2026-12-21 (Phase 1)
- **Related:** DATA_MODEL.md §5.5; API_SPECIFICATION.md §7.4, §13; OPEN_DECISIONS.md D-26

## Context

DATA_MODEL listed seven investigation states while the API and frontend showed five, and the documents disagreed on whether creating an investigation also schedules it.

## Decision

- The domain owns the seven DATA_MODEL states and the explicit transition table (`InvestigationTransitions`), including Draft/Queued → Cancelled and the explicit Failed → Queued retry.
- Creating an investigation schedules it: it lands in `Queued`. There is no separate Start use case.
- The API exposes five lowercase values through one mapping in Api: Draft/Queued → `pending`, CollectingEvidence/Analyzing → `running`, then `completed`, `failed`, `cancelled`. The `status` filter accepts the public values.

## Alternatives considered

- **Five states everywhere.** Simpler now. Rejected: the Worker and UI need the evidence-collection and analysis stages from Phase 2 on.
- **Create leaves a Draft.** Rejected: needs an extra endpoint the API specification does not define.

## Consequences

- Adding an internal state changes only the domain table and the mapping, not the public contract.
- `Draft` exists in the domain without a creating path yet; it stays because DATA_MODEL defines it.
