---
description: 'Quantify how widespread the issue is and fill Systemic Impact.'
agent: agent
tools: ['edit', 'search']
---

**Use when** a second instance of the same symptom turns up. Skip entirely for a single
isolated occurrence — the section stays deleted.

Step 1 — derive the signature of a bad instance from the RCA chain: the exact column values,
state combination or log pattern that identifies one.

Step 2 — write the queries, plain SQL, one line of purpose each:

- count of instances matching the signature
- total population, so a percentage can be computed
- first and most recent occurrence
- current rate per day or per week
- the attribute that separates affected from unaffected instances

Stop there and ask to run them. Do not estimate, extrapolate or fill in a plausible
number.

Step 3 — with the results, write 3-5 bullets: scope as count and percentage, affected code
paths, timeline (started / discovered / ongoing rate), pattern evidence.

Step 4 — ask the discriminating question out loud: if N code paths produce this, does the
observed rate match? If it does not, say what else must be true and log it as a hypothesis.
Detailed breakdown stays in Investigation; this section is a summary.
