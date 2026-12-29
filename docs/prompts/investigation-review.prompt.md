---
description: 'Find the defects in the investigation document. Read-only.'
agent: ask
---

**Use when** the document is about to be shared, or when it stops feeling trustworthy.
Report only — do not edit anything.

Go through the document mechanically and output a defect list. One line per defect:

`[section] "<quoted claim, trimmed>" — <what is missing> — <artifact that would settle it>`

Look for:

1. Claims with no citation.
2. Quantifiers with no number: most, always, never, rarely, usually, typically.
3. Hypotheses stated as fact, or unlabeled hypotheses sitting in the RCA section.
4. Causal language in the RCA chain, where only facts belong.
5. Repo code used as evidence with no deployed-version check recorded.
6. Contradictions between entries, or a number that changed between sections with no note.
7. A root cause naming a symptom rather than a mechanism plus a missing guard.
8. Limits breached: RCA over 12 bullets, a day's Investigation entry over 15, snippets over
   10 lines, Investigation not newest-first, Systemic Impact present for a single instance,
   Actions mixed with Remediations.

Order by risk: anything that could make the conclusion wrong first, limits and formatting
last. Suggest evidence, not rewording. Say nothing about claims that are properly supported.
Finish with the top three blockers, or `Ready to share.`
