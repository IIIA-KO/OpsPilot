
# Observability Design

## 1. Purpose

This document defines how OpsPilot monitors and exposes information about its own runtime behavior.

OpsPilot is an observability investigation platform. Its internal observability must therefore be reliable enough to diagnose failures in the platform itself.

The internal observability system must help developers and operators answer:

- Is OpsPilot running correctly?
- Are API requests succeeding?
- Are background jobs being processed?
- Are investigations completing?
- Are telemetry providers responding?
- Are AI providers available?
- Where is time being spent?
- Are failures caused by OpsPilot, an external provider, or configuration?
- Is the application approaching resource limits?

This document covers internal application observability. It does not define how OpsPilot collects customer telemetry for investigations. That behavior is covered by `INTEGRATIONS_DESIGN.md`.

## 2. Design Principles

### 2.1 Observability by default

Important application operations should produce enough telemetry to understand their behavior without requiring temporary debugging changes.

### 2.2 Structured data

Logs and telemetry should use structured fields rather than relying on unstructured messages.

### 2.3 Correlation

Related operations should be traceable across API requests, background jobs, integrations, and AI provider calls.

### 2.4 Low overhead

Observability must not significantly affect application performance or become a source of instability.

### 2.5 Privacy by design

Internal telemetry must never expose customer credentials, AI API keys, or unrestricted customer telemetry content.

### 2.6 Operational independence

The application must remain functional if an optional external monitoring backend is temporarily unavailable.

### 2.7 Consistent instrumentation

API, Worker, integrations, and AI components should use consistent naming and telemetry conventions.

## 3. Observability Architecture

OpsPilot uses three complementary observability signals:

| Signal | Purpose | Primary use |
|---|---|---|
| Logs | Detailed application events | Troubleshooting and diagnostics |
| Metrics | Aggregated numerical measurements | Health, performance, capacity |
| Traces | Relationships between operations | Latency analysis and failure localization |

OpenTelemetry is the preferred instrumentation standard.

The initial implementation should use:

- `Microsoft.Extensions.Logging` for application logging.
- OpenTelemetry .NET SDK for metrics and tracing.
- OpenTelemetry-compatible exporters.
- Prometheus for metrics scraping in the local environment.
- Grafana for optional local visualization.
- Loki as an optional log aggregation backend.
- AWS CloudWatch for the hosted AWS demo where appropriate.

The application should not require Grafana or Loki to function.

### 3.1 Logical architecture

```mermaid
flowchart TB
    subgraph Application["OpsPilot Application"]
        API["ASP.NET Core API"]
        Worker["Background Worker"]
        Integrations["Integration Adapters"]
        AI["AI Provider Adapter"]
        Instrumentation["Logging, Metrics, Tracing"]
        
        API --> Instrumentation
        Worker --> Instrumentation
        Integrations --> Instrumentation
        AI --> Instrumentation
    end

    Instrumentation --> Logs["Log Output"]
    Instrumentation --> Metrics["Metrics Export"]
    Instrumentation --> Traces["Trace Export"]

    Logs --> Loki["Optional Loki"]
    Metrics --> Prometheus["Prometheus"]
    Traces --> TraceBackend["Optional Trace Backend"]

    Prometheus --> Grafana["Optional Grafana"]
    Loki --> Grafana
    TraceBackend --> Grafana
```

### 3.2 Process boundaries

API and Worker run as separate processes.

Each process must:

- Initialize its own telemetry providers.
- Expose process-specific resource attributes.
- Use consistent service naming.
- Generate and propagate trace context where applicable.
- Flush telemetry during graceful shutdown.

Suggested service names:

- `opspilot-api`
- `opspilot-worker`

Use a common service namespace such as `opspilot`.

## 4. Resource Attributes and Naming

Every telemetry signal should include a consistent set of resource attributes.

Recommended attributes:

| Attribute | Example | Description |
|---|---|---|
| `service.name` | `opspilot-api` | Process or service name |
| `service.namespace` | `opspilot` | Logical application namespace |
| `service.version` | `1.0.0` | Application version |
| `deployment.environment.name` | `development` | Deployment environment |
| `service.instance.id` | Generated identifier | Process instance |
| `host.name` | Runtime hostname | Host identifier, where appropriate |

