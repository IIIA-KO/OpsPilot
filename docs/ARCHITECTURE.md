
# OpsPilot — Architecture Document

> **Document status:** Draft  
> **Version:** 1.0  
> **Depends on:** `PROJECT_SPEC.md`

---

## 1. Architectural Overview

### 1.1. Architectural Style

OpsPilot uses a **Modular Monolith** architecture.

The application consists of independently structured modules deployed as a small number of application processes:

- API process — handles HTTP requests and application commands.
- Worker process — executes background investigations.
- PostgreSQL — stores application data.
- External observability providers — supply telemetry.
- External AI provider — performs investigation analysis.

The API and Worker share the same application codebase and domain model but run as separate processes.

They are not independent microservices.

### 1.2. Architectural Goals

The architecture must:

1. Keep business logic independent of infrastructure providers.
2. Allow integrations to be added without modifying core investigation logic.
3. Support both hosted and self-hosted deployments.
4. Support asynchronous, long-running investigations.
5. Keep customer telemetry under customer control.
6. Make the system testable without AWS or external AI services.
7. Remain simple enough for one developer to implement and maintain.

### 1.3. Architectural Non-Goals

The initial architecture does not attempt to provide:

- Distributed microservices.
- Kubernetes orchestration.
- Event sourcing.
- CQRS with separate read and write databases.
- Distributed transactions.
- Multi-region availability.
- Custom telemetry storage.
- General-purpose workflow orchestration.

These approaches may be evaluated later if actual requirements justify them.

---

## 2. System Context

### 2.1. External Actors

| Actor | Responsibility |
|---|---|
| Engineer | Configures integrations and creates investigations |
| Demo Visitor | Opens recorded investigations of predefined scenarios |
| Administrator | Manages application configuration and access |
| AI Provider | Analyzes collected evidence |
| Observability Provider | Supplies logs, metrics, and potentially traces |

### 2.2. External Systems

| System | Purpose | Initial Support |
|---|---|---|
| Prometheus | Metrics queries | Yes |
| Grafana Loki | Log queries | Yes |
| PostgreSQL | Application persistence | Yes |
| AI Provider | AI analysis | Yes |
| Elasticsearch | Log and document search | Later |
| OpenTelemetry | Telemetry interoperability | Later |
| MCP Servers | External tool integration | Later |
| AWS CloudWatch | Hosted application observability | Deployment |

### 2.3. System Context Diagram

```mermaid
flowchart TB
    Engineer[Engineer]
    Visitor[Demo Visitor]

    subgraph OpsPilot["OpsPilot"]
        API[API]
        Worker[Background Worker]
        DB[(PostgreSQL)]
    end

    Prometheus[Prometheus]
    Loki[Grafana Loki]
    AI[AI Provider]

    Engineer --> API
    Visitor --> API

    API --> DB
    API --> Worker
    Worker --> DB

    Worker --> Prometheus
    Worker --> Loki
    Worker --> AI
```

The diagram represents logical interactions. The API and Worker communicate through durable background job records and a queue mechanism, not by sharing in-memory state.

---

## 3. Container Architecture

### 3.1. Application Containers

The initial deployment contains the following components:

| Component | Responsibility |
|---|---|
| OpsPilot API | REST API, authentication, authorization, application commands |
| OpsPilot Worker | Background investigation execution |
| PostgreSQL | Application persistence |
| React Frontend | User interface |
| Prometheus | Metrics source in the demo environment |
| Grafana Loki | Log source in the demo environment |
| AI Provider | External analysis service |

A self-hosted installation gets the frontend from the API container (ADR 0041). Where the public demo keeps it is decided in Phase 8 (D-48).

### 3.2. Logical Architecture

```mermaid
flowchart TB
    UI[React Frontend]

    subgraph Backend["OpsPilot Backend"]
        API[ASP.NET Core API]

        subgraph Application["Application Layer"]
            Commands[Application Commands]
            Queries[Application Queries]
            Orchestrator[Investigation Orchestrator]
        end

        subgraph Domain["Domain Layer"]
            Investigation[Investigation Domain]
            Evidence[Evidence Domain]
            Results[Analysis Results]
        end

        subgraph Infrastructure["Infrastructure Layer"]
            Persistence[PostgreSQL Persistence]
            Queue[Background Job Queue]
            AIAdapter[AI Provider Adapter]
            Telemetry[Telemetry Adapters]
        end

        Worker[Background Worker]
    end

    Prometheus[Prometheus]
    Loki[Loki]
    AI[AI Provider]
    DB[(PostgreSQL)]

    UI --> API
    API --> Commands
    API --> Queries

    Commands --> Investigation
    Queries --> Persistence

    Orchestrator --> Telemetry
    Orchestrator --> AIAdapter

    API --> Queue
    Queue --> Worker
    Worker --> Orchestrator

    Persistence --> DB
    Telemetry --> Prometheus
    Telemetry --> Loki
    AIAdapter --> AI
```

