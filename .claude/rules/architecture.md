---
paths:
  - "src/**"
  - "**/*.csproj"
  - "**/*.sln"
  - "**/*.slnx"
  - "Directory.Build.props"
  - "Directory.Packages.props"
  - "global.json"
---

# Architecture and dependency boundaries

Source: `docs/ARCHITECTURE.md` §4–§8, §19. The dependency graph is ARCHITECTURE §6 (D-01 decided).

- Domain references no other OpsPilot project and no infrastructure packages (no EF Core, HTTP, logging providers, AI or telemetry SDKs).
- Application references Domain and the Integrations/AI abstraction projects. It defines the persistence, job queue and clock interfaces that Infrastructure implements.
- Provider contracts (`IMetricsProvider`, `ILogsProvider`, `IAIProvider`) and their models live in `OpsPilot.Integrations.Abstractions` / `OpsPilot.AI.Abstractions`, which reference only Domain. Prometheus, Loki and AI provider projects reference only their abstraction project, never Application.
- Api and Worker never reference each other.
- Api and Worker are composition roots. They wire DI and host; business rules live in Domain and Application.
- Api never queries Prometheus, Loki or the AI provider, except for the synchronous connection tests of an integration and of an AI provider (ADR 0026); the AI test never sends evidence. Investigations run in the Worker; Api and Worker communicate only through persisted job records (ARCHITECTURE §8.1).
- Provider-specific types (PromQL, LogQL, provider response models, AI SDK types) stay inside their adapter project.
- Do not create a project until it has real code (ARCHITECTURE §5.2, DEVELOPMENT_GUIDE §4; D-03 decided: Integrations.* in Phase 3, AI.* in Phase 5). Do not add a project per feature: Investigation, Evidence and Analysis live inside the layered projects.
- No new process, broker, cache, datastore or deployable without an approved ADR. Not allowed without one: RabbitMQ, SQS, Redis, Kafka, Kubernetes, gRPC between internal parts, separate read/write stores, event sourcing.
- No generic repository and no speculative abstraction for integrations or AI providers that are not being built in the current phase.
- When a change alters a boundary or adds a dependency between projects, run the `verify-architecture` skill and update `ARCHITECTURE.md` or record an ADR in `docs/adr/`.
- Modules are feature folders (`Investigations/`, `Evidence/`, `Analysis/`, `Integrations/`, `Workspaces/`) inside each layered project; a feature may use another feature's public types, never its internals (D-59, ARCH §5.1).
