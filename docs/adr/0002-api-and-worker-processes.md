# 0002. API and Worker as separate processes

- **Status:** Accepted, 2026-12-20 (recorded in Phase 0)
- **Related:** ARCHITECTURE.md §1.1, §8; DEPLOYMENT.md §4.2, §11.1; OPEN_DECISIONS.md D-07

## Context

Investigations are long-running: they query Prometheus and Loki and call an AI provider. Running that work inside HTTP requests would tie request latency, timeouts and resource use to slow external systems, and a busy investigation could starve the API.

## Decision

The API and the Worker are two executable projects (`OpsPilot.Api`, `OpsPilot.Worker`) built from the same codebase and shared libraries, deployed as separate containers.

- The API handles HTTP, authentication, authorization and application commands. It never calls telemetry or AI providers, except for the integration connection test (ADR 0026).
- The Worker executes background jobs (from Phase 2, via the PostgreSQL-backed queue, ADR 0004).
- Neither executable references the other; both are composition roots (ARCHITECTURE.md §6.1 rules 5 and 9, enforced by architecture tests).
- The Worker hosts a minimal ASP.NET Core health endpoint (`/health/live`, `/health/ready`) on an internal port that is never published outside the container network (D-07). Liveness also tracks the job-polling loop: `/health/live` fails when the loop stops advancing.

## Alternatives considered

- **Hosted background service inside the API process.** One container less. Rejected: investigation load and failures would affect API availability, and the two cannot be scaled or restarted independently.
- **Worker without any HTTP surface (file or command health probe).** Rejected: orchestrators (Compose, ECS) handle HTTP health checks uniformly, and the same endpoint shape keeps API and Worker consistent.

## Consequences

- Two images, two Dockerfiles, two sets of configuration; each process loads only the settings and secrets it needs.
- API and Worker can be restarted and scaled independently.
- Shared code must live in the libraries, not in either executable. Small host wiring used by both (the health response writer, logging setup) is the exception: it depends on ASP.NET Core and Serilog, which the inner layers must not reference. It lives once in `src/Shared` and is compiled into both executables.
