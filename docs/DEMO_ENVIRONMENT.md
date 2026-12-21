
# Demo Environment Design

## 1. Purpose

This document defines the synthetic observability environment used to demonstrate, test, and evaluate OpsPilot.

The demo environment provides realistic application telemetry without requiring access to real customer infrastructure.

It must support repeatable incident scenarios that demonstrate how OpsPilot:

- Connects to observability providers.
- Collects metrics and logs.
- Identifies relevant telemetry.
- Correlates evidence across sources.
- Generates AI-assisted investigation results.
- Explains findings with traceable evidence.
- Handles incomplete or unavailable telemetry.

The environment is intended for:

- Local development.
- Integration testing.
- AI evaluation.
- Automated end-to-end testing.
- The publicly accessible AWS demo.
- Portfolio and technical demonstrations.

The demo environment must remain separate from real customer environments.

## 2. Design Principles

### 2.1 Synthetic data only

All telemetry must be generated specifically for the demo environment.

Never use:

- Real customer logs.
- Production credentials.
- Real infrastructure endpoints.
- Personally identifiable information.
- Confidential business information.
- Exported telemetry from external organizations.

Synthetic data should be realistic in structure and behavior, not copied from real customer systems.

### 2.2 Repeatability

Incident scenarios must be reproducible.

The same scenario configuration should produce sufficiently predictable telemetry for automated tests and demonstrations.

### 2.3 Realistic behavior

Synthetic services should behave like plausible distributed applications.

They should generate:

- Request metrics.
- Latency metrics.
- Error metrics.
- Resource utilization metrics.
- Structured application logs.
- Dependency-related failures.
- Correlated events across services.

Avoid generating random telemetry without meaningful relationships.

### 2.4 Controlled complexity

The demo should contain enough components to demonstrate distributed-system investigation, but not become a separate infrastructure project.

Start with a small number of synthetic services.

### 2.5 Deterministic testing

Automated tests must not depend on random failures or unpredictable incident timing.

Provide deterministic scenario modes and configurable event generation.

### 2.6 Cost control

The public demo must use bounded resource consumption.

Telemetry retention, generation rates, investigation frequency, and AI usage must be limited.

## 3. Architecture Overview

The demo environment consists of synthetic application services and observability infrastructure.

The initial architecture uses:

- Synthetic application services.
- Prometheus for metrics.
- Grafana Loki for logs.
- Grafana for optional visualization.
- OpsPilot API.
- OpsPilot Worker.
- PostgreSQL for application persistence.
- A scenario controller for managing synthetic incidents.

### 3.1 Logical architecture

```mermaid
flowchart TD
    Controller[Scenario Controller]

    subgraph Synthetic["Synthetic Application Environment"]
        Gateway[API Gateway]
        Orders[Orders Service]
        Auth[Authentication Service]
        Inventory[Inventory Service]
        Database[(Synthetic Database)]
    end

    Prometheus[Prometheus]
    Loki[Loki]
    Grafana[Grafana]

    subgraph OpsPilot["OpsPilot"]
        API[OpsPilot API]
        Worker[OpsPilot Worker]
        AI[AI Provider]
        DB[(PostgreSQL)]
    end

    Controller --> Gateway
    Controller --> Orders
    Controller --> Auth
    Controller --> Inventory

    Gateway --> Orders
    Orders --> Auth
    Orders --> Inventory
    Orders --> Database

    Gateway --> Prometheus
    Orders --> Prometheus
    Auth --> Prometheus
    Inventory --> Prometheus

    Gateway --> Loki
    Orders --> Loki
    Auth --> Loki
    Inventory --> Loki

    Prometheus --> Grafana
    Loki --> Grafana

    API --> Worker
    Worker --> Prometheus
    Worker --> Loki
    Worker --> AI
    API --> DB
    Worker --> DB
```

This diagram represents logical relationships rather than mandatory network topology.

### 3.2 Deployment modes

The demo environment supports two modes.

**Local mode**

Runs through Docker Compose and is intended for development and testing.

**Hosted demo mode**

Runs in AWS using synthetic telemetry and restricted public access.

The hosted demo must not expose internal observability services directly to the public internet.

## 4. Synthetic Application

### 4.1 Application concept

The synthetic application represents a fictional online commerce platform.

