---
name: verify-architecture
description: Check OpsPilot's solution structure and dependency boundaries against ARCHITECTURE.md — project references, package usage per layer, provider leakage, API/Worker separation, forbidden infrastructure — and report violations. Use after adding or changing projects, references or packages, or before closing a phase.
argument-hint: "[paths]"
---

# Verify architecture: $ARGUMENTS

Read-only check. Report violations; do not fix them unless asked.

1. **Reference graph.** Read `docs/ARCHITECTURE.md` §5–§6 for the intended graph. D-01 is decided: ARCHITECTURE §6 is the graph. D-03 is decided: no empty projects; Integrations.* appear in Phase 3, AI.* in Phase 5, so their absence earlier is correct. Note `docs/OPEN_DECISIONS.md` D-59 (modules); report findings that depend on them as "depends on D-xx", not as defects.
2. **Actual graph.** List projects (`*.csproj` under `src/` and `tests/`) and their `ProjectReference` and `PackageReference` entries (`Directory.Packages.props` if present). If no solution exists yet, say so and stop.
3. **Compare.**
   - Each project reference against the allowed direction (Domain → nothing; Application → Domain and the abstraction projects; adapters → their abstraction project only, never Application; Api/Worker as composition roots that never reference each other).
   - Packages per layer: no EF Core, ASP.NET Core, HTTP clients, AI or telemetry SDKs in Domain; none of the provider SDKs in Application.
   - Provider-specific types (PromQL/LogQL builders, provider DTOs, AI SDK types) referenced outside their adapter (grep namespaces and type names).
   - Api code calling Prometheus, Loki or AI providers directly, instead of creating jobs for the Worker (allowed exceptions: the connection tests of an integration and of an AI provider, ADR 0026; the AI test never sends evidence).
   - New processes, brokers, caches or datastores (RabbitMQ, SQS, Redis, Kafka, extra databases, gRPC between internal parts) without an ADR in `docs/adr/`.
   - Empty or placeholder projects; generic repositories; abstractions with a single speculative implementation.
4. **Architecture tests.** If `OpsPilot.Architecture.Tests` exists, run it and compare its rules with ARCHITECTURE §6. Report rules that are missing.
5. **Deep review.** For anything non-obvious, delegate to the `architect` agent with the specific files and question.

## Output
```
## Result
<Conforms | Violations found | Cannot verify (why)>

## Reference graph
<project → references, one line each>

## Findings
- [Confirmed defect | Potential risk | Documentation inconsistency | Optional improvement] <title>
  Where: <path:line>
  Rule: <ARCHITECTURE § or ADR>
  Fix: <change>

## Depends on open decisions
<D-xx: what is assumed>

## Commands run
<command → result>
```