Avoid adding high-cardinality or sensitive attributes.

Do not use the following as metric labels:

- User IDs.
- Workspace IDs.
- Investigation IDs.
- Job IDs.
- Integration URLs.
- Raw query strings.
- Exception messages.
- Customer-provided labels.

These values may be useful in logs or traces under controlled conditions, but must not create unbounded metric cardinality.

## 5. Logging Design

### 5.1 Logging framework

Use the built-in .NET logging abstractions:

```csharp
ILogger<T>
```

Application components should depend on `ILogger<T>` rather than a specific logging implementation.

A structured logging provider can be selected through dependency injection and configuration.

### 5.2 Log levels

Use the following conventions:

| Level | Intended use |
|---|---|
| Trace | Extremely detailed diagnostic information |
| Debug | Development diagnostics |
| Information | Normal application lifecycle and business events |
| Warning | Recoverable failures or unexpected conditions |
| Error | Failed operations requiring investigation |
| Critical | Severe failures threatening application availability |

Do not use Error for expected validation failures or ordinary user mistakes.

Do not use Information for every low-level operation.

### 5.3 Structured log fields

Prefer structured logging:

```csharp
logger.LogInformation(
    "Investigation {InvestigationId} was queued for processing",
    investigationId);
```

Avoid interpolated strings when structured fields are needed:

```csharp
logger.LogInformation(
    $"Investigation {investigationId} was queued");
```

Recommended fields where applicable:

- `TraceId`
- `SpanId`
- `RequestId`
- `JobId`
- `InvestigationId`
- `WorkspaceId`
- `IntegrationId`
- `Operation`
- `Provider`
- `DurationMs`
- `Outcome`
- `ErrorCode`

Only include identifiers when they are necessary for operational correlation and do not violate privacy requirements.

### 5.4 Required application events

The application should log important lifecycle events.

Examples include:

**Application lifecycle**
- Application started.
- Application stopping.
- Configuration validation failed.
- Database connection established or failed.
- Background worker started.
- Background worker stopped.

**Authentication and authorization**
- Authentication failures.
- Authorization failures.
- Rejected access to protected resources.
- Relevant security events.

Avoid logging authentication tokens, cookies, or credential material.

**Investigations**
- Investigation created.
- Investigation queued.
- Investigation started.
- Evidence collection completed.
- AI analysis started.
- AI analysis completed.
- Investigation completed.
- Investigation failed.
- Investigation cancelled.

**Integrations**
- Connection validation started.
- Connection validation completed.
- Provider request failed.
- Provider request timed out.
- Query execution completed.
- Partial collection detected.

**Background jobs**
- Job claimed.
- Job execution started.
- Job execution completed.
- Job execution failed.
- Job retry scheduled.
- Job lease expired.
- Job cancellation processed.

### 5.5 Sensitive data restrictions

Never log:

- Passwords.
- API keys.
- Access tokens.
- Refresh tokens.
- Database connection strings containing credentials.
- Encryption keys.
- Raw authentication headers.
- Full AI provider requests containing customer telemetry.
- Unrestricted raw logs or traces collected from customers.

Prefer metadata over content.

For example, log:

```json
{
  "event": "integration.query.completed",
  "provider": "prometheus",
  "durationMs": 145,
  "resultCount": 24,
  "outcome": "success"
}
```

Do not log the complete query response merely to make debugging easier.

### 5.6 Exception logging

Log exceptions with appropriate context.

Avoid logging the same exception repeatedly at every layer.

The layer responsible for handling an exception should normally decide whether it needs to be logged.

Expected exceptions should be mapped to meaningful error codes.

Avoid exposing internal exception details to API consumers.

### 5.7 Log retention

Log retention depends on the deployment environment.

For self-hosted installations:

- Operators control log storage and retention.
- Container logs should be compatible with standard Docker logging drivers.
- Optional Loki integration can provide centralized log storage.

For the hosted demo:

- Use AWS CloudWatch log groups.
- Configure retention explicitly.
- Avoid indefinite retention by default.

Application logging must not depend on unlimited local disk storage.

## 6. Metrics Design

Metrics provide aggregated measurements of application behavior.

Use OpenTelemetry metrics APIs.

Metric names should follow consistent conventions and include units where appropriate.

Avoid unnecessary custom metrics that duplicate existing runtime or infrastructure measurements.

### 6.1 API metrics

Recommended metrics:

| Metric | Type | Description |
|---|---|---|
| `opspilot.http.server.request.duration` | Histogram | HTTP request duration |
| `opspilot.http.server.active_requests` | UpDownCounter | Active HTTP requests |
| `opspilot.http.server.request.errors` | Counter | Failed HTTP requests |

Where practical, use standard ASP.NET Core and .NET runtime instrumentation instead of implementing duplicate measurements.

Useful dimensions:

- HTTP method.
- Route template.
- HTTP status code.
- Outcome.

Do not use raw request paths containing resource IDs as metric labels.

### 6.2 Investigation metrics

Recommended metrics:

| Metric | Type | Description |
|---|---|---|
| `opspilot.investigations.created` | Counter | Created investigations |
| `opspilot.investigations.completed` | Counter | Completed investigations |
| `opspilot.investigations.failed` | Counter | Failed investigations |
| `opspilot.investigations.duration` | Histogram | End-to-end investigation duration |
| `opspilot.investigations.active` | UpDownCounter | Active investigations |

Useful dimensions:

- Outcome.
- Investigation type, if multiple types exist.
- Environment.

Do not include investigation IDs or workspace IDs as metric dimensions.

### 6.3 Background job metrics

Background processing is critical to OpsPilot reliability.

Recommended metrics:

| Metric | Type | Description |
|---|---|---|
| `opspilot.jobs.enqueued` | Counter | Jobs added to the queue |
| `opspilot.jobs.started` | Counter | Jobs claimed for execution |
| `opspilot.jobs.completed` | Counter | Successfully completed jobs |
| `opspilot.jobs.failed` | Counter | Failed jobs |
| `opspilot.jobs.retried` | Counter | Jobs scheduled for retry |
| `opspilot.jobs.active` | UpDownCounter | Currently executing jobs |
| `opspilot.jobs.duration` | Histogram | Job execution duration |
| `opspilot.jobs.queue.wait_duration` | Histogram | Time between enqueue and execution |
| `opspilot.jobs.lease.expired` | Counter | Expired job leases |

Important operational questions:

- Is the queue growing?
- Are jobs waiting too long?
- Are workers processing jobs?
- Are retries increasing?
- Are leases expiring unexpectedly?
- Are jobs failing repeatedly?

### 6.4 Integration metrics

Recommended metrics:

| Metric | Type | Description |
|---|---|---|
| `opspilot.integration.requests` | Counter | Requests to external providers |
| `opspilot.integration.request.duration` | Histogram | Provider request duration |
| `opspilot.integration.request.errors` | Counter | Failed provider requests |
| `opspilot.integration.timeouts` | Counter | Provider request timeouts |
| `opspilot.integration.results` | Histogram | Number of returned records |

Useful dimensions:

- Provider.
- Operation.
- Outcome.
- Error category.

Never use provider URLs, query text, credentials, or customer-controlled labels as metric dimensions.

### 6.5 AI metrics

AI provider behavior must be observable without exposing prompt content.

Recommended metrics:

| Metric | Type | Description |
|---|---|---|
| `opspilot.ai.requests` | Counter | AI provider requests |
| `opspilot.ai.request.duration` | Histogram | AI provider request duration |
| `opspilot.ai.request.errors` | Counter | Failed AI requests |
| `opspilot.ai.tokens.input` | Counter | Reported input token usage |
| `opspilot.ai.tokens.output` | Counter | Reported output token usage |
| `opspilot.ai.response.validation.failures` | Counter | Invalid structured responses |
| `opspilot.ai.rate_limits` | Counter | Provider rate-limit responses |

