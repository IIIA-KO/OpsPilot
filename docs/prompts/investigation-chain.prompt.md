---
description: 'Rebuild the RCA chain of events from the Investigation log.'
agent: agent
tools: ['edit', 'search']
---

**Use when** the Investigation log has grown past what fits in your head, or before showing
the document to anyone. Not after every finding.

Rewrite the **RCA** section from evidence already recorded in the Investigation section.
Leave the `**Root Cause:**` line untouched.

Steps:

1. Extract every event from the Investigation log that has a citation behind it.
2. Order them chronologically: trigger first, observable symptom last.
3. Write from 3 to 12 bullets. Each: date/time, one discrete event or state change, inline citation
   in the form `(code: File.cs lines X-Y)` / `(log: CODE)` / `(query: N rows)`.
4. Keep actions and inferred states distinct — "handler set STATUS='D'" is an action,
   "licenses entered corrupted state" is an inferred state; never present the second as the
   first.
5. Over 12 bullets: merge consecutive steps of the same operation, or push detail down into
   Investigation. Report what you merged or moved.

An event with no citation does not go in the chain. Collect those separately and list them
at the end as gaps, each with the specific artifact that would close it.
