# 0012. Serilog behind ILogger<T> with OpenTelemetry export

- **Status:** Accepted, 2026-12-20 (recorded in Phase 0). Partly implemented: Serilog and redaction are in place, OpenTelemetry is not.
- **Related:** DEVELOPMENT_GUIDE.md §3.1; OBSERVABILITY_DESIGN.md §5; SECURITY.md §10.3, §15; OPEN_DECISIONS.md D-11, D-20, D-21

## Context

OpsPilot needs structured logs with correlation identifiers, exportable from both self-hosted and AWS deployments, while application code stays independent of any logging library. Logs are also the most common place for secrets and sensitive telemetry to leak.

## Decision

- Application code depends only on `ILogger<T>`. Serilog types appear only in host code (`OpsPilot.Api`, `OpsPilot.Worker` and `src/Shared`, which is compiled into both).
- Serilog is the logging backend. Logs are written to the console as JSON; OTLP export is planned.
- The OpenTelemetry SDK will provide metrics and traces; it is not added yet.
- The always-on `SensitiveDataRedactor` (D-20) runs in the Serilog sink, on every log line before it is written; operators can add patterns but never disable it. Full AI prompts and responses are never logged (D-21).

Sequencing: Serilog output is wired in Phase 1 together with the redactor, so no Serilog sink ever runs without redaction (D-18: a control ships in the phase that introduces the risk). Phase 0 hosts used the built-in console JSON formatter. OTLP export is wired when an exporter target exists.

## Alternatives considered

- **Built-in `Microsoft.Extensions.Logging` providers only.** No extra dependency. Rejected: weaker enrichment, filtering and sink options.
- **OpenTelemetry logging provider without Serilog.** One fewer library. Rejected for now: Serilog's enrichers and destructuring policies are the simplest place to enforce redaction.

## Consequences

- One more dependency family to keep updated (SECURITY.md §18).
- Swapping the backend later touches host setup only.