This is a logical diagram. The actual dependency direction must follow the rules described below.

---

## 4. Backend Architecture

### 4.1. Layer Responsibilities

#### Domain

Contains core business concepts and rules.

Responsibilities:

- Domain entities.
- Value objects.
- Domain enums.
- Domain validation.
- No domain events in the MVP (D-58).
- Business invariants.

The Domain layer must not depend on:

- ASP.NET Core.
- Entity Framework Core.
- AWS SDK.
- AI provider SDKs.
- Observability provider SDKs.
- Infrastructure implementation details.

#### Application

Coordinates application workflows.

Responsibilities:

- Commands and queries.
- Application services.
- Investigation orchestration.
- Authorization checks at application boundaries.
- Transaction coordination.
- Interfaces for external capabilities.
- Application-level validation.

The Application layer depends on Domain and abstractions.

It must not depend on concrete infrastructure implementations.

#### Infrastructure

Implements technical capabilities.

Responsibilities:

- Database access.
- Repository implementations where justified.
- External HTTP clients.
- Provider adapters.
- Secret storage integrations.
- Queue implementations.
- AI provider implementations.

Infrastructure implements interfaces defined by the appropriate application or integration abstraction modules.

#### API

Provides the HTTP interface.

Responsibilities:

- HTTP endpoints.
- Authentication middleware.
- Authorization policies.
- Request and response DTOs.
- Dependency injection composition.
- API error handling.
- OpenAPI documentation.

The API must not contain business logic or directly query observability providers.

#### Worker

Runs asynchronous background processing.

Responsibilities:

- Retrieving pending investigation jobs.
- Executing investigation workflows.
- Managing job lifecycle.
- Handling cancellation.
- Recording execution failures.
- Applying retry policies.
- Running one-off operator commands from the same image: `migrate`, `create-setup-code`, `create-owner`, `add-user`, `add-member`, `change-role`, `remove-member`, `disable-user`, `enable-user`, `reset-password`, and for the public demo `prepare-demo`, `set-demo-ai` and `record-demo`.

The Worker must use the same Application and Infrastructure capabilities as the API.

---

## 5. Proposed Solution Structure

The initial .NET solution should remain reasonably small.

```text
OpsPilot/
├── src/
│   ├── OpsPilot.Domain/
│   ├── OpsPilot.Application/
│   ├── OpsPilot.Infrastructure/
│   ├── OpsPilot.Api/
│   ├── OpsPilot.Worker/
│   ├── Shared/                      (source linked into Api and Worker)
│   │
│   ├── OpsPilot.Integrations.Abstractions/
│   ├── OpsPilot.Integrations.Prometheus/
│   ├── OpsPilot.Integrations.Loki/
│   │
│   └── OpsPilot.AI.Abstractions/
│       ├── OpsPilot.AI.OpenAICompatible/
│       └── OpsPilot.AI.Anthropic/
│
├── frontend/
│   ├── opspilot-web/
│   └── opspilot-site/
│
├── tests/
│   ├── OpsPilot.Domain.Tests/
│   ├── OpsPilot.Application.Tests/
│   ├── OpsPilot.Infrastructure.Tests/
│   ├── OpsPilot.Integrations.Tests/
│   ├── OpsPilot.Api.Tests/
│   ├── OpsPilot.Worker.Tests/
│   ├── OpsPilot.Testing/            (shared test helpers)
│   ├── OpsPilot.Architecture.Tests/
│   ├── OpsPilot.AI.Tests/
│   └── OpsPilot.Demo.Tests/         (sample shop of the demo)
│
├── deploy/
│   ├── docker/
│   ├── compose/
│   └── terraform/
│
├── docs/
│   ├── architecture/
│   ├── adr/
│   ├── deployment/
│   └── development/
│
├── scripts/
│
├── .github/
│   └── workflows/
│
├── docker-compose.yml
├── docker-compose.dev.yml
├── docker-compose.demo.yml
├── docker-compose.demo-live.yml
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
└── README.md
```