Token metrics are optional when the provider exposes usage information.

Do not estimate token usage and present it as an exact provider measurement.

Useful dimensions:

- Provider.
- Model.
- Outcome.
- Error category.

Avoid including prompts, completions, API keys, or customer telemetry in metric attributes.

### 6.6 Database metrics

Monitor:

- Database connection failures.
- Connection pool saturation.
- Query duration.
- Transaction failures.
- Database operation errors.

Use existing .NET, EF Core, and database instrumentation where appropriate.

Avoid instrumenting every SQL statement with high-cardinality SQL text labels.

### 6.7 Runtime metrics

Collect standard runtime measurements where supported:

- CPU usage.
- Memory usage.
- Garbage collection.
- Thread pool behavior.
- Allocation rate.
- Exception count.
- Process uptime.

Runtime metrics are especially important for the Worker because large investigations and concurrent provider requests may create resource pressure.

### 6.8 Metric cardinality

Metric cardinality must remain bounded.

Before adding a metric dimension, consider:

- How many distinct values can it have?
- Can users influence those values?
- Does the dimension provide meaningful operational value?
- Could the same information be stored in a trace or structured log?

Never use arbitrary user-controlled strings as metric labels.

## 7. Distributed Tracing

Distributed tracing helps understand the lifecycle of operations across application components.

Use OpenTelemetry tracing.

### 7.1 Trace boundaries

A typical investigation should be traceable across the following operations:

```mermaid
flowchart TD
    A["Create Investigation API Request"]
    B["Persist Investigation"]
    C["Enqueue Background Job"]
    D["Worker Claims Job"]
    E["Collect Prometheus Metrics"]
    F["Collect Loki Logs"]
    G["Normalize and Persist Evidence"]
    H["Prepare AI Context"]
    I["Call AI Provider"]
    J["Validate AI Response"]
    K["Persist Investigation Result"]

    A --> B --> C --> D
    D --> E
    D --> F
    E --> G
    F --> G
    G --> H --> I --> J --> K
```

The implementation should create meaningful spans for these operations.

### 7.2 Recommended spans

Examples:

- `investigation.create`
- `investigation.process`
- `job.claim`
- `job.execute`
- `integration.query`
- `integration.normalize`
- `evidence.persist`
- `ai.context.prepare`
- `ai.provider.request`
- `ai.response.validate`
- `investigation.result.persist`

Use stable span names.

Do not include unique identifiers in span names.

### 7.3 Context propagation

Propagate trace context across supported boundaries.

For asynchronous jobs:

- Preserve the originating trace context or establish an explicit trace relationship.
- Persist the minimum context required for correlation.
- Restore the context when processing the job.
- Avoid keeping request-scoped objects alive in background processing.

For long-running or delayed jobs, consider starting a new trace and linking it to the originating trace instead of maintaining an artificially long parent-child trace.

The exact approach should be selected during implementation and documented in an ADR if it materially affects trace behavior.

### 7.4 External requests

Instrument HTTP calls to:

- Prometheus.
- Loki.
- AI providers.
- Other external services.

Useful span attributes:

- Provider name.
- Operation.
- HTTP method.
- HTTP status code.
- Error category.

Do not record authorization headers, secrets, or complete telemetry payloads.

### 7.5 Trace sampling

Sampling should be configurable.

For local development, a high sampling rate is useful.

For production-like environments, use a configurable sampling strategy to control cost and storage.

Do not assume that all traces will be retained.

Metrics and logs must remain useful even when traces are sampled.

## 8. Health Checks

Health checks expose whether the application can perform its expected responsibilities.

Use ASP.NET Core health check infrastructure.

### 8.1 Liveness

Liveness answers:

> Is this process alive and able to continue running?

It should not depend on every external provider being available.

Suggested endpoint:

```http
GET /health/live
```

A liveness failure indicates that the process is unhealthy enough to require restart or operator intervention.

### 8.2 Readiness

Readiness answers:

> Can this process accept its intended workload?

Suggested endpoint:

```http
GET /health/ready
```

For the API, readiness may depend on:

- Application initialization completed.
- Required database connectivity.
- Required configuration loaded.

For the Worker, readiness may depend on:

- Application initialization completed.
- Database connectivity.
- Job processing infrastructure initialized.

Optional AI or telemetry providers should not necessarily make the entire application unready.

Their availability should be reported separately.

### 8.3 Dependency health

Expose dependency status through appropriate diagnostics.

Examples:

- PostgreSQL connectivity.
- Prometheus connectivity.
- Loki connectivity.
- AI provider connectivity.

External integration health should generally be checked through explicit integration validation or controlled health operations.

Avoid making every application health request trigger expensive external queries.

### 8.4 Health response security

Health endpoints must not expose:

- Connection strings.
- Credentials.
- Internal network details.
- Full exception messages.
- Sensitive configuration values.

Detailed diagnostic information should remain available only to authorized operators.

### 8.5 Health checks and orchestration

Docker Compose and AWS deployment should use the appropriate health endpoints.

Liveness and readiness must not be treated as interchangeable.

A temporary external provider failure should not automatically restart a healthy API process.

## 9. Background Worker Observability

The Worker deserves explicit monitoring because it performs the main investigation processing workflow.

Monitor:

- Worker process availability.
- Active job count.
- Queue depth.
- Oldest queued job age.
- Job processing duration.
- Retry frequency.
- Lease expiration.
- Failed job count.
- Cancellation frequency.

### 9.1 Queue depth

Queue depth can be calculated from persisted job states.

Expose an aggregate metric rather than querying the database excessively.

The implementation should avoid turning metrics collection into a high-frequency database workload.

### 9.2 Stuck jobs

A job may become stuck because of:

- Worker crashes.
- External request hangs.
- Incorrect lease handling.
- Missing cancellation propagation.
- Unexpected database failures.

Track lease expiration and job age.

Provide enough information to identify jobs that exceed expected processing time.

### 9.3 Worker shutdown

During graceful shutdown:

1. Stop claiming new jobs.
2. Allow active work to complete within the configured shutdown window.
3. Propagate cancellation when the shutdown deadline is reached.
4. Release or allow expiration of leases safely.
5. Flush telemetry.

Do not mark unfinished jobs as successful.

## 10. Investigation-Level Diagnostics

Investigation diagnostics should explain how a result was produced.

The application should retain structured operational metadata for each investigation.

Suggested information:

- Investigation lifecycle timestamps.
- Collection stage outcomes.
- Provider names.
- Query durations.
- Number of records collected.
- Evidence counts.
- AI provider and model identifiers.
- AI request duration.
- AI token usage, when available.
- Validation outcome.
- Failure categories.

This information is distinct from customer telemetry evidence.

### 10.1 Stage-level outcomes

Each investigation stage should have a clear outcome.

Examples:

- `succeeded`
- `failed`
- `partial`
- `skipped`
- `cancelled`

Avoid representing all non-success outcomes as generic failures.

### 10.2 Diagnostic correlation

Investigation records should make it possible to locate relevant logs and traces.

Use correlation identifiers in controlled log and trace attributes.

Do not create metric labels from investigation identifiers.

### 10.3 User-facing diagnostics

The frontend may display safe operational information such as:

- Current investigation stage.
- Collection progress.
- Provider failures.
- Retry status.
- Completion time.
- General failure reason.

Do not expose internal stack traces, secrets, or infrastructure details to ordinary users.

## 11. Error Classification

Errors should be classified consistently across the application.

Suggested categories:

| Category | Examples |
|---|---|
| `validation` | Invalid request or query |
| `authentication` | Invalid credentials |
| `authorization` | Access denied |
| `configuration` | Missing or invalid settings |
| `dependency` | Database or provider unavailable |
| `timeout` | Operation exceeded its deadline |
| `rate_limit` | External provider rejected excessive requests |
| `resource_limit` | Query or payload limit exceeded |
| `ai_provider` | AI provider failure |
| `ai_validation` | Invalid AI response |
| `internal` | Unexpected application failure |

Use stable error codes in logs and application results.

Avoid exposing internal exception messages as public API error descriptions.

