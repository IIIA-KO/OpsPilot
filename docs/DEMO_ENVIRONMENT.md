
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
- OpsPilot API.
- OpsPilot Worker.
- PostgreSQL for application persistence.
- A scenario controller for managing synthetic incidents.

### 3.1 Logical architecture

```mermaid
flowchart LR
    Visitor[Visitor] --> API[OpsPilot API]
    API -- "state, start an incident" --> Shop["Sample shop: six services and the scenario controller"]
    Shop -- "scraped by" --> Prometheus[Prometheus]
    Shop -- "sends logs to" --> Loki[Loki]
    API --> DB[(PostgreSQL)]
    Worker[OpsPilot Worker] --> DB
    Worker --> Prometheus
    Worker --> Loki
    Worker --> AI[AI provider]
```

This diagram represents logical relationships rather than mandatory network topology.

### 3.2 Deployment modes

The demo environment supports two modes. The public demo itself is either recorded or live (§12).

**Local mode**

Runs through Docker Compose and is intended for development and testing.

**Hosted demo mode**

Runs in AWS as a recorded demo with restricted public access.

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

### 4.2 Services

One program, `deploy/demo/telemetry`, plays the whole shop (D-50). Each service has its own metrics, log lines and durations, as if it ran alone.

| Service | What it does |
|---|---|
| `api-gateway` | Receives every request of a customer |
| `orders-service` | Creates and shows orders |
| `authentication-service` | Checks the session of a customer |
| `inventory-service` | Shows products and reserves stock |
| `payment-service` | Charges the card through an outside card provider |
| `order-processor` | Sends order confirmations from a queue through an outside mail provider |

The database, the card provider and the mail provider are dependencies. They appear in the `dependency` label, not as services.

### 4.3 How a request runs

```text
api-gateway
  +-- orders-service
  |     +-- authentication-service
  |     +-- inventory-service --- database
  |     +-- payment-service ----- card provider
  |     +-- database
  |     +-- queue --- order-processor --- mail provider
  +-- inventory-service
  +-- order-processor (status of a confirmation)
```

A request has one trace ID in all services, also in the confirmation that is sent later. The duration of a caller includes the services it calls, and a caller fails after the service it called.

The traffic comes from a seeded calculation without a clock (`TrafficEngine`), so a test can play minutes of traffic at once and always gets the same result.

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

The metrics of the sample shop:

| Metric | Type | Description |
|---|---|---|
| `http_requests_total` | Counter | Total HTTP requests |
| `http_request_duration_seconds` | Histogram | HTTP request duration |
| `http_requests_in_progress` | Gauge | Active HTTP requests |
| `orders_created_total` | Counter | Created orders |
| `orders_failed_total` | Counter | Failed orders |
| `dependency_duration_seconds` | Histogram | Dependency request duration |
| `dependency_errors_total` | Counter | Dependency failures |
| `background_jobs_total` | Counter | Processed background jobs |
| `background_job_duration_seconds` | Histogram | Background job duration |
| `background_jobs_pending` | Gauge | Confirmations waiting in the queue |
| `process_cpu_seconds_total` | Counter | CPU time |
| `process_working_set_bytes` | Gauge | Memory in use |

OpsPilot itself asks for the request rate, the share of `5xx` answers and the 95th percentile of the duration. The other metrics are for a person who looks into Prometheus.

Metric names and labels must follow Prometheus naming conventions.

### 5.2 Metric labels

The labels are `service`, `method`, `route`, `status` and `dependency`. The error rate of OpsPilot needs the name `status` (`INTEGRATIONS_DESIGN.md`), so it must not be renamed.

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

The labels in Loki are `service`, `level` and `environment`. The line itself is JSON:

```json
{
  "message": "Timed out after 5000 ms waiting for a database connection: all 20 connections of the pool are in use",
  "operation": "ReserveStock",
  "route": "POST /reservations",
  "status": 503,
  "durationMs": 5021,
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "spanId": "00f067aa0ba902b7",
  "errorCode": "DB_POOL_TIMEOUT",
  "exception": "Npgsql.NpgsqlException: The connection pool has been exhausted"
}
```

Only the service that sees the cause writes at the level `error`; its callers write `warn`. A repeated failure is an `error` at most once in 10 seconds and says how many were left out (`similarSinceLast`). So an investigated time range has fewer than 90 error lines and a collection does not cut them off.

Logs must not contain actual secrets, credentials, or personal information.

### 5.4 Correlation identifiers

Generate synthetic identifiers for related operations.

At minimum:

- Trace ID.
- Span ID.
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

Prometheus scrapes the sample shop as one target every 5 seconds (`deploy/demo/prometheus.yaml`). The label `service` tells the six services apart, not the target.

Prometheus should use a bounded retention period.

Example local retention:

```text
--storage.tsdb.retention.time=24h
```

Hosted demo retention should be selected according to resource and cost constraints.

## 7. Loki Configuration

Loki stores synthetic application logs.

### 7.1 Log collection

The sample shop sends its log lines directly to Loki, in one request per half second (D-51). There is no collector and no access to the Docker socket. When Loki does not answer, the lines are lost and the shop writes a warning to its own console.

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

