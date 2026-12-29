
# INTEGRATIONS_DESIGN.md

## 1. Purpose

This document defines the integration architecture for connecting OpsPilot to external observability systems.

The initial MVP supports:

- Prometheus for metrics.
- Grafana Loki for logs.

Future integrations may include:

- Elasticsearch.
- OpenTelemetry-compatible backends.
- Other observability platforms.

OpsPilot is an investigation and intelligence layer. It does not replace existing observability platforms or attempt to become a telemetry storage engine.

Its integrations retrieve bounded, relevant telemetry during an investigation and convert it into normalized evidence.

This document defines:

- Integration architecture.
- Provider-independent contracts.
- Provider adapter responsibilities.
- Prometheus integration.
- Loki integration.
- Query execution and validation.
- Telemetry normalization.
- Security and resource limits.
- Error handling and resilience.
- Integration testing requirements.

---

## 2. Integration Principles

### 2.1 Provider Independence

Application logic must not depend directly on Prometheus or Loki SDKs, response formats, or HTTP implementation details.

Provider-specific behavior belongs inside dedicated adapters.

### 2.2 Read-Only by Default

The MVP integrations must only retrieve telemetry.

They must not:

- Modify Prometheus configuration.
- Create or delete recording rules.
- Modify Loki configuration.
- Delete log streams.
- Change retention settings.
- Execute infrastructure commands.

### 2.3 Bounded Collection

Every integration query must have explicit limits.

The application must control:

- Query time range.
- Query timeout.
- Maximum returned records.
- Maximum response size.
- Maximum concurrent requests.
- Maximum number of queries per investigation.

Never retrieve an entire telemetry dataset.

### 2.4 Evidence-Oriented Retrieval

The goal is not to copy all available telemetry.

The goal is to retrieve enough relevant information to support incident investigation.

Collection should prioritize:

- Error patterns.
- Abnormal metric behavior.
- Relevant services.
- Incident time range.
- Relevant labels.
- Temporal correlations.

### 2.5 Customer-Controlled Connectivity

In self-hosted mode, integrations connect directly from the customer's deployment to their observability systems.

Customer credentials and telemetry must not be sent to an OpsPilot-hosted control plane.

### 2.6 Secure External Communication

Every provider connection is an external network boundary.

The application must validate endpoints, protect credentials, enforce timeouts, and prevent SSRF.

---

## 3. Integration Architecture

### 3.1 Logical Components

| Component | Responsibility |
|---|---|
| Integration Management | Creates, updates, disables, and validates integrations |
| Integration Configuration | Stores provider endpoint and non-secret settings |
| Credential Protection | Encrypts and decrypts integration credentials |
| IIntegrationProvider | Provider-independent query interface |
| PrometheusIntegration | Prometheus-specific implementation |
| LokiIntegration | Loki-specific implementation |
| Query Validator | Validates query parameters and limits |
| Telemetry Normalizer | Converts provider responses into normalized models |
| Evidence Mapper | Converts normalized telemetry into investigation evidence |
| Integration Health Service | Validates provider connectivity |
| Integration Registry | Resolves provider adapters by provider type |

### 3.2 Architecture Diagram

```mermaid
flowchart TD
    A[Investigation Orchestrator] --> B[Integration Registry]
    B --> C[IIntegrationProvider]
    C --> D[Prometheus Adapter]
    C --> E[Loki Adapter]

    D --> F[Prometheus HTTP API]
    E --> G[Loki HTTP API]

    F --> H[Provider Response]
    G --> H

    H --> I[Telemetry Normalizer]
    I --> J[Evidence Mapper]
    J --> K[Evidence Repository]
```

### 3.3 Project Structure

Recommended initial structure:

```text
src/
├── OpsPilot.Integrations.Abstractions/
│   ├── Contracts/
│   ├── Models/
│   ├── Exceptions/
│   └── Services/
│
├── OpsPilot.Integrations.Prometheus/
│   ├── Client/
│   ├── Configuration/
│   ├── Models/
│   ├── Mapping/
│   ├── Services/
│   └── DependencyInjection.cs
│
├── OpsPilot.Integrations.Loki/
│   ├── Client/
│   ├── Configuration/
│   ├── Models/
│   ├── Mapping/
│   ├── Services/
│   └── DependencyInjection.cs
```

The exact folder structure may evolve.

Do not create a separate project for every individual provider capability.

---

## 4. Integration Domain Model

An integration represents a configured connection to an external observability provider.

The persistent entity is defined in `DATA_MODEL.md`.

The integration configuration includes:

- Unique identifier.
- Workspace identifier.
- User-defined name.
- Provider type.
- Base URL.
- Encrypted credentials.
- Provider-specific non-secret settings.
- Connection status.
- Last successful validation timestamp.

### 4.1 Provider Types

Initial supported values:

```csharp
public enum IntegrationProviderType
{
    Prometheus,
    Loki
}
```

Do not allow arbitrary provider names to be registered through user input.

Only explicitly implemented providers should be available.

### 4.2 Integration Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Active: test succeeded
    Pending --> Error: test failed
    Active --> Error: test failed
    Error --> Active: test succeeded
    Active --> Pending: address or credentials changed
    Error --> Pending: address or credentials changed
    Pending --> Disabled: disable
    Active --> Disabled: disable
    Error --> Disabled: disable
    Disabled --> Pending: enable
```

The lifecycle describes integration availability.

A failed query does not necessarily mean the integration itself must permanently transition to `Error`.

Transient provider failures should be recorded separately from integration configuration status.

---

## 5. Provider Abstraction

### 5.1 Design Goals

The provider abstraction should:

- Expose common query operations.
- Hide HTTP implementation details.
- Return normalized provider-independent results where practical.
- Preserve useful source metadata.
- Support cancellation.
- Enforce query limits.
- Allow new providers without modifying investigation orchestration.

Avoid building an abstraction that attempts to make every observability provider identical.

Prometheus and Loki have fundamentally different query semantics.

The abstraction should unify connection management and execution behavior while preserving provider-specific query capabilities.

### 5.2 Capability-Oriented Contracts

A practical MVP can use a small base interface with separate capability interfaces.

Illustrative design:

```csharp
public interface IIntegrationProvider
{
    IntegrationProviderType ProviderType { get; }

    Task<IntegrationHealthResult> CheckHealthAsync(
        IntegrationConnection connection,
        CancellationToken cancellationToken);
}

public interface IMetricsProvider : IIntegrationProvider
{
    Task<Result<MetricSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        CancellationToken cancellationToken);
}

public interface ILogsProvider : IIntegrationProvider
{
    Task<Result<LogSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        int limit,
        CancellationToken cancellationToken);
}
```

This avoids forcing log-only providers to implement metric operations or metric-only providers to implement log operations.

### 5.3 Provider Registry

The application should resolve providers through a registry.

Illustrative contract:

```csharp
public interface IIntegrationProviderRegistry
{
    IMetricsProvider GetMetricsProvider(
        IntegrationProviderType providerType);

    ILogsProvider GetLogsProvider(
        IntegrationProviderType providerType);

    IIntegrationProvider GetProvider(
        IntegrationProviderType providerType);
}
```

The implementation should fail clearly when a provider does not support a requested capability.

Do not silently substitute another provider.

---

## 6. Common Integration Contracts

### 6.1 IntegrationConnection

Represents the connection information required by an adapter.

```csharp
public sealed record IntegrationConnection(
    Guid IntegrationId,
    Guid WorkspaceId,
    IntegrationProviderType ProviderType,
    Uri BaseUri,
    IntegrationCredentials? Credentials,
    IntegrationConnectionOptions Options);