## 12. Alerting and Operational Signals

Alerting is primarily an operator responsibility.

OpsPilot should expose the signals needed to define alerts in Prometheus, CloudWatch, or another compatible monitoring platform.

### 12.1 Recommended operational alerts

| Alert | Possible condition | Why it matters |
|---|---|---|
| API unavailable | Readiness or liveness failure | Users cannot access the platform |
| High API error rate | Elevated server errors | Application regression |
| High API latency | Sustained request duration increase | Poor user experience |
| Database unavailable | Connection failures | Core application functionality affected |
| Queue backlog growing | Queue depth increasing continuously | Worker capacity problem |
| Oldest job too old | Queue wait duration exceeds threshold | Investigations delayed |
| High job failure rate | Repeated job failures | Processing instability |
| Lease expiration spike | Unexpected lease expiration | Worker reliability issue |
| AI provider failures | Elevated provider error rate | AI investigations affected |
| AI latency increase | Sustained provider latency | Investigation delays |
| Integration failure spike | Provider errors increasing | Incomplete investigations |
| Memory pressure | Sustained high memory usage | Risk of process instability |

Exact thresholds should be configurable and established using observed workloads.

Do not invent universal thresholds before performance characteristics are known.

### 12.2 Alert severity

Suggested severity levels:

- Critical: Core platform unavailable or data integrity at risk.
- Warning: Degraded functionality or growing operational risk.
- Informational: Expected maintenance or non-critical operational events.

Avoid alerting on every transient failure.

Alert fatigue makes monitoring less useful.

## 13. Local Development Environment

The local development environment should make internal observability easy to inspect.

Suggested optional services:

| Component | Purpose |
|---|---|
| Prometheus | Metrics scraping |
| Grafana | Dashboards |
| Loki | Log aggregation |
| OpenTelemetry Collector | Optional telemetry routing |
| Tempo or another trace backend | Optional trace storage |

These services should be optional or isolated in a dedicated Compose profile.

The core application must run without them.

### 13.1 Recommended local profiles

Possible Compose profiles:

- `core`: API, Worker, PostgreSQL.
- `observability`: Prometheus, Grafana, Loki.
- `demo`: Synthetic telemetry environment.

Avoid requiring every developer to run the full observability stack for ordinary backend development.

### 13.2 Development diagnostics

Development configuration may enable:

- Debug logging.
- Higher trace sampling.
- Detailed application diagnostics.
- Local dashboard access.

Never enable sensitive payload logging simply because the environment is local.

## 14. AWS Hosted Demo

The hosted demo should use AWS-native operational services where practical.

Recommended components:

| AWS service | Responsibility |
|---|---|
| CloudWatch Logs | Application log storage |
| CloudWatch Metrics | Infrastructure and application metrics |
| CloudWatch Alarms | Operational alerts |
| ECS Container Insights | Container-level monitoring, where enabled |
| AWS X-Ray or compatible tracing backend | Optional distributed tracing |
| CloudWatch Dashboards | Operational dashboards |

The exact tracing and telemetry export approach should be selected during AWS implementation.

Avoid deploying an entire self-managed observability stack to AWS unless it provides a clear benefit over managed services.

### 14.1 Hosted demo restrictions

The hosted demo uses synthetic telemetry only.

Internal observability must not accidentally capture or export:

- Customer credentials.
- External customer telemetry.
- AI prompts containing customer data.
- Sensitive integration configuration.

The hosted demo must have bounded log retention, metric usage, and resource consumption.

## 15. Configuration

Observability settings should be configurable.

Suggested configuration contract:

```json
{
  "Observability": {
    "ServiceName": "opspilot-api",
    "ServiceNamespace": "opspilot",
    "Environment": "development",
    "Logging": {
      "MinimumLevel": "Information",
      "IncludeScopes": true
    },
    "Metrics": {
      "Enabled": true,
      "PrometheusExporterEnabled": false
    },
    "Tracing": {
      "Enabled": true,
      "SamplingRatio": 1.0,
      "OtlpExporterEnabled": false,
      "OtlpEndpoint": null
    },
    "HealthChecks": {
      "DetailedErrorsEnabled": false
    }
  }
}
```

