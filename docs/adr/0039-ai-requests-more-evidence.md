# 0039. The AI may ask for more evidence from a fixed list

- **Status:** Accepted, 2026-12-27. Implemented in Phase 5.5, 2026-12-28
- **Related:** ADR 0005, 0025; AI_DESIGN.md §9.3, §9.4; D-16, D-17, D-44, D-80 to D-83

## Context

The Worker collects a fixed set of signals before the AI sees anything. This is safe and predictable, but the AI cannot follow a lead: if latency points to the database, nobody asks for the database's own errors. Giving the AI open tools or MCP would solve that, but telemetry is untrusted text that can contain instructions, so every tool it can reach is a risk.

## Decision

- **First without tools.** Phase 5 analyzes only the evidence that was already collected.
- **Then a fixed list.** In Phase 5.5 the AI may ask for a neutral signal (the list of ADR 0025), a service and a time range. It never writes a query, names an address or chooses a workspace.
- **The application decides.** It checks every request against the investigation's own integrations and limits, runs it through the normal collection path, and stores the answer as ordinary evidence. The AI's request is input, not a command.
- **Bounded.** The number of rounds and requests per investigation has a limit in configuration. When it is reached, the analysis finishes with what it has.
- **Recorded.** Every request and its outcome is stored, also the rejected ones. Two exceptions: of one answer only the first 20 are stored and the log counts the rest, and a Worker that stops during a collection leaves only the record of its AI call.
- **Read-only.** Nothing the AI asks for can change a system.
- **MCP stays in Phase 11**, under the same rules.

## How it is built (Phase 5.5)

- **A step before the report.** The AI gets the usual context plus what it may ask for, and answers with a short list. The prompt `evidence-requests.v1` and its schema are separate, so the report prompt and schema did not change, and hosted providers that refuse large schemas have no more to refuse.
- **What it may ask for.** The four fixed signals and `Logs`: lines of every level, because a release or a changed setting is rarely an error. One service per request, from one hour before the incident to its end (D-80). Any service name is allowed, also one that only a log message names, but only the integrations of the investigation are asked.
- **Its own switch.** Off at first, changed by an Owner or Admin, audited (D-81). It is read again before every AI call and every query.
- **Limits.** Two rounds and six requests, three per round (D-82). A round is counted from its stored AI call, so a retry, a crash or a restart gives no further rounds. A round starts only when two report calls and one collection still fit into the time of the job.
- **A failure ends only the asking.** A failed call, a useless answer or a failed query never fails the analysis. The report is written with what is there.
- **Room in the context.** Requested evidence gets up to 40% of the space first, otherwise a full context would leave out exactly what was asked for. A repeated line is shown once. The list of answered requests gets at most 20% of the space, and rejected ones are only counted by reason: their text comes from the AI and could push the evidence out.
- **Confidence.** A failed request limits the confidence like a failed collection. An answer that was cut does not, because that is normal for logs of every level.

## Alternatives considered

- **MCP or free tool use from the start.** Rejected: a prompt injection in a log line could steer it, and cost and results are hard to predict or test.
- **Requests inside the report schema.** Rejected: it makes a large schema larger, and every round would pay for a full report.
- **Fixed collection only.** Rejected as the final state: it misses causes that the fixed signals do not cover.

## Consequences

- Phase 5 can miss a cause outside the fixed signals. It must say which information is missing.
- Two runs on the same incident can collect different evidence. Each run stores which evidence it used (D-42).
- A further analysis with another provider does not ask; it sees what the first one asked for (D-83), so all providers are compared on the same evidence.
- The usage of the first result includes the calls that asked, so it is higher than that of a further analysis.
- The analysis keeps its AI slot while the evidence is collected, up to a minute per round.