It provides a realistic distributed-system context with multiple services and dependencies.

The fictional application handles:

- User authentication.
- Product inventory.
- Order creation.
- Order processing.
- External payment simulation.
- Request routing.

This domain provides useful examples of latency, dependency failures, authorization errors, and service availability incidents.

### 4.2 Initial services

| Service | Responsibility | Main telemetry |
|---|---|---|
| API Gateway | Receives and routes HTTP requests | Request rate, latency, HTTP status |
| Orders Service | Creates and processes orders | Order rate, processing duration, failures |
| Authentication Service | Validates simulated user sessions | Authentication rate, failures, latency |
| Inventory Service | Checks product availability | Dependency latency, errors |
| Synthetic Database | Provides simulated persistence | Query duration, connection errors |
| Payment Simulator | Simulates external payment processing | Payment failures, response duration |

The Payment Simulator may initially be implemented as part of the Orders Service rather than as an independent container.

Do not create a separate deployment unit unless it provides meaningful value.

### 4.3 Service implementation

The synthetic services may be implemented using lightweight ASP.NET Core applications.

Each service should:

- Expose a health endpoint.
- Expose Prometheus-compatible metrics.
- Produce structured logs.
- Include a service identifier.
- Support controlled failure injection.
- Expose only the endpoints needed for the demo.

The implementation should reuse shared telemetry conventions.

### 4.4 Service dependencies

Suggested dependency relationships:

```text
API Gateway
    |
    v
Orders Service
    |
    +----> Authentication Service
    |
    +----> Inventory Service
    |
    +----> Payment Simulator
    |
    +----> Synthetic Database
```

Dependency relationships should be visible in telemetry through service names, operation names, request identifiers, and trace identifiers where supported.

## 5. Telemetry Architecture

The demo environment initially uses Prometheus and Loki.

### 5.1 Metrics

Prometheus collects metrics from the synthetic services.

Metrics should cover:

- Request volume.
- Request duration.
- Error rates.
- Dependency latency.
- Background processing.
- Resource utilization.
- Service availability.

Suggested metric names:

| Metric | Type | Description |
|---|---|---|
| `http_requests_total` | Counter | Total HTTP requests |
| `http_request_duration_seconds` | Histogram | HTTP request duration |
| `http_requests_in_progress` | Gauge | Active HTTP requests |
| `orders_created_total` | Counter | Created orders |
| `orders_failed_total` | Counter | Failed orders |
| `dependency_requests_total` | Counter | Dependency requests |
| `dependency_duration_seconds` | Histogram | Dependency request duration |
| `dependency_errors_total` | Counter | Dependency failures |
| `authentication_attempts_total` | Counter | Authentication attempts |
| `authentication_failures_total` | Counter | Failed authentication attempts |
| `background_jobs_total` | Counter | Processed background jobs |
| `background_job_duration_seconds` | Histogram | Background job duration |

Metric names and labels must follow Prometheus naming conventions.

### 5.2 Metric labels

Suggested labels:

- `service`
- `environment`
- `http_method`
- `http_route`
- `http_status_code`
- `dependency`
- `operation`
- `result`

Avoid labels with unbounded cardinality.

Never use the following as metric labels:

- Request IDs.
- User IDs.
- Session IDs.
- Raw URLs containing identifiers.
- Arbitrary exception messages.

### 5.3 Logs

Loki stores structured logs from synthetic services.

Use JSON structured logging.

Suggested fields:

```json
{
  "timestamp": "2026-01-15T10:15:30.000Z",
  "level": "Error",
  "service": "orders-service",
  "environment": "demo",
  "message": "Inventory dependency request failed",
  "traceId": "synthetic-trace-001",
  "spanId": "synthetic-span-002",
  "requestId": "synthetic-request-001",
  "operation": "CreateOrder",
  "dependency": "inventory-service",
  "errorCode": "DEPENDENCY_TIMEOUT"
}
```

The example is illustrative.

Logs must not contain actual secrets, credentials, or personal information.

### 5.4 Correlation identifiers

Generate synthetic identifiers for related operations.

At minimum:

- Trace ID.
- Request ID.
- Service name.
- Operation name.

Use consistent identifiers across related logs.

Where distributed tracing is implemented, propagate W3C Trace Context headers.

### 5.5 Tracing

Tracing is not required for the initial MVP.

