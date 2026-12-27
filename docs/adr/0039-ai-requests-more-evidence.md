# 0039. The AI may ask for more evidence from a fixed list

- **Status:** Accepted, 2026-12-27. Not implemented yet; planned for Phase 5.5
- **Related:** ADR 0005, 0025; AI_DESIGN.md §9.3, §9.4; D-16, D-17, D-44

## Context

The Worker collects a fixed set of signals before the AI sees anything. This is safe and predictable, but the AI cannot follow a lead: if latency points to the database, nobody asks for the database's own errors. Giving the AI open tools or MCP would solve that, but telemetry is untrusted text that can contain instructions, so every tool it can reach is a risk.

## Decision

- **First without tools.** Phase 5 analyzes only the evidence that was already collected.
- **Then a fixed list.** In Phase 5.5 the AI may ask for a neutral signal (the list of ADR 0025), a service and a time range. It never writes a query, names an address or chooses a workspace.
- **The application decides.** It checks every request against the investigation's own integrations and limits, runs it through the normal collection path, and stores the answer as ordinary evidence. The AI's request is input, not a command.
- **Bounded.** The number of rounds and requests per investigation has a limit in configuration. When it is reached, the analysis finishes with what it has.
- **Recorded.** Every request and its outcome is stored, also the rejected ones.
- **Read-only.** Nothing the AI asks for can change a system.
- **MCP stays in Phase 11**, under the same rules.

## Alternatives considered

- **MCP or free tool use from the start.** Rejected: a prompt injection in a log line could steer it, and cost and results are hard to predict or test.
- **Fixed collection only.** Rejected as the final state: it misses causes that the fixed signals do not cover.

## Consequences

- Phase 5 can miss a cause outside the fixed signals. It must say which information is missing.
- Two runs on the same incident can collect different evidence. Each run stores which evidence it used (D-42).