This is an illustrative configuration contract, not a finalized list of implemented settings.

Follow `CONFIGURATION.md` when introducing actual configuration keys.

### 15.1 Configuration requirements

- Telemetry export must be independently configurable.
- Export endpoints must be validated.
- Secrets must not be stored in ordinary configuration files.
- Sampling must be bounded between 0 and 1.
- Disabled exporters must not prevent application startup.
- Configuration errors must be reported without exposing secret values.

## 16. Performance and Reliability

Observability introduces its own resource costs.

The implementation must account for:

- Logging volume.
- Metric cardinality.
- Trace sampling.
- Export batching.
- Export timeouts.
- Memory buffering.
- Shutdown flushing.
- Backend unavailability.

### 16.1 Exporter failures

An unavailable telemetry backend must not normally cause application requests or investigations to fail.

Use bounded buffering and appropriate exporter timeouts.

Avoid unbounded in-memory queues.

Telemetry loss during backend outages may be acceptable, depending on the signal and environment. Application availability takes priority over non-critical telemetry delivery.

### 16.2 Avoid recursive instrumentation

Do not allow telemetry export failures to generate an unlimited stream of additional telemetry.

Exporter diagnostics should use controlled logging behavior.

### 16.3 Sampling and volume

Sampling and aggregation should be configurable according to deployment requirements.

Do not increase telemetry volume indefinitely to solve every diagnostic problem.

## 17. Security and Privacy

Internal observability data is itself sensitive operational information.

Apply the following controls:

- Restrict access to monitoring interfaces.
- Protect dashboards and log backends.
- Avoid exposing internal endpoints publicly.
- Apply retention policies.
- Redact sensitive fields.
- Avoid logging customer telemetry content.
- Avoid recording credentials in traces.
- Restrict access to detailed health information.
- Protect OTLP endpoints where they are reachable over a network.

Telemetry backends should not be treated as trusted secret stores.

The security requirements in `SECURITY.md` apply to all observability instrumentation.

## 18. Testing Strategy

Observability behavior should be tested without requiring a production monitoring backend.

### 18.1 Unit tests

Test:

- Metric recording for important application outcomes.
- Correct error classification.
- Redaction behavior.
- Stable event naming where applicable.
- Correct handling of optional telemetry configuration.

### 18.2 Integration tests

Test:

- Telemetry provider registration.
- Resource attributes.
- Trace context propagation.
- API request instrumentation.
- Worker instrumentation.
- Graceful shutdown and telemetry flushing where practical.

### 18.3 Security tests

Verify that:

- Credentials are never included in logs.
- Sensitive headers are not recorded.
- Customer telemetry is not accidentally exported as application diagnostics.
- Health endpoints do not expose secrets.
- User-controlled values cannot create unbounded metric cardinality.

### 18.4 Reliability tests

Test behavior when:

- The telemetry exporter is unavailable.
- The exporter times out.
- The application shuts down during active processing.
- The Worker crashes during a job.
- Metrics collection cannot access the database.

The application should remain operational when optional observability infrastructure is unavailable.

## 19. Implementation Priorities

Observability should be implemented incrementally.

### Phase 1: Essential instrumentation

Implement:

- Structured logging.
- Consistent service resource attributes.
- Request correlation.
- Basic API metrics.
- Basic Worker metrics.
- Health and readiness endpoints.
- Exception classification.

### Phase 2: Investigation instrumentation

Implement:

- Investigation lifecycle events.
- Integration request metrics.
- AI provider metrics.
- Investigation stage diagnostics.
- Background job lifecycle instrumentation.
- Trace propagation between API and Worker.

### Phase 3: Local observability stack

Add optional:

- Prometheus.
- Grafana.
- Loki.
- Trace backend.
- Basic dashboards.

### Phase 4: Hosted demo monitoring

Add:

- CloudWatch log groups.
- Retention policies.
- Application and infrastructure metrics.
- Operational alarms.
- Optional distributed tracing.

### Phase 5: Hardening

