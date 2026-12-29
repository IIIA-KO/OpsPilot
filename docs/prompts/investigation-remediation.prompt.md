---
description: 'Design the permanent fixes and the order they must ship in.'
agent: agent
tools: ['edit', 'search']
---

**Use when** the root cause is written and unhedged. Refuse and say so if it is not.

1. Search the workspace for every code path that can produce the same bad state — not just
   the one seen in this incident. A fix covering one caller is not a fix; list them all.
2. Fill **Remediations**, grouped:
   - **Code Fixes** — what stops new occurrences, 3-5 line snippet each
   - **Database Changes** — one-time cleanup of existing bad data
   - **Triggers/Guards** — the invariant making the bad state impossible to write again
3. Each item gets: placeholder ticket ID, one-line description, the snippet, and a
   validation query that returns zero rows once it works.
4. Write **Deployment Sequence** as numbered steps with a reason each, ending in a
   monitoring window and its success criteria. Default order: guard first as a safety net,
   then cleanup of existing rows, then the code fix — deviate only with a stated reason.
5. State what is explicitly out of scope.

Constraints:

- Fix the mechanism. A remediation that only cleans data is incomplete — say so.
- Each item must be deliverable in 1-2 weeks and testable. Split anything larger.
- Never write an UPDATE or DELETE without its WHERE clause and a matching SELECT showing
  exactly which rows it touches.