`src/Shared` holds only host code that both processes need, such as the redacting log sink, the health response and the registration of the integration adapters. No business code goes there.

### 5.1. Project Responsibilities

| Project | Responsibility |
|---|---|
| OpsPilot.Domain | Core business model |
| OpsPilot.Application | Use cases and orchestration |
| OpsPilot.Infrastructure | Database, queue and infrastructure implementations |
| OpsPilot.Api | HTTP interface |
| OpsPilot.Worker | Background processing |
| Integrations.Abstractions | Common telemetry contracts |
| Integrations.Prometheus | Prometheus adapter |
| Integrations.Loki | Loki adapter |
| AI.Abstractions | AI analysis contracts |
| AI.OpenAICompatible | OpenAI, Gemini and local models through the OpenAI-compatible API |
| AI.Anthropic | Claude models through Anthropic's own API |

Do not create a separate project for every domain feature.

For example, Investigation, Evidence, and Analysis should initially live inside the Domain project.

**What "modular" means here (decided 2026-12-20, `OPEN_DECISIONS.md` D-59; recorded in ADR 0001):** the modules are feature folders (`Accounts/`, `Investigations/`, `Evidence/`, `Analysis/`, `AIProviders/`, `Integrations/`, `Workspaces/`, `Demo/`) repeated inside each layered project, with matching namespaces. A feature folder may use another feature's public types but not its internals; architecture tests check namespace dependencies between feature folders as well as between projects.

### 5.2. Future Projects

The following projects may be introduced when their implementations are justified:

- OpsPilot.Integrations.Elasticsearch
- OpsPilot.Integrations.OpenTelemetry
- OpsPilot.Integrations.MCP
- OpsPilot.AI.Local
- OpsPilot.Infrastructure.AWS
- OpsPilot.Infrastructure.Docker

Do not create empty projects or placeholder abstractions for future features.

---

## 6. Dependency Rules

The dependency direction must remain explicit.

```mermaid
flowchart BT
    Domain[Domain]
    Application[Application]
    Integrations[Integration Abstractions]
    AIAbstractions[AI Abstractions]
    Infrastructure[Infrastructure]
    Adapters[Prometheus / Loki adapters]
    AIProvider[AI Provider]
    API[API]
    Worker[Worker]

    Application --> Domain
    Application --> Integrations
    Application --> AIAbstractions
    Integrations --> Domain
    AIAbstractions --> Domain
    Infrastructure --> Application
    Infrastructure --> Integrations
    Infrastructure --> AIAbstractions
    Adapters --> Integrations
    AIProvider --> AIAbstractions
    API --> Application
    API --> Infrastructure
    API --> Adapters
    API --> AIProvider
    Worker --> Application
    Worker --> Infrastructure
    Worker --> Adapters
    Worker --> AIProvider
```

Provider contracts and their models (`IMetricsProvider`, `ILogsProvider`, `IAIProvider`) live in the abstraction projects, not in Application. Prometheus, Loki and AI provider implementations reference only their abstraction project; they never reference Application (decided 2026-12-20, `OPEN_DECISIONS.md` D-01). The API references the adapters only for the connection tests of integrations and AI providers (ADR 0026); investigations query providers in the Worker.

### 6.1. Mandatory Rules

1. Domain must not reference any other OpsPilot project.
2. Application may reference Domain and required abstractions.
3. Integration implementations must depend on their contracts.
4. Infrastructure implements application and integration interfaces.
5. API and Worker are composition roots.
6. Frontend communicates only through documented API contracts.
7. Infrastructure-specific dependencies must not leak into Domain.
8. No circular project references are allowed.
9. API and Worker must not reference each other's executable projects.
10. Application contracts must not expose infrastructure- or provider-specific types.

These rules should be enforced using architecture tests.

---

## 7. Core Domain Model

The initial domain should focus on a small number of concepts.

### 7.1. Investigation

Represents a request to investigate a particular operational problem.

Suggested properties:

- Id
- Title
- Description
- ServiceName
- TimeRange
- Status
- CreatedAt
- StartedAt
- CompletedAt
- FailureReason

The statuses and their transitions are defined in `DATA_MODEL.md` §5.5 (D-26).

The state transitions must be validated by domain logic.

### 7.2. Investigation Evidence

Represents a piece of telemetry collected during an investigation.

Suggested properties:

- Id
- InvestigationId
- SourceType
- SourceName
- Timestamp
- Category
- Content
- Metadata

Evidence must preserve provenance.