Review:

- Metric cardinality.
- Logging volume.
- Sensitive data exposure.
- Exporter failure behavior.
- Sampling.
- Resource overhead.
- Dashboard usefulness.

## 20. MVP Scope

### In scope

- Structured application logging.
- OpenTelemetry-compatible metrics and tracing.
- API and Worker instrumentation.
- Health and readiness checks.
- Investigation lifecycle diagnostics.
- Background job metrics.
- Integration and AI provider metrics.
- Optional local Prometheus and Grafana.
- CloudWatch logging for the hosted demo.

### Out of scope

- A full enterprise observability platform for OpsPilot itself.
- Advanced anomaly detection.
- Automated incident response.
- Custom metrics query language.
- Multi-region telemetry aggregation.
- Complex alert management UI.
- Long-term telemetry analytics.
- Dedicated observability SaaS offering.

## 21. Implementation Guidance for AI Coding Agents

Agents implementing observability must:

1. Inspect existing logging and telemetry dependencies.
2. Reuse existing .NET instrumentation where appropriate.
3. Avoid duplicate metrics and redundant spans.
4. Follow consistent naming conventions.
5. Keep telemetry attributes bounded and non-sensitive.
6. Instrument meaningful operations rather than every method.
7. Preserve application behavior when exporters are unavailable.
8. Add tests for important instrumentation and privacy guarantees.
9. Update `CONFIGURATION.md` when introducing configuration keys.
10. Update `DEPLOYMENT.md` when introducing deployment services or exporter requirements.

Do not introduce a monitoring backend dependency into core business logic.

Application components should depend on standard logging and instrumentation abstractions.

Do not introduce a large dashboard configuration before the underlying metrics and traces are stable.

## 22. Open Questions

The following decisions should be finalized during implementation:

- Should the MVP expose metrics through a Prometheus scrape endpoint, OTLP, or both?
- Should an OpenTelemetry Collector be part of the default local Compose environment?
- Which trace backend should be used locally?
- Should the hosted demo use AWS X-Ray or an OTLP-compatible managed backend?
- Which investigation diagnostics should be visible to ordinary workspace users?
- What are the appropriate default retention periods?
- Should application-level metrics be exposed through a dedicated internal endpoint?
- Which metrics require database aggregation versus in-memory instrumentation?

Do not block initial structured logging, health checks, and basic instrumentation on decisions about the full observability stack.

## 23. Official References

### OpenTelemetry

- OpenTelemetry: https://opentelemetry.io/
- OpenTelemetry .NET: https://opentelemetry.io/docs/languages/dotnet/
- OpenTelemetry Semantic Conventions: https://opentelemetry.io/docs/specs/semconv/

### .NET

- .NET logging: https://learn.microsoft.com/en-us/dotnet/core/extensions/logging
- .NET metrics: https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics
- .NET distributed tracing: https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing
- ASP.NET Core health checks: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks

### Prometheus and Grafana

- Prometheus: https://prometheus.io/docs/introduction/overview/
- Prometheus instrumentation practices: https://prometheus.io/docs/practices/instrumentation/
- Grafana: https://grafana.com/docs/grafana/latest/

### AWS

- Amazon CloudWatch: https://docs.aws.amazon.com/AmazonCloudWatch/latest/monitoring/WhatIsCloudWatch.html
- CloudWatch Container Insights: https://docs.aws.amazon.com/AmazonCloudWatch/latest/monitoring/ContainerInsights.html
- AWS X-Ray: https://docs.aws.amazon.com/xray/latest/devguide/aws-xray.html

---

## 24. Document Maintenance

This document describes the intended observability architecture.

Update it when:

- New telemetry signals are introduced.
- Metric naming conventions change.
- New exporters or backends are adopted.
- Retention or privacy requirements change.
- New operational dashboards or alerts become part of the supported deployment.

Keep the implementation aligned with `SECURITY.md`, `CONFIGURATION.md`, `DEPLOYMENT.md`, and `TESTING.md`.

The goal is to make OpsPilot observable without making observability itself a critical dependency for application availability.