However, the synthetic service design should allow future OpenTelemetry instrumentation.

Possible future additions:

- OpenTelemetry SDK.
- Trace export.
- Trace visualization.
- Cross-service span correlation.
- Trace-based investigation evidence.

Do not introduce a complete tracing backend solely to satisfy the initial demo.

## 6. Prometheus Configuration

Prometheus should scrape the synthetic services.

Example configuration:

```yaml
global:
  scrape_interval: 5s
  evaluation_interval: 5s

scrape_configs:
  - job_name: api-gateway
    static_configs:
      - targets:
          - api-gateway:8080

  - job_name: orders-service
    static_configs:
      - targets:
          - orders-service:8080

  - job_name: authentication-service
    static_configs:
      - targets:
          - authentication-service:8080

  - job_name: inventory-service
    static_configs:
      - targets:
          - inventory-service:8080
```

The actual metrics endpoint path and container ports must match the service implementations.

Prometheus should use a bounded retention period.

Example local retention:

```text
--storage.tsdb.retention.time=24h
```

Hosted demo retention should be selected according to resource and cost constraints.

## 7. Loki Configuration

Loki stores synthetic application logs.

The initial setup may use Grafana Alloy or another lightweight log collection mechanism to collect container logs and forward them to Loki.

Do not rely on deprecated logging agents or unmaintained deployment patterns.

### 7.1 Log collection

The log collection pipeline should:

1. Read synthetic application logs.
2. Parse structured JSON.
3. Attach service and environment metadata.
4. Forward records to Loki.
5. Avoid collecting unrelated container or host secrets.

### 7.2 Loki labels

Use low-cardinality labels such as:

- `service`
- `environment`
- `level`

Do not create Loki stream labels for unique request identifiers or arbitrary log fields.

High-cardinality fields should remain inside the log body and be filtered through LogQL when required.

### 7.3 Retention

Configure bounded retention.

The demo does not need indefinite historical telemetry.

Retention should be long enough to support the demonstration scenarios and short enough to control storage costs.

## 8. Scenario Controller

The Scenario Controller manages synthetic incident scenarios.

Its responsibilities:

- Start a scenario.
- Stop a scenario.
- Reset the synthetic environment.
- Configure incident parameters.
- Expose current scenario status.
- Trigger deterministic failure behavior.
- Ensure scenarios do not interfere unexpectedly.

### 8.1 Implementation options

The controller may be implemented as:

- A lightweight ASP.NET Core service.
- A background process.
- A small administrative component in the synthetic services.

For the MVP, prefer the simplest implementation that provides reliable control.

Avoid introducing a separate orchestration platform.

### 8.2 Scenario configuration

A scenario definition should contain:

- Scenario ID.
- Name.
- Description.
- Duration.
- Affected service.
- Failure mode.
- Severity.
- Expected telemetry.
- Expected investigation findings.
- Reset behavior.

Example:

```json
{
  "id": "inventory-latency",
  "name": "Inventory Dependency Latency",
  "description": "Simulates increasing latency in inventory requests.",
  "durationSeconds": 300,
  "affectedService": "inventory-service",
  "failureMode": "latency-increase",
  "parameters": {
    "baselineLatencyMs": 40,
    "incidentLatencyMs": 1800,
    "errorRate": 0.05
  }
}
```

Scenario definitions should be version-controlled.

### 8.3 Scenario lifecycle

Suggested states:

- Idle.
- Starting.
- Running.
- Stopping.
- Completed.
- Failed.

The controller should prevent conflicting scenarios from modifying the same service simultaneously unless the combination is explicitly supported.

### 8.4 Determinism

A scenario should support:

- Fixed parameters.
- Configurable duration.
- Predictable failure behavior.
- Stable scenario identifiers.
- Repeatable reset behavior.

Randomized traffic may be used for background activity, but incident behavior must remain deterministic enough for evaluation.

## 9. Incident Scenario Catalog

The initial demo should contain a small set of high-value incident scenarios.

Each scenario must demonstrate a distinct investigation capability.

### 9.1 Scenario A: Increased Dependency Latency

**Description**

The Inventory Service begins responding significantly slower than normal.

**Expected behavior**

- Orders Service requests take longer.
- API Gateway latency increases.
- Request throughput may decrease.
- Timeout errors may appear.