### 8.1 Where it lives

The controller is part of the sample shop program and keeps its state in memory. A restart ends the incident; stored investigations stay.

In the public demo it answers only inside the demo network, and only the OpsPilot API calls it. `docker-compose.dev.yml` publishes it on `127.0.0.1:8090` for a developer:

| Request | Answer |
|---|---|
| `GET /incidents` | The catalogue, the current or last run, the numbers of the last minute and the newest error lines |
| `POST /incidents/{id}/start` | Starts an incident; `404` for an unknown ID, `409` while another one runs or the quiet time has not passed |
| `POST /incidents/stop` | Ends the incident, for the operator and tests |

A request has no parameters besides the ID, so nobody can shape a failure.

### 8.2 Catalogue

The six incidents are in `Catalogue.cs`, under version control. Each has an ID, a name, the service with the cause, a summary, the symptoms, what really happens, and a duration. OpsPilot sends only the symptoms to the AI. They must not name the cause.

### 8.3 Course of an incident

One incident runs at a time.

| Time | Default | Setting |
|---|---|---|
| Normal time before the start that belongs to the investigated range | 180 s | `Incidents:LeadSeconds` |
| From the start until it can be investigated (plus 10 s until all data is stored) | 180 s | `Incidents:ReadySeconds` |
| Length of the incident | 300 s | `Incidents:DurationSeconds` |
| Quiet time before the next start | 480 s | `Incidents:QuietSeconds` |

The quiet time keeps one incident out of the investigated range of the next one.

### 8.4 Determinism

The same seed and the same times give the same traffic. The tests in `tests/OpsPilot.Demo.Tests` play every incident with the default times and check the normal state, the incident and the recovery.

## 9. Incident Scenario Catalog

The demo has the six incidents of `IMPLEMENTATION_PLAN.md` §7.3 (D-50).

- **State before:** normal traffic with short answers and no `5xx` (§10).
- **Trigger:** a visitor starts the incident (§8.1).
- **Recovery:** it ends by itself. Errors and durations return to normal at once, the queue within 90 seconds.

| ID and name | Service with the cause | Metrics | Error lines | A good analysis finds |
|---|---|---|---|---|
| `latency-spike`, Slow checkout | `payment-service` | p95 of several seconds in payment, orders and gateway; few errors | `CARD_PROVIDER_SLOW`, `CARD_PROVIDER_TIMEOUT` | The slow card provider behind payment, not a fault in orders or gateway |
| `http-5xx-spike`, Failing orders | `orders-service` | `5xx` in orders and gateway; durations normal | `ORDER_MAPPING_FAILED` | The exception for an order without a currency |
| `database-timeout`, Orders time out | `inventory-service` | p95 above 5 s and `5xx` in inventory, orders and gateway | `DB_POOL_TIMEOUT` | The connection pool of inventory is used up |
| `dependency-failure`, Orders unavailable | `authentication-service` | `5xx` in orders and gateway; no requests in authentication | `AUTH_CONNECTION_REFUSED` | Authentication is unreachable; why it stopped is unknown |
| `queue-backlog`, Late confirmations | `order-processor` | p95 of several seconds in the processor and gateway; pending jobs grow | `MAIL_PROVIDER_SLOW`, `QUEUE_BACKLOG` | The slow mail provider behind the growing queue |
| `resource-saturation`, Creeping slowness | `inventory-service` | p95 grows step by step in inventory, orders and gateway; some `5xx` | `RESOURCE_PRESSURE`, `WORKER_WAIT_TIMEOUT` | CPU and memory near the limit in inventory, not the database |

Ideas for later: one source without data (partial observability), an investigation after the recovery, and a rise of failed sign-ins.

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

The rate is fixed (§10.3).

### 10.2 Normal behavior

The normal operating state should include:

- Stable request rates.
- Low error rates.
- Predictable latency distributions.
- Periodic background jobs.
- Normal resource utilization.

### 10.3 Traffic generation

The program sends 4 customer requests per second. The rate is fixed in the code, so no request and no setting can raise it. About once a minute a customer closes the connection too early, which writes one error line that points to no cause.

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

### 12.1 Entrance

The public demo has two forms, chosen with `Demo:Mode` (ADR 0044):

- **Recorded** is for a public site. A visitor opens finished investigations of the six incidents. They were made once with a real model, and nothing calls an AI.
- **Live** is for people who run the demo themselves. The incidents really happen and are investigated with their own AI key.

The sign-in page has one button, "Try the demo". It signs the visitor in as the shared demo user (D-49). A label on every page says that the data is made up.

### 12.2 Demo page

A recorded demo lists every recorded incident with its symptoms, the model and the date, and a link to the finished investigation. Each investigation says that it is a recording.

A live demo shows the six incidents with summary, symptoms and duration, the current incident with the time until it can be investigated, the numbers of each service with the newest error lines, and how the parts work together. The service with the cause is not named in the list. "What really happened" is closed until the visitor opens it.

### 12.3 Investigation workflow

In a recorded demo: open an incident, read the evidence, the analysis and the RCA document, and compare them with "What really happened".

