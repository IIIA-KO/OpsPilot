# 0011. Project dependency graph and provider abstraction projects

- **Status:** Accepted, 2026-12-20 (recorded in Phase 0)
- **Related:** ARCHITECTURE.md §5, §6; OPEN_DECISIONS.md D-01, D-03, D-08

## Context

The specifications described the dependency direction in two places (ARCHITECTURE §6 and DEVELOPMENT_GUIDE §5) with differences, in particular where provider contracts such as `IMetricsProvider`, `ILogsProvider` and `IAIProvider` live and whether adapters may reference Application.

## Decision

ARCHITECTURE.md §6 is the single dependency graph.

- Domain references no other OpsPilot project.
- Application references Domain and the provider abstraction projects only.
- Provider contracts and their models (`IMetricsProvider`, `ILogsProvider`, `IAIProvider`) live in `OpsPilot.Integrations.Abstractions` and `OpsPilot.AI.Abstractions`, which reference only Domain. The investigation context and the analysis report stay in Application: an AI adapter gets text and a schema and returns text (amended 2026-12-27, Phase 5).
- Prometheus, Loki and AI provider adapters reference only their abstraction project, never Application.
- Infrastructure implements Application and integration interfaces.
- Api and Worker are composition roots and never reference each other. Both may reference the adapters; the API uses them only for the connection tests (amended 2026-12-25 for Prometheus and Loki, 2026-12-28 for the AI providers, ADR 0026).
- Application contracts expose no infrastructure- or provider-specific types.

Projects are created only when they contain real code (D-03): Phase 0 creates Domain, Application, Infrastructure, Api and Worker; `Integrations.*` arrive in Phase 3 and `AI.*` in Phase 5.

The rules are enforced by `OpsPilot.Architecture.Tests` from Phase 0 and extended with each new project (D-08). Two kinds of check run together: a `ProjectReference` graph test over the `.csproj` files (catches a forbidden reference even when no type uses it, since the compiler drops unused references from assembly metadata) and type-level rules with ArchUnitNET.

Library choice (maintenance check, 2026-12-21, NuGet): `TngTech.ArchUnitNET` 0.13.5 was published 2026-10-26 and ships an xUnit v3 adapter; `NetArchTest.Rules` 1.3.2 was last published 2021-05-23. ArchUnitNET is selected.

## Alternatives considered

- **Provider contracts in Application.** Fewer projects. Rejected: adapters would have to reference Application, which pulls use-case code into provider projects and invites cycles.
- **NetArchTest.** Simpler API. Rejected: no release since 2021.

## Consequences

- Adding a project means adding its rules to the architecture tests in the same change.
- Adapters stay replaceable without touching use cases.