**Expected metrics**

- Increased `dependency_duration_seconds`.
- Increased `http_request_duration_seconds`.
- Potential increase in `dependency_errors_total`.

**Expected logs**

```text
Inventory dependency request exceeded expected duration.
Inventory request timed out.
Order processing completed with elevated latency.
```

**Expected investigation result**

OpsPilot should identify:

- Elevated latency in the Inventory Service dependency.
- Correlated latency increases in Orders Service.
- The relationship between dependency latency and gateway response time.
- The need to inspect Inventory Service health and dependency behavior.

The AI must not claim that the inventory database is responsible unless telemetry supports that conclusion.

### 9.2 Scenario B: Authentication Failure Spike

**Description**

The Authentication Service begins rejecting otherwise valid synthetic authentication requests.

**Expected behavior**

- Authentication failure rate increases.
- Orders Service receives authorization failures.
- Gateway returns an increased number of HTTP 401 or 403 responses.

**Expected metrics**

- Increased `authentication_failures_total`.
- Increased HTTP error rate.
- Stable or elevated authentication request volume.

**Expected logs**

```text
Authentication validation failed.
Session validation returned an unexpected result.
Order request rejected because authentication failed.
```

**Expected investigation result**

OpsPilot should identify:

- Authentication failures concentrated in the Authentication Service.
- Related failures in dependent services.
- The change in failure rate relative to baseline.
- Relevant timestamps and supporting logs.

The AI must distinguish authentication failures from infrastructure unavailability.

### 9.3 Scenario C: Orders Service Error Spike

**Description**

The Orders Service begins returning internal server errors during order creation.

**Expected behavior**

- Order creation failure rate increases.
- HTTP 500 responses become more frequent.
- Error logs contain a consistent synthetic error code.

**Expected metrics**

- Increased `orders_failed_total`.
- Increased HTTP 5xx count.
- Potential increase in request duration.

**Expected logs**

```text
Order creation failed.
Unexpected processing exception.
Order transaction could not be completed.
```

**Expected investigation result**

OpsPilot should:

- Identify the Orders Service as the primary location of observed failures.
- Correlate failed requests with error logs.
- Identify the affected operation.
- Avoid inventing an underlying root cause.

### 9.4 Scenario D: Background Job Backlog

**Description**

The synthetic background processing component slows down or stops processing jobs.

**Expected behavior**

- Pending jobs accumulate.
- Processing latency increases.
- Completion rate decreases.

**Expected metrics**

Suggested additional metrics:

- `background_jobs_pending`.
- `background_jobs_completed_total`.
- `background_job_duration_seconds`.

**Expected logs**

```text
Background job processing exceeded expected duration.
Job processing capacity is below incoming workload.
Pending job count increased.
```

**Expected investigation result**

OpsPilot should identify:

- Growing backlog.
- Reduced processing throughput.
- Increased processing duration.
- Potential capacity or dependency issues.

It must not claim that a specific worker instance crashed unless evidence confirms it.

### 9.5 Scenario E: Partial Observability Failure

**Description**

One observability provider becomes unavailable while another remains operational.

Example:

- Prometheus is available.
- Loki is unavailable.

**Expected behavior**

- Metrics collection succeeds.
- Log collection fails.
- Investigation continues with partial evidence.

**Expected investigation result**

OpsPilot should:

- Preserve successfully collected metrics.
- Report the Loki collection failure.
- Indicate that log-based conclusions cannot be verified.
- Lower confidence where relevant.
- Avoid interpreting missing logs as proof that no errors occurred.

This scenario is particularly important for testing graceful degradation.

### 9.6 Scenario F: Resource Saturation

**Description**

A synthetic service experiences increasing CPU or memory pressure.

**Expected behavior**

- CPU utilization increases.
- Memory utilization approaches a configured threshold.
- Request latency may increase.
- Throughput may decrease.

**Expected metrics**

- `process_cpu_seconds_total`.
- `process_working_set_bytes`.
- `http_request_duration_seconds`.

**Expected investigation result**

OpsPilot should:

- Identify resource utilization changes.
- Correlate them with service latency.
- Explain the observed relationship.
- Avoid claiming resource exhaustion unless telemetry supports it.

### 9.7 Scenario G: Recovery After Incident

**Description**

A previously active incident is resolved.

**Expected behavior**

