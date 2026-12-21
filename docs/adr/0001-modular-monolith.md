# 0001. Modular monolith

- **Status:** Accepted, 2026-12-20 (recorded in Phase 0)
- **Related:** ARCHITECTURE.md §1.1, §5.1; OPEN_DECISIONS.md D-59

## Context

OpsPilot is built and run by one developer, must be self-hostable with Docker Compose, and has a small number of business areas (investigations, evidence, analysis, integrations, workspaces). The system still needs clear internal boundaries so that telemetry and AI providers can change without touching investigation logic.

## Decision

OpsPilot is a modular monolith: one codebase, a small set of layered projects (Domain, Application, Infrastructure, provider abstraction and adapter projects, Api, Worker), deployed as two processes (ADR 0002).

Modules are feature folders (`Investigations/`, `Evidence/`, `Analysis/`, `Integrations/`, `Workspaces/`) repeated inside each layered project, with matching namespaces. A feature folder may use another feature's public types but not its internals. Architecture tests check dependencies between projects and, as feature folders appear, between feature namespaces.

## Alternatives considered

- **Microservices.** Independent deployment and scaling per area. Rejected: network boundaries, distributed transactions and per-service deployment cost far more than one developer can maintain, and self-hosting gets harder.
- **One project per feature module.** Stronger compile-time isolation. Rejected for the MVP: many small projects with little code each; feature folders plus architecture tests give enough isolation.
- **Single unstructured project.** Fastest start. Rejected: provider code would leak into business logic and boundaries could not be tested.

## Consequences

- One build, one test run, one dependency graph to reason about.
- Boundaries are enforced by project references and architecture tests rather than by the network; the tests must grow with each new project and feature folder.
- Splitting a module out later remains possible because its dependencies are already explicit.
