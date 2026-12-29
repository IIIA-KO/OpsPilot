---
description: 'Test whether the evidence supports a root cause, and write it if it does.'
agent: agent
tools: ['edit', 'search']
---

**Use when** you believe you have it. The prompt exists to disagree, so run it before
telling anyone else, not after.

1. List any bullet in the RCA chain without a citation. If there are any, stop here.
2. List every alternative explanation for the same symptom. For each: the evidence ruling it
   out, or `not ruled out`. If anything is not ruled out, stop here.
3. Answer both, in writing: which code path or state transition produces the bad state, and
   **why it persisted** — which guard, validation, constraint or test was missing.
4. If you stopped at 1 or 2: write nothing to the document. Output the shortest list of
   checks that would close the gaps, ordered by how much each one narrows the search.
5. Otherwise write into `**Root Cause:**`, one sentence, exactly this shape:
   `[Component] fails to [behavior] because [mechanism] under [condition], persisting due to [missing guard/validation].`

Constraints:

- Correlation is not a mechanism. If the code path cannot be named, the cause is not proven.
- A cause that explains the symptom but not its *rate* is incomplete — say so and stop.
- No hedging in the sentence. Anything needing "likely" or "probably" is a hypothesis and
  belongs in Investigation.