It must be possible to identify where a piece of information originated and when it was observed.

Large telemetry payloads should not be stored indefinitely by default.

The MVP should enforce evidence size limits and define a retention policy.

### 7.3. Investigation Result

Represents the validated analysis produced by the AI workflow.

Suggested properties:

- Id
- InvestigationId
- Summary
- Severity
- AffectedComponents
- Hypotheses
- Timeline
- RecommendedNextSteps
- DataLimitations
- ModelMetadata
- CreatedAt

### 7.4. Integration Configuration

Represents a configured external observability provider.

Suggested properties:

- Id
- Name
- ProviderType
- Endpoint
- CredentialReference
- IsEnabled
- CreatedAt
- UpdatedAt

Secret values must not be stored as ordinary configuration properties. `CredentialReference` points to an encrypted credential record: AES-GCM ciphertext plus a key-version ID, stored in PostgreSQL. The master key comes from a Docker secret (self-hosted) or AWS Secrets Manager (hosted demo) and is never stored in the database (decided 2026-12-20, `OPEN_DECISIONS.md` D-25).

### 7.5. Workspace and User

The application should support a simple ownership boundary.

A Workspace groups:

- Users.
- Integration configurations.
- Investigations.
- Workspace-level settings.

For the MVP, avoid complex enterprise organization management.

The authorization model must nevertheless prevent access to another workspace's data.

---

## 8. Investigation Execution Architecture

### 8.1. Asynchronous Processing

Investigations can involve multiple network requests and external AI calls.

They must execute asynchronously.

The API must not hold an HTTP request open while the complete investigation is running.

Expected workflow:

1. API validates the request.
2. API creates an Investigation with Queued status.
3. API persists the investigation.
4. API publishes a durable processing job.
5. API returns the investigation identifier.
6. Worker retrieves the job.
7. Worker executes the investigation.
8. Worker persists progress and results.
9. Frontend retrieves the updated status.

Step 7 uses two jobs. The first collects the evidence and, when it has finished, queues the second in the same transaction. The second analyzes the stored evidence, with its own attempts and time limit, so a failed analysis never collects again (D-69, ADR 0040). A completed investigation can be analyzed again with another AI provider: a third type of job, which collects nothing and leaves the investigation completed (D-78).

### 8.2. Queue Strategy

Use a database-backed job queue for the initial self-hosted implementation.

This avoids requiring RabbitMQ or AWS SQS for a basic Docker Compose deployment.

The queue must support:

- Durable job persistence.
- Atomic job claiming.
- Retry metadata.
- Cancellation checks.
- Job ownership or lease expiration.
- Prevention of concurrent processing of the same job.

A simple PostgreSQL implementation can use transactions and row-level locking.

No external broker (SQS, RabbitMQ or similar) is used, including in the hosted AWS deployment, unless the owner explicitly approves it through an ADR (`OPEN_DECISIONS.md` D-15).

Do not introduce a distributed messaging system merely to demonstrate knowledge of messaging systems.

### 8.3. Retry Policy

Retries must distinguish between transient and permanent failures.

Examples:

| Failure | Retry |
|---|---|
| Temporary network failure | Yes |
| HTTP 429 | Yes, respecting Retry-After |
| HTTP 5xx from provider | Usually |
| Invalid credentials | No |
| Invalid query | No |
| Invalid AI response | Limited retry |
| User cancellation | No |

Retries must be bounded.

The application must prevent duplicate investigation execution from producing inconsistent results.

### 8.4. Idempotency

Investigation processing must be designed to tolerate worker restarts and duplicate job delivery.

Requirements:

- Persist execution state.
- Use atomic job claiming.
- Prevent multiple workers from owning the same active job.
- Persist completed stages where practical.
- Avoid duplicate final result records.
- Make retries safe.

---

## 9. Observability Integration Architecture

### 9.1. Provider Abstraction

The application must not contain Prometheus-specific or Loki-specific logic.

Provider implementations should expose capabilities through explicit contracts.

Illustrative interface:

```csharp
public interface IMetricsProvider
{
    Task<MetricsQueryResult> QueryAsync(
        MetricsQuery query,
        CancellationToken cancellationToken);
}

public interface ILogsProvider
{
    Task<LogsQueryResult> QueryAsync(
        LogsQuery query,
        CancellationToken cancellationToken);
}
```

Each provider implements only the capabilities it supports.

Avoid one universal interface containing methods that every provider is expected to implement.

### 9.2. Provider Capabilities

