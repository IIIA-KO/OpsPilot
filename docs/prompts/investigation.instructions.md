---
applyTo: "**/RCA-*.md,**/investigations/**/*.md"
description: 'Structure, limits and evidence standards for RCA investigation documents.'
---

# Investigation document

Sections, in order. Systemic Impact is optional; everything else is always present.

| Section | Content | Limit |
|---|---|---|
| Problem Statement | who is affected, what failed, observable symptom, scope | 2-4 sentences |
| Resources | ticket IDs, incidents, docs, runbooks | one line each |
| RCA | chronological facts + root cause statement | 8-12 bullets |
| Systemic Impact | scope of a multi-instance pattern | 3-5 bullets |
| Actions | temporary containment taken during the incident | dated bullets |
| Remediations | permanent fixes + deployment sequence | ticket ID per item |
| Investigation | daily log of findings | 10-15 bullets per day |

## Section rules

**Problem Statement** — no cause, no mechanism, no blame. Symptom and scope only. Update the
scope when new instances are found.

**RCA** — one discrete event or state change per bullet, date-stamped, ordered trigger →
symptom. Distinguish what the system *did* from what the data *shows* was true afterwards.
No "because", "due to", "which caused" — that analysis belongs in Investigation. Every
bullet carries an inline citation:
`(code: File.cs lines 273-297)` · `(log: CWWBE0067E)` · `(query: 2,258 rows)`
Ends with exactly one sentence:
`[Component] fails to [behavior] because [mechanism] under [condition], persisting due to [missing guard/validation].`
Over 12 bullets: consolidate steps of the same operation, or move detail to Investigation.

**Systemic Impact** — omit the section entirely for a single isolated occurrence. When
present it carries: total instances as a count *and* percentage, affected code paths, the
timeline (when it started, when discovered, current ongoing rate), and the query proving
the pattern.

**Actions** are temporary and dated, with who did it and the outcome. **Remediations** are
permanent. Never merge the two sections.

**Remediations** — grouped as Code Fixes, Database Changes, Triggers/Guards, Deployment
Sequence. Each item: ticket ID, one-line description, 3-5 line snippet, and a validation
query. Mark status (planned / in progress / deployed) when the work runs long.

**Investigation** — `###` date headings, **newest entry at the top of the section**.
Impersonal narrative, never Q&A format. Actual SQL and code with results inline. No tables.

## Evidence

Counts as evidence:

- log line with timestamp and the exact message string
- query result: row count, sample rows, column values
- code reference: file path, line range, function name
- configuration value: property name, current value, source file
- timeline correlation: event A at T1, event B at T2, gap = X
- for any quantifier: a query showing the actual count or percentage

Does not count:

- "seems like", "probably caused by", assumptions not backed by code inspection or a test
- a quantifier (most / always / never / rarely / usually) with no number behind it
- repo code, config or stored procedure not confirmed against the deployed version —
  for an SP: `SELECT OBJECT_DEFINITION(OBJECT_ID('schema.proc_name'))`
- correlation presented as a mechanism

Unproven statements are written as `Hypothesis: …` followed by
`Need to verify: [evidence that would confirm or disprove it]`. An unlabeled hypothesis is
a defect. Proven ones read `confirmed by [citation]`.

## Editing

- Never delete an earlier finding. Mark it `superseded by [newer finding]`.
- Preserve exact numbers, timestamps, identifiers and error codes verbatim.
- Snippets 3-10 lines, no boilerplate. Query result on the line after the query as plain
  text: `Result: 2,258 rows`.
- Headings: `##` sections, `###` Investigation dates, `####` sub-topics.
- Identifiers in backticks: `PENDING_ACTION`, `STATUS='D'`, `CWWBE0067E`.
- No tables, no emoji inside the document.