```

Credentials should be supplied only after authorization and secure decryption.

Avoid retaining decrypted credentials longer than necessary.

### 6.2 IntegrationCredentials

Credentials must be represented using explicit types.

Possible initial authentication methods:

- None.
- Bearer token.
- Basic authentication.

Do not support arbitrary authentication mechanisms in the MVP.

Illustrative model:

```csharp
public sealed class IntegrationCredentials
{
    public AuthenticationType Type { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    public string? BearerToken { get; init; }
}
```

The model must never be serialized into ordinary logs or API responses.

Prefer passing credentials through a short-lived internal connection object rather than persisting decrypted values in application state.

### 6.3 Query Time Range

```csharp
public sealed record QueryTimeRange(
    DateTimeOffset Start,
    DateTimeOffset End);
```

Validation requirements:

- Start must precede End.
- Both timestamps must be valid.
- The range must not exceed configured limits.
- Timestamps must be normalized to UTC.
- A range that starts in the future is rejected (`Investigations.TimeRangeInFuture`). One that only ends in the future is queried up to now, and the evidence context says that it is incomplete.

### 6.4 Query Limits

```csharp
public sealed record QueryLimits(
    TimeSpan Timeout,
    int MaxResults,
    int MaxResponseBytes,
    int MaxQueriesPerInvestigation);
```

Limits must be applied before and during provider requests.

A provider response must not be fully buffered without a configured size limit.

### 6.5 Health Result

```csharp
public sealed record IntegrationHealthResult(
    bool IsHealthy,
    string? ProviderVersion,
    string? ErrorCode,
    string? Message,
    DateTimeOffset CheckedAt);
```

Health checks must not expose credentials or internal network details to unauthorized users.

---

## 7. Prometheus Integration

Prometheus provides a query API for retrieving time-series metrics.

OpsPilot uses Prometheus to identify abnormal behavior during an incident.

### 7.1 Supported API Endpoints

Initial endpoints:

| Endpoint | Purpose |
|---|---|
| `/api/v1/query` | Instant query |
| `/api/v1/query_range` | Range query |
| `/api/v1/status/buildinfo` | Provider information where available |

The health check may use a lightweight query or a dedicated status endpoint.

Do not require every Prometheus deployment to expose identical optional metadata.

### 7.2 Query Types

#### Instant Query

Used to retrieve a value or time-series snapshot at a specific timestamp.

Example:

```promql
sum(rate(http_requests_total{status=~"5.."}[5m]))
```

#### Range Query

Used to retrieve time-series values over a defined period.

Example:

```promql
sum(rate(http_requests_total{status=~"5.."}[5m]))
```

The range request additionally includes:

- Start.
- End.
- Step.

### 7.3 Query Request Contract

```csharp
public sealed record SignalQuery(
    EvidenceSignal Signal,
    string ServiceLabel,
    string? ServiceName,
    QueryTimeRange TimeRange);
```

The Application asks for a signal and never sees PromQL (D-65). `IMetricsProvider.CollectAsync` builds the query from a template, chooses the step (§7.4) and returns the series together with the query text. Label values are escaped and label names validated.

### 7.4 Step Selection

The query step determines the resolution of returned time-series data.

An excessively small step can produce large responses and unnecessary load.

The application should select an appropriate step based on:

- Incident duration.
- Desired temporal resolution.
- Maximum expected samples.
- Provider query limits.

Example initial policy:

| Time Range | Suggested Step |
|---|---:|
| Up to 15 minutes | 15 seconds |
| Up to 1 hour | 30 seconds |
| Up to 6 hours | 1 minute |
| Up to 24 hours | 5 minutes |

These are initial defaults, not fixed Prometheus requirements.

Always enforce a maximum sample count.

### 7.5 Prometheus Response Types

Prometheus instant and range queries may return different result types.

Common result types include:

- Vector.
- Matrix.
- Scalar.
- String.

The initial integration should prioritize vector and matrix responses.

Unsupported response types must produce an explicit error or a documented unsupported result.

Do not silently convert an unsupported response into an empty successful result.

### 7.6 Normalized Metric Model

```csharp
public sealed record MetricSample(
    DateTimeOffset Timestamp,
    double Value);

public sealed record MetricSeries(
    string MetricName,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<MetricSample> Samples);

public sealed record MetricQueryResult(
    IReadOnlyList<MetricSeries> Series,
    bool IsTruncated,
    int ReturnedSeriesCount);
```

The model must preserve:

- Metric name.
- Labels.
- Sample timestamps.
- Sample values.
- Truncation information.

NaN and infinity values must be handled explicitly.

### 7.7 Query Validation

PromQL is a query language, not a simple identifier.

Do not attempt to secure arbitrary PromQL by using regular expressions alone.

The MVP should use application-controlled query templates and parameterized template values where possible.

Recommended approach:

1. Define a finite set of supported query templates.
2. Allow users to configure relevant service and environment selectors.
3. Validate selector values.
4. Generate the final PromQL query from trusted templates.
5. Apply time range and sample limits.
6. Execute through the Prometheus adapter.

Advanced users may eventually be allowed to submit custom PromQL queries, but this should be a separate feature with strict validation and resource controls.

Prometheus itself may support query timeouts and sample limits, but application-level limits are still required.

### 7.8 Example Query Templates

Initial templates may include:

**HTTP request rate**

```promql
sum by (service) (
    rate(http_requests_total[5m])
)
```

**HTTP 5xx rate**

```promql
sum by (service) (
    rate(http_requests_total{status=~"5.."}[5m])
)
```

**CPU utilization**

```promql
100 * (
    1 - avg by (instance) (
        rate(node_cpu_seconds_total{mode="idle"}[5m])
    )
)
```

**Memory utilization**

```promql
100 * (
    1 -
    node_memory_MemAvailable_bytes
    /
    node_memory_MemTotal_bytes
)
```

These are illustrative templates.

Phase 4 supports request rate, error rate and latency. Each template tries the Prometheus client names (`http_requests_total`, `http_request_duration_seconds`) and the OpenTelemetry names; the first one a service has is used, so that a service with both is not counted twice. CPU and memory are not collected yet.

Actual metric names depend on the customer's instrumentation.

The application must not assume that every Prometheus deployment contains the same metrics.

---

## 8. Grafana Loki Integration

Grafana Loki provides log querying through LogQL.

OpsPilot uses Loki to retrieve relevant log entries during an investigation.

### 8.1 Supported API Endpoints

Initial endpoints:

| Endpoint | Purpose |
|---|---|
| `/loki/api/v1/query_range` | Retrieve log entries over a time range |
| `/loki/api/v1/labels` | Optional label discovery |
| `/loki/api/v1/label/{name}/values` | Optional label value discovery |

The MVP should prioritize `query_range`.

Label discovery should be implemented only if required by the integration workflow.

### 8.2 Query Types

LogQL supports log stream selectors and optional filtering or metric expressions.

Example:

```logql
{service="authentication-service"} |= "error"
```

Example with regular expression filtering:

```logql
{service="authentication-service"}
|~ "(?i)exception|timeout|failed"
```

The application should initially focus on log-stream queries.

Metric expressions derived from logs can be introduced later.

### 8.3 Query Request Contract

```csharp
Task<Result<LogSignalResult>> CollectAsync(
    IntegrationConnection connection,
    SignalQuery query,
    int limit,
    CancellationToken cancellationToken);
```

The request is the same `SignalQuery` as in §7.3. Phase 4 supports error logs: lines whose level is an error, and, only for lines without a level, lines that contain an error word.

### 8.4 Log Response Model

```csharp
public sealed record LogEntry(
    DateTimeOffset Timestamp,
    string Message,
    IReadOnlyDictionary<string, string> Labels);

public sealed record LogQueryResult(
    IReadOnlyList<LogEntry> Entries,
    bool IsTruncated,
    int ReturnedEntryCount);
```

Preserve:

- Original event timestamp.
- Log message.
- Relevant stream labels.

Avoid storing unnecessary provider-specific metadata.

### 8.5 Ordering

Loki may return entries in different ordering modes depending on the request.

The adapter should normalize ordering before returning results.

The application should not assume that the provider always returns chronological order.

### 8.6 Query Limits

The Loki adapter must enforce:

- Maximum time range.
- Maximum returned entries.
- Maximum response size.
- Request timeout.
- Maximum query concurrency.

Do not retrieve all logs for an entire incident window without considering volume.

### 8.7 Query Validation

LogQL is a complex language.

Regex-based validation alone is insufficient to guarantee safe query behavior.

The MVP should use application-controlled query templates.

Example:

```text
{service="{service}"} |= "error"
```

The service value must be validated and escaped according to the supported selector rules.

Do not concatenate untrusted input directly into LogQL.

Custom LogQL support may be introduced later with additional validation and strict query limits.

### 8.8 Query Result Truncation

If the provider returns more entries than the application can safely process:

- Enforce the configured limit.
- Mark the result as truncated.
- Preserve truncation metadata.
- Inform the investigation workflow.
- Avoid claiming that the returned entries represent the complete log dataset.

Truncation must be visible to the AI context builder.

---

## 9. Query Execution Pipeline

All provider requests must follow a common execution pipeline.

```mermaid
flowchart TD
    A[Application Query Request] --> B[Authorize Workspace]
    B --> C[Load Integration]
    C --> D[Decrypt Credentials]
    D --> E[Validate Endpoint]
    E --> F[Validate Query and Limits]
    F --> G[Execute HTTP Request]
    G --> H[Enforce Response Size]
    H --> I[Parse Provider Response]
    I --> J[Normalize Telemetry]
    J --> K[Apply Result Limits]
    K --> L[Return Query Result]
```

The pipeline must fail safely at every stage.

### 9.1 Authorization

Before executing a query:

- Verify that the user or background operation has access to the workspace.
- Verify that the integration belongs to that workspace.
- Verify that the integration is neither disabled nor deleted. `pending` and `error` may be queried, because the last connection test can be out of date (D-66).
- Verify that the requested capability is supported.

### 9.2 Credential Handling

Credentials must be decrypted only after authorization.

Do not include credentials in:

- Query objects.
- Exceptions.
- Structured logs.
- Telemetry evidence.
- AI context.
- API responses.

### 9.3 HTTP Execution

Use `HttpClient` through `IHttpClientFactory`.

Do not create a new unmanaged `HttpClient` instance for every query.

Configure:

- Connection pooling.
- Timeouts.
- Cancellation.
- Maximum response size.
- Authentication headers.
- Redirect behavior.

Automatic redirects should be disabled or tightly controlled for integrations with user-configurable endpoints.

Redirects can bypass endpoint validation and SSRF protections.

### 9.4 Response Processing

Provider responses must be treated as untrusted input.

Validate:

- HTTP status.
- Content type where appropriate.
- JSON structure.
- Required fields.
- Result counts.
- Timestamp formats.
- Numeric values.
- Payload size.

Malformed provider responses must not crash the Worker process.

---

## 10. Telemetry Normalization

Provider-specific responses must be converted into application-level models before evidence persistence.

### 10.1 Normalization Goals

Normalization provides:

- Consistent timestamps.
- Consistent evidence types.
- Consistent metadata.
- Consistent error handling.
- Provider-independent AI context.
- Stable persistence contracts.

### 10.2 Normalized Evidence

Prometheus metric samples and Loki log entries should be mapped into the evidence structure defined in `DATA_MODEL.md`.

Examples:

| Provider | Normalized Evidence Type |
|---|---|
| Prometheus | Metric |
| Loki | Log |

### 10.3 Metric Evidence

Metric evidence should preserve enough information to interpret the observation.

Recommended fields:

- Metric name.
- Labels.
- Time range.
- Sample values.
- Aggregation or query description.
- Source integration.
- Collection timestamp.

Avoid persisting thousands of individual samples when a useful summary can be produced.

For example, the application may calculate:

- Minimum.
- Maximum.
- Average.
- First value.
- Last value.
- Percentage change where meaningful.
- Number of returned samples.

Calculated summaries must remain distinguishable from original provider values.

### 10.4 Log Evidence

Log evidence should preserve:

- Original timestamp.
- Severity when available.
- Service labels when available.
- Message.
- Relevant structured attributes.

Do not assume that every log stream has a severity field.

Severity extraction may use configurable mappings, but raw provider data should not be misrepresented as a normalized severity when no reliable mapping exists.

### 10.5 Timestamp Handling

All normalized timestamps must use UTC.

If a provider returns timestamps with insufficient precision or an invalid format, handle the value explicitly.

Never silently replace an unknown event timestamp with the current time.

Collection timestamp and event timestamp are different concepts and must remain separate.

### 10.6 Redaction

Apply sensitive data redaction before evidence persistence.

Potential redaction targets include:

- Authorization headers.
- Tokens.
- Passwords.
- Session cookies.
- API keys.
- Database connection strings.
- Personal identifiers.

The redaction process must be deterministic and tested.

---

## 11. Integration Configuration

### 11.1 Base URL

An integration BaseUrl must be validated before use.

Examples:

```text
https://prometheus.example.internal
https://loki.example.internal
```

The application must not assume that an endpoint is safe because it uses HTTPS.

### 11.2 Endpoint Restrictions

For hosted deployments:

- Reject loopback addresses.
- Reject link-local addresses.
- Reject private IP ranges unless explicitly allowed by deployment policy.
- Reject cloud metadata endpoints.
- Restrict unsupported URL schemes.
- Validate DNS resolution.
- Revalidate destinations when connections are established.
- Disable unrestricted redirects.

For self-hosted deployments, private network endpoints are often legitimate.

The security policy must therefore distinguish between deployment modes.

Self-hosted installations should permit explicitly configured internal observability endpoints while still protecting against malicious endpoint manipulation.

### 11.3 SSRF Protection

SSRF protection must be implemented centrally and reused by every provider adapter.

Do not implement slightly different URL validation logic in Prometheus and Loki clients.

Important considerations:

- DNS resolution can change.
- A hostname may resolve to multiple addresses.
- Redirects can change the destination.
- DNS rebinding can bypass simplistic validation.
- IPv4 and IPv6 must both be considered.
- IP address normalization must be reliable.

Where strict network isolation is required, use deployment-level egress controls in addition to application validation.

### 11.4 Authentication

Initial supported methods:

- No authentication.
- Bearer token.
- Basic authentication.

Credentials must be encrypted at rest.

Authentication headers must never be logged.

Avoid forwarding credentials across redirects.

### 11.5 TLS

HTTPS should be required for hosted deployments.

Self-hosted deployments may need internal HTTP endpoints for local development or isolated networks.

Do not disable certificate validation globally.

Custom certificate trust configuration may be introduced for enterprise deployments.

---

## 12. Resource Management

Observability providers can return very large responses.

Every query must be bounded.

### 12.1 Initial Limits

Recommended configurable defaults:

| Setting | Initial Value |
|---|---:|
| Maximum query timeout | 30 seconds |
| Maximum Prometheus series | 200 |
| Maximum Prometheus samples per series | 1,000 |
| Maximum Loki log entries | 500 |
| Maximum provider response | 5 MB |
| Maximum concurrent provider requests per investigation | 5 |
| Maximum query range | 24 hours |
| Maximum queries per investigation | 30 per attempt: 10 integrations with at most 3 signals each. Not configurable. Requests of the AI come on top: each asks every integration that has the signal once, 6 requests by default (CONFIGURATION §11.4) |

The authoritative keys and default values for every limit live in `CONFIGURATION.md`; this table describes intent, and where it differs, `CONFIGURATION.md` wins (decided 2026-12-20, `OPEN_DECISIONS.md` D-22).

These values are starting points and should be adjusted through testing.

### 12.2 Concurrency

Use bounded concurrency when collecting evidence from multiple sources.

Do not launch every query simultaneously without limits.

The Worker must respect both:

- Per-investigation concurrency limits.
- Deployment-wide concurrency limits.

### 12.3 Cancellation

Pass `CancellationToken` through the entire execution chain.

When an investigation is cancelled:

- Stop scheduling new queries.
- Cancel in-flight HTTP requests where supported.
- Stop response processing.
- Prevent cancelled work from persisting new evidence.

### 12.4 Memory Management

Avoid loading unbounded response bodies into memory.

Use response streaming and explicit byte limits where practical.

Dispose HTTP responses and streams correctly.

---

## 13. Error Handling

Provider failures must be translated into stable application-level error categories.

Recommended categories:

| Error Code | Meaning |
|---|---|
| `IntegrationNotFound` | Integration does not exist |
| `IntegrationDisabled` | Integration is disabled |
| `IntegrationUnauthorized` | Provider rejected credentials |
| `IntegrationUnavailable` | Provider could not be reached |
| `IntegrationTimeout` | Query exceeded its timeout |
| `IntegrationRateLimited` | Provider rate limit reached |
| `IntegrationInvalidResponse` | Provider returned invalid data |
| `IntegrationQueryRejected` | Provider rejected the query |
| `IntegrationQueryLimitExceeded` | Application query limits exceeded |
| `IntegrationUnsupportedCapability` | Provider does not support requested operation |
| `IntegrationConfigurationInvalid` | Integration configuration is invalid |

### 13.1 Error Mapping

Do not expose raw provider error messages directly to end users.

Provider errors may contain:

- Internal hostnames.
- Query details.
- Infrastructure information.
- Authentication metadata.
- Internal network paths.

Return sanitized errors.

Detailed diagnostics should be available only through appropriately protected operational logs.

### 13.2 Retry Policy

Retry only transient failures.

Examples:

- Temporary network errors.
- Provider service unavailable.
- Rate limiting.
- Selected gateway errors.

Do not retry:

- Invalid credentials.
- Malformed queries.
- Unsupported operations.
- Invalid integration configuration.

Use bounded exponential backoff with jitter.

A `Retry-After` header on 429 or 503 is respected up to `BackgroundJobs:MaximumRetryDelaySeconds` (D-67).

The job is the only thing that retries. When a source still fails on the last attempt, or fails permanently, the investigation continues without it and the gap is stored; it fails only when every source failed (ADR 0025).

Avoid nested retry policies that multiply the total number of requests unexpectedly.

---

## 14. Integration Health Checks

The application should provide a way to validate an integration before using it in an investigation.

### 14.1 Health Check Behavior

A health check should:

- Validate endpoint configuration.
- Verify network connectivity.
- Verify authentication where applicable.
- Confirm basic provider API availability.
- Return provider metadata where available.
- Record the validation timestamp.

### 14.2 Health Status

Possible outcomes:

- Healthy.
- Unhealthy.
- Unauthorized.
- Timeout.
- InvalidConfiguration.
- UnsupportedProvider.

The exact result may be represented through the common integration health contract.

### 14.3 Health Check Restrictions

Health checks must be lightweight.

Do not execute expensive range queries merely to determine whether a provider is reachable.

Do not expose detailed network diagnostics through public API responses.

---

## 15. Testing Strategy

Every integration adapter must have unit tests and HTTP-level contract tests.

### 15.1 Unit Tests

Test:

- Query construction.
- Parameter validation.
- Time range validation.
- Step selection.
- Response normalization.
- Timestamp conversion.
- Severity mapping.
- Truncation handling.
- Error translation.
- Redaction.

### 15.2 HTTP Contract Tests

Use WireMock.Net or an equivalent HTTP test server.

Test:

- Successful responses.
- Authentication failures.
- Timeouts.
- Rate limits.
- Invalid JSON.
- Missing fields.
- Unexpected response types.
- Large responses.
- Invalid timestamps.
- Malformed metric values.
- Cancellation.
- Redirect behavior.

### 15.3 Prometheus Tests

Verify:

- Instant query parsing.
- Range query parsing.
- Vector responses.
- Matrix responses.
- Unsupported scalar or string responses.
- Series limits.
- Sample limits.
- Query timeout behavior.
- Prometheus API error responses.

### 15.4 Loki Tests

Verify:

- Log stream parsing.
- Label extraction.
- Timestamp parsing.
- Ordering normalization.
- Entry limits.
- Truncation metadata.
- Invalid LogQL responses.
- Large response handling.
- Loki API error responses.

### 15.5 Security Tests

Verify:

- Loopback endpoint rejection in hosted mode.
- Private IP policy.
- Cloud metadata endpoint protection.
- IPv6 validation.
- DNS rebinding considerations.
- Redirect restrictions.
- Credential redaction.
- Workspace isolation.
- Query input validation.
- Response size limits.

### 15.6 Integration Environment

Use local Docker containers where practical.

A development environment may include:

- Prometheus.
- Loki.
- Grafana.
- Synthetic application telemetry.

Do not make normal unit tests dependent on live external monitoring services.

---

## 16. Synthetic Observability Environment

The project should provide a repeatable synthetic observability environment.

This environment supports:

- Local development.
- Integration testing.
- Demo scenarios.
- AI evaluation.
- Portfolio demonstrations.

Recommended initial components:

```text
deploy/
└── observability/
    ├── docker-compose.yml
    ├── prometheus/
    │   └── prometheus.yml
    ├── loki/
    │   └── loki-config.yml
    └── generator/
```

The synthetic environment should generate representative telemetry such as:

- HTTP request metrics.
- HTTP error rates.
- Request latency.
- CPU utilization.
- Memory utilization.
- Application logs.
- Exception events.

Incident scenarios should be deterministic enough to reproduce during development and demonstrations.

The synthetic environment must not depend on production customer telemetry.

---

## 17. Future Integrations

### 17.1 Elasticsearch

Potential capabilities:

- Search indexed logs.
- Filter by timestamp.
- Aggregate error counts.
- Search structured events.
- Retrieve bounded documents.

The Elasticsearch adapter should implement the same provider-independent contracts where applicable.

Its query semantics must remain isolated within the adapter.

### 17.2 OpenTelemetry

OpenTelemetry is an instrumentation and telemetry standard, not a single universal query API.

Future integration should target compatible backends or explicitly supported collector workflows.

Do not assume that all OpenTelemetry deployments expose identical query endpoints.

### 17.3 MCP

MCP may expose controlled read-only tools to AI agents in a later phase.

Potential tools:

- Query metric summaries.
- Search logs.
- Retrieve service metadata.
- Inspect integration health.

MCP must not become an unrestricted alternative to the application's integration security model.

All tools must enforce authorization, validation, timeouts, and response limits.

### 17.4 Provider Discovery

Automatic discovery of observability providers is out of scope for the MVP.

Customers should configure integrations explicitly.

---

## 18. Out of Scope

The MVP does not include:

- Telemetry ingestion pipelines.
- Long-term log storage.
- Custom metrics storage.
- Prometheus rule management.
- Loki configuration management.
- Log deletion.
- Recording rule creation.
- Alert rule management.
- Arbitrary shell execution.
- Unrestricted custom query execution.
- Automatic provider discovery.
- Kubernetes service discovery.
- Cross-customer telemetry aggregation.
- Autonomous infrastructure remediation.

OpsPilot consumes existing observability capabilities rather than replacing them.

---

## 19. Implementation Guidance for AI Coding Agents

When implementing integrations:

1. Read `PROJECT_SPEC.md`.
2. Read `ARCHITECTURE.md`.
3. Read `DATA_MODEL.md`.
4. Read `SECURITY.md`.
5. Read `TESTING.md`.
6. Read `API_SPECIFICATION.md`.
7. Keep provider-specific code inside provider projects.
8. Use `HttpClientFactory`.
9. Pass cancellation tokens through every asynchronous operation.
10. Validate integration ownership before querying.
11. Decrypt credentials only after authorization.
12. Never log credentials.
13. Enforce query and response limits.
14. Use controlled query templates for the MVP.
15. Normalize provider responses before evidence persistence.
16. Preserve timestamps and source metadata.
17. Handle partial collection failures explicitly.
18. Never persist unbounded telemetry.
19. Use HTTP contract tests for provider adapters.
20. Do not introduce a message broker for integration execution.
21. Keep the application independent of provider-specific SDK types.
22. Update this document when provider contracts or security behavior changes.

### Recommended Implementation Order

**First: Shared abstractions**

- Define provider types.
- Define connection contracts.
- Define query time ranges.
- Define query limits.
- Define normalized metric and log models.
- Define provider registry.

**Second: Prometheus adapter**

- Implement HTTP client.
- Implement health check.
- Implement instant queries.
- Implement range queries.
- Normalize metric responses.
- Add contract tests.

**Third: Loki adapter**

- Implement HTTP client.
- Implement health check.
- Implement range queries.
- Normalize log responses.
- Add contract tests.

**Fourth: Security and reliability**

- Add endpoint validation.
- Add credential handling.
- Add SSRF protections.
- Add query limits.
- Add cancellation and retry policies.
- Add security regression tests.

**Fifth: Evidence integration**

- Map normalized metrics and logs to evidence.
- Apply redaction.
- Persist evidence.
- Expose collection limitations.
- Integrate with the investigation workflow.

**Sixth: Synthetic environment**

- Add Prometheus and Loki containers.
- Add synthetic telemetry generation.
- Add repeatable incident scenarios.
- Verify end-to-end collection.

Do not implement Elasticsearch, OpenTelemetry ingestion, or MCP before the initial Prometheus and Loki workflows are reliable.

---

## 20. Architecture Decisions to Record

Create ADRs when the relevant implementation decisions become concrete.

Numbers follow the single ADR index in `ARCHITECTURE.md` §18 (D-12).

| ADR | Decision |
|---|---|
| 0005 | Provider abstraction design |
| 0020 | Prometheus query strategy |
| 0021 | Loki query strategy |
| 0022 | Integration authentication methods |
| 0023 | SSRF and endpoint validation |
| 0024 | Telemetry normalization contracts |
| 0025 | Evidence collection limits |
| 0026 | Integration health check behavior |

---

## 21. Open Questions

1. ~~Should Prometheus and Loki support only application-defined query templates in the first release?~~ Yes. PromQL and LogQL come only from application-controlled templates; the LLM never writes or edits queries (D-44).
2. Should users be able to configure default service and environment labels?
3. Should integration health checks run only on demand or periodically?
4. Should a single investigation support multiple integrations from the first release?
5. What initial query limits provide a useful balance between evidence quality and resource usage?
6. Should provider-specific custom certificates be supported in the initial self-hosted release?
7. Should the application support additional authentication methods beyond bearer tokens and basic authentication?
8. Should metric summaries be calculated in the integration adapter or in a separate evidence processing service?

These decisions should be made based on implementation requirements and test results.

---

## 22. References

Official documentation:

### Prometheus

- Prometheus Documentation: https://prometheus.io/docs/
- Prometheus HTTP API: https://prometheus.io/docs/prometheus/latest/querying/api/
- PromQL Basics: https://prometheus.io/docs/prometheus/latest/querying/basics/
- PromQL Functions: https://prometheus.io/docs/prometheus/latest/querying/functions/
- Prometheus Configuration: https://prometheus.io/docs/prometheus/latest/configuration/configuration/

### Grafana Loki

- Loki Documentation: https://grafana.com/docs/loki/latest/
- Loki HTTP API: https://grafana.com/docs/loki/latest/api/
- LogQL: https://grafana.com/docs/loki/latest/query/
- LogQL Metric Queries: https://grafana.com/docs/loki/latest/query/metric_queries/

### .NET

- HttpClient Guidelines: https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/http/httpclient-guidelines
- IHttpClientFactory: https://learn.microsoft.com/en-us/dotnet/core/extensions/httpclient-factory
- Cancellation in Managed Threads: https://learn.microsoft.com/en-us/dotnet/standard/threading/cancellation-in-managed-threads

### Security

- OWASP SSRF Prevention Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html
- OWASP Input Validation Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Input_Validation_Cheat_Sheet.html

---

## 23. Document Maintenance

This document defines the integration architecture for OpsPilot.

Update it whenever:

- A provider is added or removed.
- Query contracts change.
- Normalized telemetry models change.
- Query limits change materially.
- Authentication behavior changes.
- SSRF protections change.
- Evidence collection behavior changes.
- New integration capabilities are introduced.

Keep it consistent with:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `DATA_MODEL.md`
- `API_SPECIFICATION.md`
- `AI_DESIGN.md`
- `SECURITY.md`
- `TESTING.md`

The integration layer must remain bounded, provider-independent, read-only by default, and under application control.