The application should be able to determine which capabilities are available.

Examples:

- Metrics queries.
- Log searches.
- Trace searches.
- Service discovery.
- Label or field discovery.

Capabilities should be explicit and testable.

### 9.3. Prometheus Adapter

Responsibilities:

- Execute PromQL queries.
- Support instant queries.
- Support range queries.
- Parse Prometheus responses.
- Map provider errors to application errors.
- Enforce query timeouts.
- Limit result sizes.

The adapter should use the Prometheus HTTP API.

### 9.4. Loki Adapter

Responsibilities:

- Execute LogQL queries.
- Support log range queries.
- Parse returned log streams.
- Preserve labels and timestamps.
- Enforce result limits.
- Handle Loki-specific errors.

The adapter should use the Loki HTTP API.

### 9.5. Normalized Telemetry

The application should use provider-independent models for investigation processing.

However, normalization must not discard information required to interpret the original data.

Store:

- Normalized timestamp.
- Source identifier.
- Source type.
- Service or component identifier when available.
- Content or measurement.
- Relevant labels and metadata.
- Original provider reference where useful.

The normalized representation is an internal processing model, not a replacement for the source provider's data model.

### 9.6. Query Safety

All telemetry queries must have limits.

At minimum:

- Maximum time range.
- Maximum returned entries.
- Maximum response size.
- Request timeout.
- Maximum concurrent provider requests.
- Cancellation support.

User-controlled endpoints must be protected against SSRF.

The application must not blindly make requests to arbitrary internal network addresses.

---

## 10. AI Integration Architecture

### 10.1. AI Provider Boundary

AI provider implementations must be isolated behind an abstraction.

`IAIProvider` in `OpsPilot.AI.Abstractions` takes instructions, messages and a response schema, and returns text (`AI_DESIGN.md` §4). `InvestigationAnalyzer` in Application owns the analysis itself: consent, context, validation and the single correction.

### 10.2. AI Processing Pipeline

```mermaid
flowchart TB
    Start[Investigation Ready]
    Collect[Collect Telemetry]
    Normalize[Normalize Evidence]
    Limit[Apply Size and Safety Limits]
    Redact[Redact Sensitive Data]
    Prepare[Prepare Analysis Context]
    AI[AI Provider]
    Validate[Validate Structured Response]
    Evidence[Validate Evidence References]
    Persist[Persist Analysis]
    Finish[Investigation Completed]

    Start --> Collect
    Collect --> Normalize
    Normalize --> Limit
    Limit --> Redact
    Redact --> Prepare
    Prepare --> AI
    AI --> Validate
    Validate --> Evidence
    Evidence --> Persist
    Persist --> Finish
```

### 10.3. Evidence Validation

The AI provider must not be trusted to generate valid evidence references.

The application must:

1. Assign identifiers to collected evidence.
2. Include those identifiers in the analysis context.
3. Receive the AI response.
4. Validate every referenced identifier.
5. Reject or remove invalid references according to a documented policy.
6. Persist only validated references.

The AI must not be allowed to invent evidence identifiers.

### 10.4. AI Failure Handling

The following cases must be handled:

- Provider unavailable.
- Request timeout.
- Rate limit exceeded.
- Invalid structured output.
- Token limit exceeded.
- Content filtering.
- Empty response.
- Malformed evidence references.

A failed AI request must not corrupt collected telemetry or leave an investigation indefinitely in Running state.

### 10.5. AI Security

Telemetry is untrusted input.

A log entry may contain text that looks like an instruction to the AI model.

The AI workflow must:

- Clearly separate system instructions from telemetry.
- Treat telemetry as quoted data.
- Avoid granting AI direct infrastructure access.
- Give the model no tools, except evidence requests from a fixed read-only list from Phase 5.5 (ADR 0039); any other tool must be read-only and explicitly approved (`OPEN_DECISIONS.md` D-16).
- Never expose credentials or internal configuration.
- Validate all AI-generated structured output.

---

## 11. Data Persistence

### 11.1. Database

PostgreSQL is the initial persistence technology.

It stores:

- Users.
- Workspaces.
- Integration configurations.
- Investigation records.
- Investigation execution metadata.
- Evidence metadata and bounded evidence content.
- Investigation results.
- Background job records.

### 11.2. Database Design Principles

- Use relational constraints.
- Use explicit foreign keys.
- Use UTC timestamps.
- Use database transactions where consistency requires them.
- Use migrations for schema changes.
- Avoid storing large telemetry datasets unnecessarily.
- Avoid premature database partitioning.