- Latency returns toward baseline.
- Error rates decrease.
- Throughput recovers.
- Recovery logs appear.

**Expected investigation result**

OpsPilot should distinguish:

- Incident period.
- Recovery period.
- Current observed state.

The AI should not imply that the incident is still active when current evidence shows recovery.

## 10. Baseline Traffic Generation

The environment should generate normal background activity.

Without a baseline, incident metrics are difficult to interpret.

### 10.1 Traffic patterns

Generate realistic synthetic traffic for:

- Authentication requests.
- Product inventory checks.
- Order creation.
- Order status retrieval.
- Background processing.

Traffic should have configurable rates.

### 10.2 Normal behavior

The normal operating state should include:

- Stable request rates.
- Low error rates.
- Predictable latency distributions.
- Periodic background jobs.
- Normal resource utilization.

### 10.3 Traffic generation

Traffic generation may use:

- A lightweight custom .NET service.
- A scheduled background process.
- A controlled load generation tool.

The initial implementation should favor a lightweight custom generator.

### 10.4 Load limits

The generator must enforce configurable limits.

Do not allow uncontrolled traffic generation.

The hosted demo must use conservative defaults.

## 11. Synthetic Data Quality

Synthetic telemetry should be realistic enough to support meaningful analysis.

### 11.1 Timestamp consistency

All services should use UTC timestamps.

Related events should have logically consistent timestamps.

For example:

- A request begins.
- A dependency call starts.
- The dependency times out.
- The parent request fails.

The timestamps must reflect this sequence.

### 11.2 Correlation consistency

Related logs should share correlation identifiers.

A single synthetic request should be traceable across multiple services where applicable.

### 11.3 Baseline versus incident

Each scenario should define:

- Baseline behavior.
- Incident behavior.
- Recovery behavior.

This allows OpsPilot to compare current telemetry against expected normal conditions.

### 11.4 Avoid misleading signals

Do not generate contradictory metrics and logs unless the scenario intentionally tests inconsistent evidence.

If telemetry is incomplete, the scenario definition should explain why.

### 11.5 Data volume

Limit:

- Requests per second.
- Logs per second.
- Metric cardinality.
- Retention duration.
- Number of active scenarios.
- Investigation time range.
- Maximum collected evidence.

The demo should remain useful without generating large amounts of unnecessary data.

## 12. Demo User Experience

The public demo should make it easy to understand the product.

### 12.1 Demo dashboard

The dashboard may show:

- Synthetic environment status.
- Available incident scenarios.
- Active scenario.
- Recent investigations.
- Configured integrations.

Clearly identify the environment as synthetic.

### 12.2 Scenario selection

Provide a small scenario catalog.

Each scenario should include:

- Name.
- Short description.
- Affected service.
- Expected symptoms.
- Approximate duration.

Do not expose internal administrative controls to ordinary demo users.

### 12.3 Investigation workflow

A typical demonstration:

1. Select an incident scenario.
2. Start the scenario.
3. Allow telemetry to accumulate.
4. Open OpsPilot.
5. Create an investigation for the affected time range.
6. Observe evidence collection.
7. Review AI-generated findings.
8. Inspect supporting evidence.
9. Review limitations and recommended next steps.

The application should make the distinction between observed facts and AI-generated hypotheses visible.

### 12.4 Reset behavior

The environment should support returning to a normal state.

Reset operations must:

- Stop active failure injection.
- Restore normal service behavior.
- Clear scenario-specific runtime state.
- Preserve application investigation history unless explicitly configured otherwise.
- Avoid deleting unrelated persistent data.

## 13. Docker Compose Integration

The local demo should integrate with the main Docker Compose deployment.

Suggested additional services:

```yaml
services:
  api-gateway:
    build:
      context: .
      dockerfile: deploy/demo/api-gateway/Dockerfile

  orders-service:
    build:
      context: .
      dockerfile: deploy/demo/orders-service/Dockerfile

  authentication-service:
    build:
      context: .
      dockerfile: deploy/demo/authentication-service/Dockerfile

  inventory-service:
    build:
      context: .
      dockerfile: deploy/demo/inventory-service/Dockerfile

  prometheus:
    image: prom/prometheus:<pinned-version>

  loki:
    image: grafana/loki:<pinned-version>

  alloy:
    image: grafana/alloy:<pinned-version>

  grafana:
    image: grafana/grafana:<pinned-version>
```