In a live demo:

1. Start an incident.
2. Watch the telemetry change.
3. After about three minutes, choose "Investigate". The server chooses the symptoms, time range and sources; the visitor enters nothing.
4. Read the evidence and the analysis, and create the RCA document from it.
5. Open "What really happened" and compare.

All visitors of an incident share one investigation, so its cost does not depend on their number.

### 12.4 Reset

A recorded demo needs no reset, because nobody can change it. In a live demo the shop returns to normal by itself after each incident, and the Worker deletes investigations of the demo workspace after `Demo:KeepInvestigationsHours`, with everything that belongs to them. Nothing else is deleted.

### 12.5 Making a recording

The live demo makes the recordings. Use the model that visitors should see.

1. Start the live demo, choose the model (§13), and let the shop run for about ten minutes. Otherwise its own start looks like growing traffic.
2. Start an incident on the demo page, investigate it after about three minutes, and create the RCA document.
3. Save it, for example the queue backlog. `mv` runs only after a success, because an empty file in that folder would break the program:

```bash
docker compose -f docker-compose.yml -f docker-compose.demo-live.yml run --rm -T prepare-demo record-demo --incident queue-backlog > recording.tmp && mv recording.tmp src/OpsPilot.Infrastructure/Demo/Recordings/queue-backlog.json
```

4. Read the file. Compare the analysis with "What really happened", and check that it holds no address, name or key that does not belong to the sample shop.
5. Run `DemoRecordingTests`. The file name must be the ID of the incident.

Never edit the text of the AI. If the answer is wrong, record the incident again or leave it out. An investigation of a live demo is deleted after a day, so save it before.

## 13. Docker Compose Integration

There are three ways to use the demo:

| Start | Result |
|---|---|
| `docker compose -f docker-compose.yml -f docker-compose.dev.yml --profile demo up -d` | Your own installation, with the sample shop, Prometheus and Loki beside it (D-05). You connect them yourself and may change everything. |
| `docker compose -f docker-compose.yml -f docker-compose.demo.yml up -d` | The recorded demo on port 8081: PostgreSQL, the API and the Worker, without an AI key. Compose project `opspilot-demo-recorded`. |
| `docker compose -f docker-compose.yml -f docker-compose.demo-live.yml up -d` | The live demo on port 8082, with the sample shop, Prometheus and Loki. Compose project `opspilot-demo`. |

The last two are separate installations, each with its own database (ADR 0044).

In both, the one-shot service `prepare-demo` creates the workspace, the two accounts and the two integrations. It keeps them when they exist and stops when the database has any other workspace. In a recorded demo it also loads the recordings, and replaces those of an earlier version.

The operator of a live demo chooses the AI model once:

```bash
docker compose -f docker-compose.yml -f docker-compose.demo-live.yml run --rm prepare-demo set-demo-ai --type Anthropic --model MODEL_NAME
```

The command asks for the key and stores it encrypted. Without it, the live demo collects evidence but has no analysis.

Prometheus, Loki, the sample shop and PostgreSQL have no published ports in either.

## 14. Hosted AWS Demo

The hosted demo runs in AWS as a recorded demo (§12). It needs no Prometheus, Loki, sample shop or AI provider. Where the following sections name them, they apply only if a live demo is ever hosted.

It must use synthetic telemetry exclusively.

### 14.1 Infrastructure

The initial deployment may include:

- ECS Fargate for application services.
- Prometheus and Loki for synthetic observability data.
- RDS PostgreSQL for OpsPilot persistence.
- CloudFront with a private load balancer (ADR 0047).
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

Use preconfigured synthetic integrations. Built in Phase 7 as demo mode (ADR 0044, `CONFIGURATION.md` §18.3).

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

The failures are those of the six incidents (§9):

- Increased latency.
- Increased error rate.
- Connection pool timeout.
- Unreachable dependency.
- Background processing slowdown.
- Resource pressure.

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

The sample shop, the scenario controller, the six incidents and the connection to OpsPilot were built in Phase 7 of `IMPLEMENTATION_PLAN.md`. These parts remain:

### Phase 6: Hosted demo

- Deploy the recorded demo to AWS.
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

- [x] Synthetic services run locally.
- [x] Synthetic services expose health endpoints.
- [x] Prometheus collects service metrics.
- [x] Loki receives structured service logs.
- [x] Baseline traffic is generated.
- [x] Correlation identifiers connect related events.
- [x] At least four deterministic incident scenarios exist.
- [x] Scenario lifecycle is controlled and testable.
- [x] Scenario reset restores normal behavior.
- [x] OpsPilot can query synthetic Prometheus data.
- [x] OpsPilot can query synthetic Loki data.
- [x] Evidence from both providers can be correlated.
- [ ] Partial observability failure is handled correctly.
- [x] AI results use valid evidence references.
- [ ] AI evaluation fixtures exist.
- [ ] Hosted demo uses synthetic telemetry exclusively.
- [ ] Internal observability services are not publicly exposed.
- [ ] Resource and cost limits are configured.
- [x] Automated tests cover the main scenarios.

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