### 11.3. Retention

The MVP must define configurable retention limits for investigation evidence and historical results.

Retention must prevent unbounded database growth.

The system must distinguish between:

- Investigation metadata.
- AI analysis results.
- Stored evidence.
- Original telemetry, which remains in external providers.

OpsPilot should not become a second telemetry storage platform.

---

## 12. API Architecture

### 12.1. API Style

The backend exposes a REST API.

API contracts must be versioned when breaking changes are introduced.

### 12.2. Initial API Resources

Illustrative endpoints:

```http
POST   /api/v1/investigations
GET    /api/v1/investigations
GET    /api/v1/investigations/{id}
POST   /api/v1/investigations/{id}/cancel
POST   /api/v1/investigations/{id}/retry

GET    /api/v1/integrations
POST   /api/v1/integrations
GET    /api/v1/integrations/{id}
PUT    /api/v1/integrations/{id}
DELETE /api/v1/integrations/{id}

POST   /api/v1/integrations/{id}/test

GET    /api/v1/health
GET    /api/v1/health/ready
```

These endpoints are proposed contracts, not permission to implement all of them immediately.

### 12.3. API Requirements

- Use DTOs rather than exposing domain entities.
- Validate incoming requests.
- Return consistent error responses.
- Support cancellation.
- Apply authentication and authorization.
- Avoid returning secret values.
- Document endpoints using OpenAPI.

### 12.4. Investigation Status Updates

The initial implementation should use polling.

The frontend periodically requests investigation status.

SignalR or server-sent events may be introduced later if polling becomes insufficient.

---

## 13. Frontend Architecture

### 13.1. Technology

- React
- TypeScript
- Vite

### 13.2. Main Areas

The frontend should initially contain:

1. Dashboard.
2. Investigations list.
3. Investigation creation.
4. Investigation details.
5. Evidence viewer.
6. Integration configuration.
7. Demo scenario selection.
8. Basic application settings.

### 13.3. Frontend Principles

- Keep API communication isolated.
- Use typed API models.
- Handle loading, empty, and error states.
- Do not duplicate backend business rules.
- Do not store integration secrets in browser storage.
- Render AI output as untrusted content.
- Avoid unnecessary global state management.

---

## 14. Deployment Architecture

### 14.1. Local Development

Docker Compose should start:

- API.
- Worker.
- PostgreSQL.
- Prometheus.
- Grafana Loki.
- Synthetic telemetry generator.
- Frontend development server.

The local environment must provide a complete demonstration of the core workflow.

### 14.2. Hosted AWS Demo

Initial target:

```mermaid
flowchart TB
    User[Demo Visitor]
    CDN[CloudFront]
    ALB[Application Load Balancer]

    subgraph AWS["AWS"]
        API[ECS Fargate - API]
        Worker[ECS Fargate - Worker]
        DB[(RDS PostgreSQL)]
        Secrets[Secrets Manager]
        Logs[CloudWatch]
    end

    User --> CDN
    CDN --> ALB
    ALB --> API

    API --> DB
    API --> Worker
    Worker --> DB

    API --> Secrets
    Worker --> Secrets

    API --> Logs
    Worker --> Logs
```

The hosted demo shows recorded investigations and calls no AI provider (ADR 0044). The diagram is a logical deployment proposal. The final networking and routing design must be validated during infrastructure implementation.

### 14.3. AWS Constraints

- Use ECS Fargate rather than managing EC2 instances.
- Use RDS PostgreSQL for hosted persistence.
- Use Secrets Manager for sensitive configuration.
- Keep database access private.
- Use HTTPS for public access.
- Use IAM roles rather than long-lived AWS access keys.
- Apply resource limits and budget alerts.
- Avoid unnecessary AWS services.

### 14.4. Self-Hosted Deployment

The self-hosted environment must use portable components.

AWS-specific services must not be mandatory.

Docker Compose is the first supported deployment method.

Kubernetes support is explicitly postponed.

---

## 15. Configuration Management

Configuration must be separated into:

- Application settings.
- Environment-specific settings.
- Secret values.
- User-managed integration configuration.

Examples of application settings:

- Database connection configuration.
- Queue polling interval.
- Investigation timeout.
- Maximum evidence size.
- Maximum investigation time range.
- AI request timeout.

Secret values must be supplied through secure configuration mechanisms.

They must not be committed to source control.

---

## 16. Error Handling and Resilience

### 16.1. Error Categories

