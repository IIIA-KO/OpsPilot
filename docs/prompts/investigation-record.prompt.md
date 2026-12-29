---
description: 'File the finding from this conversation into the investigation document.'
agent: agent
tools: ['edit']
---

**Use when** something has just been established — a query came back, a log was read, code
was inspected — and it needs to land in the document before it is forgotten. Works off what is already in this conversation and the current selection; no need to
retype anything.

Steps:

1. Split what we have into: established facts, open hypotheses, and claims with nothing
   behind them. Show that split first if anything falls in the third group — do not
   write those into the document.
2. Add or extend today's `### <DATE>` entry at the **top** of the Investigation section:
   - impersonal narrative, no "we/I", not Q&A
   - each query or code block followed by `Result:` on the next line
   - code as file path + line range + what it does or fails to do
3. End the entry with any hypothesis as `Hypothesis:` + `Need to verify:`.
4. Say (do not do) — whether this finding changes the RCA chain, the scope numbers, or
   invalidates an earlier entry.

Preserve exact counts, timestamps, identifiers and error codes. Touch the Investigation
section only.
