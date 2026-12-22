# 0001. Layered monolith

- **Status:** Accepted, 2026-12-20 (recorded in Phase 0). Corrected 2026-12-22: this ADR first called the design a modular monolith, which it is not. The structure itself did not change.
- **Related:** ARCHITECTURE.md §1.1, §5.1; OPEN_DECISIONS.md D-59

## Context

OpsPilot is built and run by one developer, must be self-hostable with Docker Compose, and has one main workflow: open an investigation, collect evidence, analyze it. The system still needs clear internal boundaries so that telemetry and AI providers can change without touching investigation logic.

## Decision

OpsPilot is a layered monolith: one codebase, a small set of projects split by layer (Domain, Application, Infrastructure, provider abstraction and adapter projects, Api, Worker), deployed as two processes (ADR 0002).

Inside a layer, code is grouped into feature folders such as `Investigations/` and `Workspaces/`. These folders organize code; they are not modules. They have no contracts of their own, share one `DbContext` and one database, and cannot be deployed or replaced separately.

Architecture tests enforce the dependencies between layers. Within a layer they check only that the investigation use cases do not depend on each other, and that the Investigations and Workspaces features in Domain do not.

## Alternatives considered

- **Microservices.** Independent deployment and scaling per area. Rejected: network boundaries, distributed transactions and per-service deployment cost far more than one developer can maintain, and self-hosting gets harder.
- **Modular monolith.** One module per business area, each with its own layers, data and public contract. Rejected for the MVP: there is one main workflow, so modules would add contracts and messaging between parts that change together.
- **Single unstructured project.** Fastest start. Rejected: provider code would leak into business logic and boundaries could not be tested.

## Consequences

- One build, one test run, one dependency graph to reason about.
- Layer boundaries are enforced by project references and architecture tests; the tests must grow with each new project.
- Boundaries between features are weak: nothing stops one feature from reading another's tables.
- Turning a feature into a module later is real work: it needs its own contract and its own data. Reconsider this if a second, independent business area appears.