The application should distinguish:

- Validation errors.
- Authentication errors.
- Authorization errors.
- Provider connectivity errors.
- Provider query errors.
- AI provider errors.
- Persistence errors.
- Background processing errors.
- Unexpected internal errors.

### 16.2. Resilience Requirements

- Use bounded retries.
- Use request timeouts.
- Support cancellation.
- Limit concurrency.
- Avoid retrying permanent failures.
- Preserve useful diagnostic information.
- Never expose secrets in error messages.

Circuit breakers may be introduced if provider instability demonstrates a need.

Do not add resilience mechanisms without understanding their operational behavior.

---

## 17. Testing Architecture

Testing must exist at multiple levels.

| Test Type | Purpose |
|---|---|
| Unit Tests | Domain and application behavior |
| Integration Tests | Database and infrastructure interactions |
| Contract Tests | Telemetry provider adapter behavior |
| API Tests | HTTP contracts and authorization |
| Architecture Tests | Dependency boundaries |
| AI Evaluation | Analysis quality and evidence correctness |
| End-to-End Tests | Complete investigation workflow |

External providers should be replaceable with deterministic test implementations.

AI evaluation must include predefined scenarios and expected evidence relationships.

---

## 18. Architectural Decision Records

This table is the single ADR index (decided 2026-12-20, `OPEN_DECISIONS.md` D-12). Files live at `docs/adr/NNNN-short-title.md`. Each ADR is written in the first phase that implements or depends on it; Phase 0 writes 0001, 0002, 0011 and 0012. New ADRs take the next free number and are added here.

| ADR | Decision | Written |
|---|---|---|
| 0001 | Layered monolith | Phase 0 |
| 0002 | API and Worker as separate processes | Phase 0 |
| 0003 | PostgreSQL as primary database | Phase 2 |
| 0004 | Database-backed job queue for MVP | Phase 2 |
| 0005 | Telemetry adapters and how they query | Phase 3 |
| 0006 | AI provider abstraction | First phase that implements it |
| 0007 | Self-hosted Data Plane independence | First phase that implements it |
| 0008 | Docker Compose as first deployment target | First phase that implements it |
| 0009 | AWS ECS Fargate for hosted demo | First phase that implements it |
| 0010 | Evidence-based AI analysis | First phase that implements it |
| 0011 | Project dependency graph and provider abstraction projects (D-01) | Phase 0 |
| 0012 | Serilog behind `ILogger<T>` with OpenTelemetry export (D-11) | Phase 0 |
| 0013 | AI structured output contract | First phase that implements it |
| 0014 | AI context construction and size management | First phase that implements it |
| 0015 | Sensitive telemetry redaction | First phase that implements it |
| 0016 | AI result validation and versioning | First phase that implements it |
| 0017 | Prompt versioning strategy | First phase that implements it |
| 0018 | AI evaluation framework | First phase that implements it |
| 0019 | Customer-chosen AI provider: OpenAI-compatible and Anthropic adapters; local models (D-19, D-45) | Phase 5, written |
| 0020 | Prometheus query strategy | Part of 0005 |
| 0021 | Loki query strategy | Part of 0005 |
| 0022 | Integration authentication methods | Part of 0030 |
| 0023 | Checking the addresses users enter (SSRF) | Phase 3 |
| 0024 | Telemetry normalization contracts | Part of 0005 |
| 0025 | Evidence collection: signals, partial failure, limits | Phase 4 |
| 0026 | The connection test runs in the API | Phase 3 |
| 0027 | UUID generation strategy | First phase that implements it |
| 0028 | Cookie authentication with server-side sessions (D-40) | Before Phase 2.5 |
| 0029 | Workspace authorization model: concealed workspaces (D-35) | Phase 1 |
| 0030 | Encrypting integration credentials | Phase 3 |
| 0031 | JSONB serialization strategy | First phase that implements it |
| 0032 | Evidence retention and size limits | Part of 0025 |
| 0033 | Investigation result versioning | First phase that implements it |
| 0034 | Workspace deletion and anonymization | First phase that implements it |
| 0035 | Audit event retention | First phase that implements it |
| 0036 | Seven domain states, five public API statuses (D-26) | Phase 1 |
| 0037 | HTTPS through a customer-chosen reverse proxy | Phase 2.5 |
| 0038 | Known browsers can sign in while an account is locked | Phase 2.5 |
| 0039 | The AI may ask for more evidence from a fixed list | Phase 5.5 |
| 0040 | The analysis is its own job, and what was sent is stored | Phase 5, written |