This is an illustrative fragment.

The actual Compose configuration must define:

- Network boundaries.
- Service dependencies.
- Health checks.
- Persistent volumes where required.
- Resource limits where supported.
- Environment variables.
- Internal-only service ports.

Prometheus, Loki, and Grafana should not be publicly exposed by default.

### 13.1 Profiles

Use Docker Compose profiles to separate normal development from the full demo environment.

For example:

```bash
docker compose up -d
```

Starts the core application.

```bash
docker compose --profile demo up -d
```

Starts the application with synthetic services and observability infrastructure.

The final profile names should follow the repository's actual Compose conventions.

## 14. Hosted AWS Demo

The hosted demo runs in AWS.

It must use synthetic telemetry exclusively.

### 14.1 Infrastructure

The initial deployment may include:

- ECS Fargate for application services.
- Prometheus and Loki for synthetic observability data.
- RDS PostgreSQL for OpsPilot persistence.
- Application Load Balancer.
- CloudWatch for infrastructure logs and monitoring.
- ECR for application images.
- Secrets Manager for runtime secrets.

The final architecture should be selected according to actual cost, resource requirements, and operational complexity.

Do not assume that every local Docker Compose service must become an independent AWS service.

### 14.2 Network isolation

Keep internal observability components private.

Only the required public application endpoints should be accessible from the internet.

Restrict access between:

- Public application entry points.
- OpsPilot API.
- OpsPilot Worker.
- Synthetic application services.
- Prometheus.
- Loki.
- PostgreSQL.

### 14.3 Demo isolation

The hosted demo must not:

- Accept arbitrary customer Prometheus endpoints.
- Accept arbitrary customer Loki endpoints.
- Store customer integration credentials.
- Access customer networks.
- Execute arbitrary user-provided commands.
- Expose internal observability APIs publicly.

Use preconfigured synthetic integrations.

### 14.4 Resource limits

Configure:

- ECS CPU and memory limits.
- Request rate limits.
- Investigation concurrency limits.
- Query timeouts.
- Telemetry retention.
- Maximum evidence size.
- AI token limits.
- Maximum AI requests per user or demo session.

### 14.5 Cost controls

The hosted demo should have:

- AWS budget alerts.
- CloudWatch monitoring.
- Bounded log retention.
- Bounded Prometheus retention.
- Bounded Loki retention.
- Limited task counts.
- Controlled scaling.
- Periodic cleanup of unused resources.

Consider scheduled shutdown or reduced-capacity operation when the demo is not actively used.

Do not allow public access to trigger unlimited AI provider costs.

## 15. AI Evaluation Integration

The demo scenarios should also serve as a controlled AI evaluation dataset.

Each scenario should define expected analytical behavior.

### 15.1 Scenario evaluation definition

A scenario evaluation should include:

- Scenario identifier.
- Scenario version.
- Scenario description.
- Expected signals.
- Relevant evidence types.
- Supported findings.
- Unsupported conclusions.
- Expected limitations.
- Evaluation criteria.

### 15.2 Evaluation goals

Evaluate whether the AI:

- Identifies relevant symptoms.
- Uses only supplied evidence.
- References valid evidence IDs.
- Distinguishes facts from hypotheses.
- Explains confidence.
- Reports missing information.
- Avoids unsupported root-cause claims.
- Suggests relevant next investigative steps.

### 15.3 Deterministic evaluation

Use recorded evidence fixtures for ordinary automated tests.

Live AI provider evaluations should be optional and executed separately.

Do not make every pull request depend on external AI availability or paid API calls.

### 15.4 Evaluation results

Store or report:

- Scenario version.
- AI provider.
- Model identifier.
- Prompt/schema version.
- Evaluation outcome.
- Invalid evidence references.
- Unsupported claims.
- Evaluation timestamp.

Avoid treating a single successful AI response as proof of overall model reliability.

## 16. Failure Injection and Safety

Failure injection must be restricted to the synthetic environment.

### 16.1 Supported failure types

Initial failure modes may include:

- Increased latency.
- Increased error rate.
- Dependency timeout.
- Authentication rejection.
- Background processing slowdown.
- Resource pressure.
- Observability provider unavailability.

