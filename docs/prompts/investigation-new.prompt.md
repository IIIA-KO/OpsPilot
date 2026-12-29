---
description: 'Open a new investigation document for an incident.'
argument-hint: 'Ticket ID + what users observe'
agent: agent
tools: ['edit']
---

**Use when** an incident is assigned and no document exists yet. Once per investigation.

Copy [the template](../templates/investigation-document.md) to `docs/investigations/RCA-${input:ticket}.md`.

Fill only three things from: ${input:symptom}

1. Title: `# RCA <today>: <ticket> <short title>`
2. Problem Statement, 2-4 sentences — who is affected, what failed, the observable symptom
   (exact error text or state), and the scope as *count + timeframe*.
3. Resources — the ticket, plus any incident IDs or docs I mentioned.

Constraints:

- No cause, mechanism or suspicion anywhere in the Problem Statement.
- Do not estimate scope. If unknown write `Scope: unconfirmed` and list what would establish
  it (which table, which log, which time window).
- Do not invent component names, dates or IDs — ask.
- Leave the remaining sections as template placeholders.