Merged duplicates: AI_DESIGN "AI provider abstraction and SDK selection" is part of 0006; INTEGRATIONS_DESIGN "Provider abstraction design" is part of 0005; DATA_MODEL "PostgreSQL-backed job queue implementation" is part of 0004. The ADR tables in AI_DESIGN §19, INTEGRATIONS_DESIGN and DATA_MODEL use these numbers.

Each ADR should contain:

- Context.
- Decision.
- Alternatives considered.
- Consequences.
- Status.

Do not create an ADR for trivial implementation details.

---

## 19. Architecture Constraints for AI Coding Agents

AI coding agents must preserve the following constraints:

1. Do not convert the application into microservices.
2. Do not introduce cloud dependencies into the Domain layer.
3. Do not allow API endpoints to execute telemetry queries directly.
4. Do not execute long-running investigations synchronously.
5. Do not trust AI-generated evidence references.
6. Do not store raw credentials in ordinary database fields.
7. Do not expose telemetry provider implementation details to the Domain layer.
8. Do not create abstractions for integrations that are not being implemented.
9. Do not introduce distributed messaging without an approved ADR.
10. Do not add Kubernetes support to the MVP.
11. Do not persist unlimited telemetry data.
12. Do not bypass authorization when accessing workspace-owned resources.

If a proposed change violates one of these constraints, the agent must explain the conflict and request approval before implementation.

---

## 20. Open Architectural Questions

The following decisions require validation during implementation:

- ~~Exact authentication mechanism for the initial self-hosted deployment.~~ Decided: ASP.NET Core Identity with cookie authentication, as designed in `AUTHENTICATION_DESIGN.md` (D-40).
- Encryption strategy for integration credentials at rest.
- Exact database-backed queue implementation.
- AI provider selection.
- Evidence retention defaults.
- Maximum telemetry payload size.
- Hosted demo isolation strategy.
- Whether investigation stages should be independently persisted.
- Whether the initial deployment requires a separate frontend hosting service.

These questions must be resolved before implementing the affected functionality.

---

## 21. Official Technical References

The following resources should be treated as primary technical references.

### .NET

- [ASP.NET Core Documentation](https://learn.microsoft.com/aspnet/core/)
- [Entity Framework Core](https://learn.microsoft.com/ef/core/)
- [Microsoft .NET Documentation](https://learn.microsoft.com/dotnet/)

### Observability

- [Prometheus HTTP API](https://prometheus.io/docs/prometheus/latest/querying/api/)
- [PromQL Documentation](https://prometheus.io/docs/prometheus/latest/querying/basics/)
- [Grafana Loki HTTP API](https://grafana.com/docs/loki/latest/api/)
- [LogQL Documentation](https://grafana.com/docs/loki/latest/query/)

### AWS

- [Amazon ECS](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/Welcome.html)
- [AWS Fargate](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/AWS_Fargate.html)
- [Amazon RDS for PostgreSQL](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/CHAP_PostgreSQL.html)
- [AWS Secrets Manager](https://docs.aws.amazon.com/secretsmanager/latest/userguide/intro.html)
- [Amazon SQS](https://docs.aws.amazon.com/AWSSimpleQueueService/latest/SQSDeveloperGuide/welcome.html)

### Infrastructure

- [Terraform Documentation](https://developer.hashicorp.com/terraform/docs)
- [AWS Provider for Terraform](https://registry.terraform.io/providers/hashicorp/aws/latest/docs)
- [Docker Compose](https://docs.docker.com/compose/)

### Testing

- [xUnit](https://xunit.net/)
- [Testcontainers for .NET](https://dotnet.testcontainers.org/)
- [Microsoft Testing Documentation](https://learn.microsoft.com/dotnet/core/testing/)

---

## 22. Definition of Architectural Completion

The architecture foundation is considered complete when:

- [ ] The .NET solution structure is established.
- [ ] Project dependencies follow the defined rules.
- [ ] Architecture tests enforce dependency boundaries.
- [ ] API and Worker can run independently.
- [ ] PostgreSQL integration works.
- [ ] Background job processing works.
- [ ] Prometheus and Loki contracts are defined.
- [ ] Provider implementations can be replaced in tests.
- [ ] AI analysis is isolated behind an abstraction.
- [ ] Docker Compose starts the development environment.
- [ ] Architectural decisions are documented.
- [ ] No unnecessary future-facing infrastructure has been introduced.

**End of Architecture Document**