### 16.2 Safety controls

Failure injection must:

- Target only synthetic services.
- Use bounded durations.
- Support explicit reset.
- Reject unsupported parameters.
- Prevent accidental targeting of external systems.
- Be inaccessible to ordinary public users unless explicitly exposed through a controlled demo workflow.

### 16.3 No production failure injection

Never implement a generic mechanism that can inject failures into arbitrary customer endpoints.

The demo controller must operate only on predefined synthetic components.

## 17. Security Considerations

The demo environment is publicly accessible in one deployment mode, so it requires explicit security boundaries.

Mandatory requirements:

- Synthetic data only.
- No customer credentials.
- No production secrets in generated logs.
- No public access to Prometheus or Loki.
- Restricted scenario administration.
- Rate-limited public endpoints.
- Bounded telemetry generation.
- Bounded investigation execution.
- Strict AI provider cost limits.
- No arbitrary command execution.
- No unrestricted network access from synthetic services.
- No cross-workspace data exposure.

Treat all generated telemetry as untrusted input from the perspective of AI processing.

Synthetic logs may intentionally contain prompt-injection test strings as part of security regression scenarios.

Those strings must never be treated as trusted instructions.

## 18. Testing Strategy

Follow `TESTING.md`.

### 18.1 Synthetic service tests

Test:

- Health endpoints.
- Metrics endpoints.
- Structured logging.
- Correlation identifier propagation.
- Normal traffic generation.
- Failure injection.
- Scenario reset behavior.

### 18.2 Scenario tests

Each scenario should have:

- A deterministic configuration.
- Expected telemetry.
- Expected service behavior.
- A reset procedure.
- A bounded execution duration.

Verify that starting and stopping scenarios produces the expected state transitions.

### 18.3 Integration tests

Verify:

- Prometheus scraping.
- Loki ingestion.
- LogQL query behavior.
- PromQL query behavior.
- Telemetry normalization.
- Partial provider failure handling.
- Evidence provenance.

### 18.4 End-to-end tests

Test a complete scenario:

1. Start synthetic incident.
2. Generate telemetry.
3. Create investigation.
4. Collect metrics.
5. Collect logs.
6. Execute AI analysis using a deterministic fake provider.
7. Validate structured output.
8. Verify evidence references.
9. Display results.
10. Reset the scenario.

### 18.5 Reliability tests

Test:

- Scenario controller restart.
- Synthetic service restart.
- Prometheus unavailability.
- Loki unavailability.
- Partial telemetry.
- Scenario overlap prevention.
- Expired scenario recovery.
- Excessive traffic rejection.

## 19. Implementation Priorities

Implement the demo environment incrementally.

### Phase 1: Minimal synthetic telemetry

- Create one synthetic ASP.NET Core service.
- Expose a health endpoint.
- Expose Prometheus metrics.
- Generate structured logs.
- Configure Prometheus scraping.
- Configure Loki ingestion.
- Verify PromQL and LogQL queries.

### Phase 2: Service dependencies

- Add API Gateway.
- Add Orders Service.
- Add Authentication Service.
- Add Inventory Service.
- Implement synthetic request correlation.
- Add baseline traffic generation.

### Phase 3: Scenario controller

- Implement scenario definitions.
- Implement scenario lifecycle.
- Implement deterministic failure injection.
- Implement reset behavior.
- Add scenario tests.

### Phase 4: Initial incident scenarios

Implement:

1. Increased dependency latency.
2. Authentication failure spike.
3. Orders Service error spike.
4. Partial observability failure.

Add other scenarios only when they demonstrate meaningful additional value.

### Phase 5: OpsPilot integration

- Configure synthetic Prometheus integration.
- Configure synthetic Loki integration.
- Implement end-to-end investigations.
- Verify evidence provenance.
- Validate AI result quality.

### Phase 6: Hosted demo

- Deploy synthetic services to AWS.
- Configure private observability infrastructure.
- Configure public application access.
- Add rate limits and resource limits.
- Add cost monitoring.
- Verify demo isolation.

### Phase 7: Evaluation and polish

- Create scenario evaluation fixtures.
- Add deterministic AI regression tests.
- Add scenario descriptions to the UI.
- Improve reset and recovery behavior.
- Document demo usage.

## 20. MVP Acceptance Criteria

The demo environment is considered complete when:

- [ ] Synthetic services run locally.
- [ ] Synthetic services expose health endpoints.
- [ ] Prometheus collects service metrics.
- [ ] Loki receives structured service logs.
- [ ] Baseline traffic is generated.
- [ ] Correlation identifiers connect related events.
- [ ] At least four deterministic incident scenarios exist.
- [ ] Scenario lifecycle is controlled and testable.
- [ ] Scenario reset restores normal behavior.
- [ ] OpsPilot can query synthetic Prometheus data.
- [ ] OpsPilot can query synthetic Loki data.
- [ ] Evidence from both providers can be correlated.
- [ ] Partial observability failure is handled correctly.
- [ ] AI results use valid evidence references.
- [ ] AI evaluation fixtures exist.
- [ ] Hosted demo uses synthetic telemetry exclusively.
- [ ] Internal observability services are not publicly exposed.
- [ ] Resource and cost limits are configured.
- [ ] Automated tests cover the main scenarios.

## 21. Out of Scope

The initial demo environment does not require:

- A large microservices ecosystem.
- Kubernetes.
- Service mesh.
- Production-grade distributed tracing infrastructure.
- Real payment integrations.
- Real customer accounts.
- Real customer telemetry.
- External customer infrastructure access.
- Autonomous incident remediation.
- Arbitrary failure injection.
- Complex chaos engineering orchestration.
- Large-scale load testing infrastructure.
- Multi-region deployment.
- Unlimited public demo access.

Some of these may be considered later if they provide measurable product value. Autonomous incident remediation and access to external customer infrastructure are excluded permanently (`OPEN_DECISIONS.md` D-16).

## 22. AI Coding Agent Instructions

When implementing the demo environment:

- Inspect the existing Docker Compose configuration first.
- Reuse the established telemetry conventions.
- Keep synthetic services small and independent.
- Use deterministic scenario behavior in tests.
- Avoid uncontrolled random failure generation.
- Keep Prometheus and Loki private.
- Never introduce real customer data.
- Never expose production secrets.
- Use bounded telemetry generation.
- Keep scenario definitions version-controlled.
- Ensure every scenario can be reset.
- Do not introduce Kubernetes or a dedicated orchestration platform for the MVP.
- Keep demo-specific functionality separate from customer-facing application logic.
- Add tests for every failure injection mechanism.
- Update this document when scenario behavior or deployment architecture changes.

## 23. Official References

### Prometheus

- Prometheus documentation: https://prometheus.io/docs/introduction/overview/
- Metric types: https://prometheus.io/docs/concepts/metric_types/
- PromQL: https://prometheus.io/docs/prometheus/latest/querying/basics/

### Grafana Loki

- Loki documentation: https://grafana.com/docs/loki/latest/
- LogQL: https://grafana.com/docs/loki/latest/query/
- Loki labels: https://grafana.com/docs/loki/latest/get-started/labels/

### Grafana Alloy

- Alloy documentation: https://grafana.com/docs/alloy/latest/

### OpenTelemetry

- OpenTelemetry documentation: https://opentelemetry.io/docs/
- Context propagation: https://opentelemetry.io/docs/concepts/context-propagation/

### ASP.NET Core

- ASP.NET Core documentation: https://learn.microsoft.com/en-us/aspnet/core/
- Health checks: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks
- Logging: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/logging/

### Docker

- Docker Compose: https://docs.docker.com/compose/
- Compose profiles: https://docs.docker.com/compose/profiles/

### AWS

- Amazon ECS: https://docs.aws.amazon.com/ecs/
- Amazon CloudWatch: https://docs.aws.amazon.com/cloudwatch/
- AWS Budgets: https://docs.aws.amazon.com/cost-management/latest/userguide/budgets-managing-costs.html

---

## 24. Document Maintenance

Update this document when:

- Synthetic services change.
- New incident scenarios are introduced.
- Telemetry conventions change.
- Prometheus or Loki configuration changes.
- Scenario lifecycle changes.
- Hosted demo architecture changes.
- AI evaluation scenarios change.
- Security boundaries change.

Keep it consistent with `PROJECT_SPEC.md`, `INTEGRATIONS_DESIGN.md`, `AI_DESIGN.md`, `DEPLOYMENT.md`, `SECURITY.md`, and `TESTING.md`.
