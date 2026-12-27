
# DEVELOPMENT_GUIDE.md

## 1. Purpose

This document defines the development standards, workflows, conventions, and engineering practices used to build OpsPilot.

It is intended for:

- Developers contributing to OpsPilot.
- AI coding agents implementing features.
- Reviewers evaluating code changes.
- Future maintainers of the project.

The goal is to keep development consistent, maintainable, testable, and practical for a small engineering team or a single developer.

This document complements:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `IMPLEMENTATION_PLAN.md`
- `TESTING.md`
- `SECURITY.md`
- `API_SPECIFICATION.md`
- `DATA_MODEL.md`
- `AI_DESIGN.md`
- `INTEGRATIONS_DESIGN.md`
- `DEPLOYMENT.md`

If implementation details conflict across documents, follow the documented architectural decisions and update the affected documents rather than silently introducing a new convention.

---

## 2. Engineering Principles

### 2.1 Build the simplest working solution

Prefer straightforward implementations over unnecessary abstractions.

Do not introduce:

- Generic frameworks without a demonstrated need.
- Additional infrastructure for hypothetical future requirements.
- Complex inheritance hierarchies.
- Excessive interfaces around simple internal classes.
- Premature microservice boundaries.
- Unnecessary distributed systems patterns.

Abstractions should solve actual problems.

### 2.2 Maintain architectural boundaries

OpsPilot uses a modular monolith architecture.

The codebase should preserve clear boundaries between:

- Domain logic.
- Application workflows.
- Infrastructure implementations.
- HTTP API.
- Background processing.
- External integrations.
- AI provider implementations.

A modular monolith does not mean that every class needs its own abstraction. It means that responsibilities and dependencies remain explicit.

### 2.3 Prefer explicit behavior

Prefer code that makes important behavior visible.

Examples:

- Explicit validation.
- Explicit authorization.
- Explicit cancellation.
- Explicit error handling.
- Explicit transaction boundaries.
- Explicit external service dependencies.

Avoid hidden side effects and overly clever implementations.

### 2.4 Design for testability

Business logic should be testable without:

- A running web server.
- A real database.
- Real Prometheus or Loki instances.
- A paid AI provider.
- External network access.

Use integration tests when infrastructure behavior must be verified.

### 2.5 Security is part of implementation

Security requirements are not optional cleanup tasks.

Every feature involving data access, credentials, integrations, AI, or external network requests must consider security during initial implementation.

---

## 3. Technology Stack

### 3.1 Backend

| Technology | Purpose |
|---|---|
| C# | Primary backend language |
| .NET | Application runtime |
| ASP.NET Core | HTTP API |
| Entity Framework Core | Database access |
| PostgreSQL | Application persistence |
| xUnit | Automated testing |
| Testcontainers | Infrastructure integration tests |
| Serilog (behind `ILogger<T>`) + OpenTelemetry | Structured logging via Serilog, exported over OTLP; OpenTelemetry for metrics and traces (D-11) |

Use .NET 11 (decided 2026-12-20, `OPEN_DECISIONS.md` D-02), pinned in `global.json`.

Do not introduce preview frameworks or packages without an explicit decision.

### 3.2 Frontend

| Technology | Purpose |
|---|---|
| TypeScript | Application language |
| React | UI framework |
| Vite | Development and build tooling |
| React Router | Client-side routing |
| TanStack Query | Server-state management |
| Vitest | Unit testing |
| React Testing Library | Component testing |
| Playwright | End-to-end testing |

The frontend should remain relatively lightweight.

Avoid adding state management libraries or UI frameworks unless the application complexity justifies them.

### 3.3 Infrastructure

| Technology | Purpose |
|---|---|
| Docker | Containerization |
| Docker Compose | Local and self-hosted deployment |
| Terraform | AWS infrastructure |
| AWS ECS Fargate | Hosted demo runtime |
| Amazon RDS | Hosted demo database |
| GitHub Actions | CI/CD |
| Prometheus | Metrics integration |
| Grafana Loki | Log integration |

---

## 4. Repository Structure

The repository should follow a clear and predictable structure.

```text
OpsPilot/
├── src/
│   ├── OpsPilot.Domain/
│   ├── OpsPilot.Application/
│   ├── OpsPilot.Infrastructure/
│   ├── OpsPilot.Api/
│   ├── OpsPilot.Worker/
│   ├── OpsPilot.Integrations.Abstractions/
│   ├── OpsPilot.Integrations.Prometheus/
│   ├── OpsPilot.Integrations.Loki/
│   ├── OpsPilot.AI.Abstractions/
│   ├── OpsPilot.AI.OpenAICompatible/
│   └── OpsPilot.AI.Anthropic/
│
├── frontend/
│   └── opspilot-web/
│
├── tests/
│   ├── OpsPilot.Domain.Tests/
│   ├── OpsPilot.Application.Tests/
│   ├── OpsPilot.Infrastructure.Tests/
│   ├── OpsPilot.Api.Tests/
│   ├── OpsPilot.Integrations.Tests/
│   ├── OpsPilot.Architecture.Tests/
│   └── OpsPilot.AI.Tests/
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
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── .editorconfig
├── .gitignore
├── docker-compose.yml
└── README.md
```

The structure may evolve when implementation reveals a concrete need.

Do not create empty projects solely to match this proposed structure. Introduce projects when their responsibilities are implemented or clearly needed.

### 4.1 Project Responsibilities

**OpsPilot.Domain**

Contains:

- Domain entities.
- Value objects.
- Domain enums.
- Domain exceptions.
- Domain rules.
- Aggregate behavior.

Must not depend on infrastructure, ASP.NET Core, EF Core, or external providers.

**OpsPilot.Application**

Contains:

- Application use cases.
- Commands and queries.
- Application services.
- Read models returned by use cases (HTTP request/response DTOs live in Api, D-58).
- Validation.
- Application-level interfaces.
- Authorization-related application rules.

Depends on Domain.

**OpsPilot.Infrastructure**

Contains:

- EF Core persistence.
- Database configurations.
- Repository implementations where justified.
- Background job persistence.
- Encryption implementations.
- Infrastructure services.

Implements interfaces defined by the appropriate inner layer.

**OpsPilot.Api**

Contains:

- HTTP endpoints.
- API request and response mapping.
- Authentication setup.
- Dependency injection composition.
- Middleware.
- OpenAPI configuration.

Must not contain business logic.

**OpsPilot.Worker**

Contains:

- Background processing host.
- Job polling and claiming.
- Worker lifecycle management.
- Dependency injection composition.
- Graceful shutdown behavior.

Must not contain business rules that belong in Application or Domain.

**Integration Projects**

Contain provider-specific implementations.

External provider details must not leak into Domain.

**AI Projects**

Contain AI contracts, orchestration-related abstractions, and provider-specific implementations.

AI provider SDK details must not leak into Domain.

---

## 5. Dependency Rules

The dependency graph and its rules are defined in `ARCHITECTURE.md` §6, which is authoritative (decided 2026-12-20, `OPEN_DECISIONS.md` D-01). In short:

1. Domain has no project dependencies.
2. Application depends on Domain and on the Integrations and AI abstraction projects.
3. Provider contracts (`IMetricsProvider`, `ILogsProvider`, `IAIProvider`) and their models live in `OpsPilot.Integrations.Abstractions` and `OpsPilot.AI.Abstractions`, which depend only on Domain.
4. Prometheus, Loki and AI provider implementations reference only their abstraction project, never Application.
5. Infrastructure implements Application interfaces (persistence, job queue, clock). Application must not reference Infrastructure.
6. API and Worker are composition roots and must not reference each other's executable projects.
7. Do not expose infrastructure- or provider-specific types through application contracts.
8. No circular project references.

If an abstraction is needed by multiple modules, place it in the narrowest appropriate shared project rather than creating a general-purpose shared project by default.

---

## 6. C# Coding Standards

### 6.1 General Style

Follow standard Microsoft C# conventions.

Use:

- PascalCase for types and public members.
- camelCase for local variables and parameters.
- `_camelCase` for private instance fields.
- Meaningful names.
- Explicit access modifiers.
- Nullable reference types.
- Async APIs for I/O operations.

Avoid:

- Unnecessary abbreviations.
- Single-letter names outside short mathematical or loop contexts.
- Large methods with unrelated responsibilities.
- Deeply nested conditional logic.
- Magic strings and unexplained numeric values.
- Comments, by default (see §6.1.1).
- Enum switches that hide a member in the discard arm: list every member, and keep `_` only for undefined values.

#### 6.1.1 Comments

Write no comments by default, including `///` summaries. Express the intent through names, types and tests.

A comment is allowed only when all of these are true:

- The code looks wrong or removable, and changing it would cause a bug.
- No name, type or small refactoring can say it instead.
- It explains why, in one line.

Never comment what the code does, what a class is for, what a test checks, or how the code changed. This applies to tests too.

### 6.2 Naming

Examples:

```csharp
public sealed class CreateInvestigationCommand
{
    public string WorkspaceId { get; init; } = string.Empty;
}

public interface IInvestigationRepository
{
    Task<Investigation?> GetByIdAsync(
        InvestigationId id,
        CancellationToken cancellationToken);
}

internal sealed class InvestigationRepository
{
    private readonly AppDbContext _dbContext;
}
```

Use names that describe intent.

Prefer `CollectInvestigationEvidenceAsync` over `ProcessDataAsync`.

### 6.3 Nullable Reference Types

Enable nullable reference types in all projects.

```xml
<PropertyGroup>
    <Nullable>enable</Nullable>
</PropertyGroup>
```

Do not suppress nullable warnings without understanding why they occur.

Avoid using `null!` as a general workaround.

Represent optional values explicitly.

### 6.4 Async and Cancellation

All I/O-bound operations should use asynchronous APIs where available.

Use `CancellationToken` throughout asynchronous application workflows.

Example:

```csharp
public async Task<Investigation?> GetByIdAsync(
    InvestigationId id,
    CancellationToken cancellationToken)
{
    return await _dbContext.Investigations
        .SingleOrDefaultAsync(
            x => x.Id == id,
            cancellationToken);
}
```

Rules:

- Do not use `.Result` or `.Wait()` for asynchronous operations.
- Do not introduce unnecessary `Task.Run` around I/O operations.
- Propagate cancellation tokens.
- Do not swallow `OperationCanceledException` without a specific reason.
- Do not use unbounded background tasks.
- Ensure Worker shutdown can stop or safely release ongoing work.

### 6.5 Exceptions

Use exceptions for exceptional conditions, not ordinary business branching.

Prefer domain-specific exceptions where they clarify behavior.

Examples:

- `InvestigationNotFoundException`
- `InvalidInvestigationStateException`
- `IntegrationConnectionException`
- `AiProviderException`

Do not expose internal exception messages or stack traces to API consumers.

Handle exceptions at appropriate application boundaries.

### 6.6 Dependency Injection

Use constructor injection.

Prefer explicit service registrations.

Avoid:

- Service locator patterns.
- Resolving arbitrary services from `IServiceProvider` inside business logic.
- Static service containers.
- Excessive registration abstractions.

Keep registration methods grouped by responsibility.

For example:

```csharp
services.AddApplication();
services.AddInfrastructure(configuration);
services.AddPrometheusIntegration();
services.AddLokiIntegration();
services.AddAiProvider(configuration);
```

These methods should be introduced when they improve organization, not simply because every project must have one.

### 6.7 Configuration

Use strongly typed options for structured configuration.

Example:

```csharp
public sealed class AiProviderOptions
{
    public const string SectionName = "AiProvider";

    public string Provider { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public int TimeoutSeconds { get; init; } = 60;
}
```

Validate configuration during application startup.

Do not read configuration values directly throughout business logic.

Sensitive values must use secure configuration providers.

### 6.8 LINQ and Collections

Prefer readable LINQ expressions.

Avoid complex queries that are difficult to inspect or debug.

Be aware of EF Core query translation and database execution.

Do not materialize large database result sets unnecessarily.

Use pagination and bounded result sizes.

Use immutable or read-only collections where they improve safety.

### 6.9 EF Core

Follow these rules:

- Use explicit entity configurations.
- Keep database mappings outside Domain entities.
- Use migrations for schema changes.
- Avoid loading unnecessary navigation properties.
- Avoid N+1 query patterns.
- Use `AsNoTracking()` for read-only queries where appropriate.
- Use projections for API and application read models.
- Apply workspace filtering consistently.
- Use transactions where application invariants require atomic persistence.

Do not introduce a generic repository for every entity automatically.

Use repositories when they provide meaningful domain or persistence boundaries.

### 6.10 API Endpoint Design

Prefer thin endpoint handlers.

Endpoints should:

1. Validate incoming requests.
2. Establish the authenticated user context.
3. Invoke an application use case.
4. Map the result to an API response.
5. Return the appropriate HTTP status.

Business logic must remain outside endpoint handlers.

Use consistent error response contracts defined in `API_SPECIFICATION.md`.

---

## 7. Application Layer Standards

### 7.1 Use Cases

Represent meaningful application workflows explicitly.

Examples:

- Create an investigation.
- Start an investigation.
- Cancel an investigation.
- Configure an integration.
- Test an integration connection.
- Retrieve an investigation result.

A use case should coordinate domain behavior and infrastructure abstractions.

Avoid creating a separate class for every trivial method.

### 7.2 Validation

Validate input at the application boundary.

Validation should cover:

- Required values.
- Length constraints.
- Allowed enum values.
- Time range constraints.
- Query limits.
- Integration configuration.
- Workspace ownership.
- Resource limits.

Do not rely exclusively on frontend validation.

### 7.3 Authorization

Authorization must be enforced server-side.

Every workspace-scoped operation must verify that the authenticated user has access to the relevant workspace.

Do not trust workspace IDs supplied by the frontend.

Avoid implementing authorization only in controllers or React components.

### 7.4 Transactions

Use transactions where multiple writes must succeed or fail together.

Examples:

- Creating an investigation and its background job.
- Persisting an investigation result and updating investigation state.
- Updating related integration configuration records.

Avoid unnecessarily long database transactions around external HTTP or AI provider calls.

Never hold a database transaction open while waiting for an external provider.

---

## 8. Domain Modeling Standards

### 8.1 Domain Entities

Domain entities should:

- Protect their invariants.
- Expose meaningful behavior.
- Avoid infrastructure dependencies.
- Avoid unnecessary public setters.
- Avoid becoming simple mutable data containers when behavior matters.

Example:

```csharp
public sealed class Investigation
{
    public InvestigationId Id { get; private set; }

    public InvestigationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public void Start()
    {
        if (Status != InvestigationStatus.Pending)
        {
            throw new InvalidInvestigationStateException();
        }

        Status = InvestigationStatus.Running;
    }
}
```

The example illustrates encapsulation. Actual constructors, identifiers, and lifecycle transitions should follow `DATA_MODEL.md`.

### 8.2 Value Objects

Use value objects for concepts with meaningful validation or identity semantics.

Potential examples:

- `InvestigationId`
- `WorkspaceId`
- `TimeRange`
- `IntegrationEndpoint`

Do not introduce value objects for every primitive property.

### 8.3 State Transitions

State transitions must be explicit and validated.

Do not assign lifecycle states directly from arbitrary application code.

Centralize important transition rules in the domain model or a clearly defined domain service.

### 8.4 Domain Events

Do not introduce a general event-driven architecture for the MVP.

Use domain events only when they provide a concrete benefit.

The database-backed job queue is the primary mechanism for background work.

---

## 9. Integration Development Standards

### 9.1 Provider Independence

Application workflows must depend on provider-neutral contracts.

Prometheus-specific and Loki-specific details belong in their respective integration projects.

Avoid exposing provider-specific response types outside adapter implementations.

### 9.2 HTTP Clients

Use `IHttpClientFactory` or typed HTTP clients.

Configure:

- Timeouts.
- Cancellation.
- Authentication.
- TLS validation.
- Safe retry behavior.
- Response size limits.

Do not create a new unmanaged `HttpClient` for every request.

### 9.3 External Endpoint Security

Every configured external endpoint must be validated.

Protect against:

- SSRF.
- Loopback access.
- Private network access where not explicitly allowed.
- Cloud metadata endpoint access.
- Redirect-based validation bypass.
- DNS rebinding.
- Unexpected protocols.

Endpoint validation must not rely exclusively on frontend validation.

### 9.4 Query Safety

Telemetry queries must be bounded.

Enforce:

- Maximum time range.
- Maximum query length.
- Maximum result count.
- Maximum response size.
- Request timeout.
- Cancellation.

Do not allow arbitrary unbounded query execution.

### 9.5 Error Handling

Normalize provider failures into application-level error categories.

Examples:

- Authentication failure.
- Permission denied.
- Provider unavailable.
- Request timeout.
- Invalid query.
- Response too large.
- Rate limited.

Do not return raw provider responses to users without filtering.

---

## 10. AI Development Standards

### 10.1 AI Is Not a Source of Truth

AI output must be treated as an interpretation of collected evidence.

It must not be treated as verified telemetry.

The application must validate AI output before persistence or presentation.

### 10.2 Structured Output

Use strongly defined response contracts.

Validate:

- Required fields.
- Allowed enum values.
- Evidence references.
- Maximum text lengths.
- Maximum collection sizes.
- Confidence representation.
- Schema version.

Reject invalid or structurally incomplete output.

### 10.3 Evidence References

Evidence identifiers must be generated by OpsPilot.

AI-generated evidence references must be checked against the actual evidence set.

Unknown references must never be accepted as supporting evidence.

### 10.4 Prompt Injection

Treat telemetry content as untrusted input.

Logs, metric labels, traces, and provider responses may contain malicious instructions.

Do not allow telemetry content to override system instructions.

Do not execute arbitrary commands or actions based on AI-generated content.

### 10.5 AI Provider Abstraction

Keep provider-specific SDK usage behind provider implementations.

Application workflows should depend on provider-neutral interfaces.

Do not couple Domain entities to a specific AI provider.

### 10.6 Deterministic Testing

Use fake AI providers for normal unit and integration tests.

Live provider tests should be optional and explicitly configured.

Do not make the regular CI pipeline depend on paid AI API calls.

---

## 11. Background Processing Standards

### 11.1 Job Lifecycle

The PostgreSQL-backed job queue must handle:

- Job creation.
- Atomic claiming.
- Lease expiration.
- Retry scheduling.
- Cancellation.
- Completion.
- Permanent failure.
- Crash recovery.

Follow `DATA_MODEL.md` and `ARCHITECTURE.md`.

### 11.2 Idempotency

Background operations should be designed to tolerate duplicate execution.

Do not assume that a Worker will execute a job exactly once.

Use idempotency keys or equivalent safeguards where necessary.

### 11.3 Retry Policy

Retry only failures that may be transient.

Examples:

- Temporary network errors.
- Provider rate limits.
- Temporary provider unavailability.

Do not repeatedly retry permanent failures such as invalid credentials or malformed requests.

Use bounded retries and backoff.

### 11.4 Worker Resource Management

The Worker must:

- Limit concurrent jobs.
- Respect cancellation.
- Use bounded telemetry collection.
- Apply provider timeouts.
- Avoid unbounded memory growth.
- Release or allow expiration of leases after failures.

---

## 12. Frontend Development Standards

### 12.1 TypeScript

Use strict TypeScript configuration.

Avoid `any` unless there is a specific and documented reason.

Prefer explicit types for API contracts and component props.

### 12.2 Component Design

Components should have clear responsibilities.

Separate:

- Presentation.
- Data fetching.
- User interaction.
- Domain-specific UI behavior.

Avoid components that contain large amounts of unrelated business logic.

### 12.3 Server State

Use TanStack Query or the selected server-state library for API data.

Avoid duplicating server state in local component state.

Use local state for transient UI concerns such as:

- Open dialogs.
- Form inputs.
- Selected tabs.
- Temporary filters.

### 12.4 API Client

Keep HTTP communication in a dedicated API client layer.

Do not scatter raw `fetch` calls throughout unrelated components.

The API client should handle:

- Base URL.
- Authentication.
- Error mapping.
- Request cancellation.
- Response parsing.

### 12.5 Loading and Error States

Every data-driven screen should account for:

- Initial loading.
- Empty state.
- Successful response.
- Error state.
- Retry where appropriate.
- Permission errors.

Do not assume requests always succeed.

### 12.6 Accessibility

Use semantic HTML.

Ensure:

- Keyboard navigation.
- Visible focus states.
- Accessible labels.
- Appropriate contrast.
- Meaningful error messages.
- Screen-reader-compatible controls.

Do not use color as the only way to communicate status.

### 12.7 Visual Consistency

Use shared design tokens for:

- Colors.
- Spacing.
- Typography.
- Borders.
- Radius.
- Elevation.

Prefer reusable components for recurring UI patterns.

Avoid building a large custom design system before the core workflows exist.

---

## 13. API Contract Management

### 13.1 Contract First

API changes must be reflected in `API_SPECIFICATION.md`.

When practical, use OpenAPI as the machine-readable contract.

### 13.2 Versioning

The initial API prefix is:

```text
/api/v1
```

Do not introduce unnecessary versioning mechanisms for internal application services.

### 13.3 Backward Compatibility

Avoid breaking existing frontend functionality when changing API contracts.

When a breaking change is unavoidable:

1. Update API documentation.
2. Update backend contracts.
3. Update frontend API clients.
4. Update tests.
5. Document migration implications.

### 13.4 Error Contracts

All API errors should follow the shared error response structure.

Do not return inconsistent ad hoc error objects.

---

## 14. Database Development Standards

### 14.1 Schema Changes

All database schema changes must use EF Core migrations.

Migration files must be committed to source control.

### 14.2 Migration Naming

Use descriptive migration names.

Examples:

```text
InitialSchema
AddInvestigationEvidence
AddBackgroundJobLeases
AddIntegrationCredentialEncryption
```

### 14.3 Migration Safety

Before committing a migration:

- Inspect generated SQL where appropriate.
- Check indexes and constraints.
- Consider existing data.
- Avoid unnecessary table rebuilds.
- Consider rollback implications.
- Verify the migration in integration tests.

### 14.4 Workspace Isolation

Workspace-scoped records must be queried within the authenticated workspace context.

Do not rely on frontend filtering.

Use database constraints and indexes to support isolation where appropriate.

### 14.5 Seed Data

Seed data should be limited to what is necessary.

Use synthetic data for:

- Local development.
- Integration tests.
- Hosted demo scenarios.

Do not seed production environments with real credentials or customer telemetry.

---

## 15. Configuration and Secrets

### 15.1 Configuration Files

Use:

- `appsettings.json` for non-sensitive defaults.
- `appsettings.Development.json` for local development defaults where appropriate.
- Environment variables for deployment-specific values.
- Secret providers for sensitive configuration.

### 15.2 Environment Variables

Follow standard .NET hierarchical configuration conventions.

Example:

```text
ConnectionStrings__DefaultConnection
AiProvider__Provider
AiProvider__Model
AiProvider__ApiKey
DataProtection__KeysPath
```

Exact configuration names should be centralized and documented.

### 15.3 Secret Handling

Never:

- Commit secrets.
- Print secrets in logs.
- Return secrets through API responses.
- Include credentials in AI prompts.
- Store integration credentials as plaintext.
- Put secrets into container image layers.

Use redacted representations when displaying integration configuration.

---

## 16. Testing Requirements

Testing must follow `TESTING.md`.

Every meaningful feature should include appropriate tests.

Minimum expectations:

| Change | Required tests |
|---|---|
| Domain behavior | Unit tests |
| Application use case | Application tests |
| Database mapping | Integration tests |
| API endpoint | API tests |
| Integration adapter | Provider contract tests |
| AI output processing | Schema and evidence validation tests |
| Authorization | Security tests |
| Frontend component | Component tests |
| User workflow | E2E tests where valuable |
| Architecture dependency | Architecture tests |

### 16.1 Test Quality

Tests should:

- Be deterministic.
- Have clear names.
- Avoid unnecessary external dependencies.
- Verify observable behavior.
- Avoid testing implementation details.
- Fail with useful messages.

### 16.2 Test Data

Use factories or builders where they simplify setup.

Avoid one enormous global test fixture.

Keep test data isolated.

### 16.3 Coverage

Coverage is a diagnostic tool, not the primary measure of quality.

Prioritize:

- Domain invariants.
- Authorization.
- Security-sensitive behavior.
- Job processing.
- Evidence validation.
- Integration error handling.

Do not write meaningless tests merely to increase coverage.

---

## 17. Logging and Observability

### 17.1 Structured Logging

Use structured logs with meaningful properties.

Example:

```csharp
_logger.LogInformation(
    "Investigation {InvestigationId} started for workspace {WorkspaceId}",
    investigationId,
    workspaceId);
```

Avoid string interpolation for structured log messages.

### 17.2 Correlation

Propagate correlation identifiers through:

- HTTP requests.
- Application workflows.
- Background jobs.
- Integration requests.
- AI provider requests where appropriate.

### 17.3 Sensitive Information

Never log:

- Credentials.
- Access tokens.
- Encryption keys.
- Raw authorization headers.
- Unredacted sensitive telemetry.
- Full AI provider requests containing confidential data.

### 17.4 Error Context

Log enough context to diagnose failures without exposing secrets or sensitive customer information.

---

## 18. Git Workflow

### 18.1 Branching

Use short-lived feature branches.

Suggested naming:

```text
feature/investigation-creation
feature/prometheus-integration
feature/ai-result-validation
fix/job-lease-expiration
chore/docker-hardening
docs/deployment-guide
```

Avoid long-lived branches that diverge significantly from the main branch.

### 18.2 Commit Messages

Use clear, action-oriented commit messages.

Recommended format:

```text
feat: add investigation creation
fix: handle expired worker leases
test: cover evidence reference validation
docs: update deployment instructions
refactor: simplify integration configuration
chore: update container build
```

Each commit should ideally represent one coherent change.

### 18.3 Pull Requests

A pull request should include:

- Summary.
- Motivation.
- Main implementation changes.
- Tests performed.
- Configuration or migration changes.
- Security considerations.
- Screenshots for meaningful UI changes.

Keep pull requests small enough to review effectively.

### 18.4 Code Review

Reviewers should check:

- Correctness.
- Architectural boundaries.
- Security.
- Test coverage.
- Error handling.
- Cancellation behavior.
- Resource usage.
- Documentation updates.

Do not approve code solely because it compiles.

---

## 19. Documentation Standards

Documentation should remain synchronized with implementation.

Update relevant documents when changing:

- Architecture.
- API contracts.
- Data model.
- Security behavior.
- AI workflow.
- Integrations.
- Deployment.
- Development conventions.

### 19.1 Architecture Decision Records

Use ADRs for decisions with meaningful long-term consequences.

Files live at `docs/adr/NNNN-short-title.md` (for example `docs/adr/0001-layered-monolith.md`). The numbered index and the phase in which each ADR is written are in `ARCHITECTURE.md` §18, the single list (decided 2026-12-20, `OPEN_DECISIONS.md` D-12).

Each ADR should contain:

- Context.
- Decision.
- Alternatives considered.
- Consequences.
- Status.

Do not create ADRs for trivial implementation details.

### 19.2 Documentation Accuracy

Clearly distinguish:

- Implemented functionality.
- Planned functionality.
- Experimental functionality.
- Unsupported functionality.

Do not document planned features as if they already exist.

---

## 20. Dependency Management

### 20.1 Backend Dependencies

Use central package management through `Directory.Packages.props`.

Keep dependency versions consistent.

Avoid unnecessary NuGet packages.

### 20.2 Frontend Dependencies

Use a committed lockfile.

Avoid installing dependencies that duplicate existing functionality.

Review package maintenance and security before adding new dependencies.

### 20.3 Updates

Update dependencies regularly.

Prioritize:

- Security fixes.
- Supported runtime versions.
- Critical bug fixes.

Avoid combining large dependency upgrades with unrelated feature work.

### 20.4 Dependency Review

Before introducing a dependency, consider:

1. Is it actively maintained?
2. Is it necessary?
3. Does the framework already provide the functionality?
4. Does it introduce security or licensing concerns?
5. Does it increase operational complexity?

---

## 21. Performance Guidelines

Performance optimization should be evidence-driven.

Avoid speculative optimization.

Important areas:

- Database query efficiency.
- Bounded telemetry responses.
- AI context size.
- HTTP client timeouts.
- Background job concurrency.
- Memory usage.
- Investigation execution duration.

### 21.1 Database

- Use appropriate indexes.
- Avoid unnecessary entity tracking.
- Use projections.
- Paginate large result sets.
- Inspect expensive queries.
- Avoid N+1 access patterns.

### 21.2 Telemetry

- Limit time ranges.
- Limit result counts.
- Limit response sizes.
- Avoid fetching entire log streams.
- Use provider-side filtering.
- Cancel obsolete queries.

### 21.3 AI

- Keep prompts bounded.
- Prioritize relevant evidence.
- Avoid sending duplicate telemetry.
- Enforce token budgets.
- Avoid unnecessary repeated provider calls.

### 21.4 Background Processing

- Limit concurrent jobs.
- Use bounded retries.
- Avoid excessive polling.
- Monitor queue latency.
- Prevent duplicate processing from corrupting results.

---

## 22. Error Handling Standards

Errors should be classified and handled consistently.

Categories include:

- Validation errors.
- Authorization errors.
- Resource not found.
- Conflict or invalid state.
- Integration failures.
- AI provider failures.
- Persistence failures.
- Unexpected internal failures.

### 22.1 User-facing Errors

Messages should explain what happened and whether the user can retry.

Avoid exposing:

- Internal stack traces.
- Database details.
- Secrets.
- Raw provider exceptions.
- Internal infrastructure identifiers.

### 22.2 Retryability

Clearly distinguish transient errors from permanent failures.

Do not retry:

- Invalid credentials indefinitely.
- Invalid queries.
- Unauthorized operations.
- Schema validation failures without a corrective action.

### 22.3 Failure Preservation

When an investigation fails during an external operation, preserve already collected evidence where possible.

Failure handling should not silently discard useful investigation data.

---

## 23. AI Coding Agent Rules

AI coding agents are expected to follow these rules strictly.

### 23.1 Before Implementation

1. Read the relevant project documentation.
2. Inspect the existing repository structure.
3. Identify the affected architectural layers.
4. Check existing interfaces and conventions.
5. Understand related tests.
6. Identify security implications.
7. Avoid assuming that planned functionality already exists.

### 23.2 During Implementation

- Implement one coherent task at a time.
- Follow existing naming conventions.
- Reuse established abstractions.
- Avoid unnecessary refactoring.
- Preserve dependency boundaries.
- Add appropriate tests.
- Respect cancellation.
- Handle errors explicitly.
- Keep changes small and reviewable.
- Avoid introducing unrequested infrastructure.

### 23.3 Prohibited Shortcuts

Do not:

- Put business logic in API endpoints.
- Reference Infrastructure from Domain.
- Expose database entities directly through the API.
- Bypass workspace authorization.
- Store credentials in plaintext.
- Trust AI-generated evidence references.
- Execute arbitrary AI-generated commands.
- Use unbounded telemetry queries.
- Use `.Result` or `.Wait()` for asynchronous code.
- Ignore compiler warnings without justification.
- Remove tests to make a build pass.
- Introduce fake implementations into production code without a clear design reason.
- Claim tests passed without actually running them.

### 23.4 After Implementation

Before reporting completion:

1. Build affected projects.
2. Run relevant automated tests.
3. Inspect the final diff.
4. Check for accidental secrets.
5. Verify architectural boundaries.
6. Update documentation if necessary.
7. Report known limitations.

If a test cannot be executed, state that explicitly.

### 23.5 Handling Ambiguity

When requirements are incomplete:

- Prefer the simplest interpretation consistent with project documentation.
- Avoid inventing new product behavior.
- Avoid introducing architecture solely to resolve hypothetical future requirements.
- Record meaningful unresolved decisions.
- Ask for clarification only when the ambiguity materially affects correctness, security, or architecture.

---

## 24. Definition of Done

A development task is complete when:

- [ ] The requested behavior is implemented.
- [ ] The implementation follows architectural boundaries.
- [ ] Input validation is implemented.
- [ ] Authorization is enforced where required.
- [ ] Error handling is appropriate.
- [ ] Cancellation is supported for asynchronous workflows.
- [ ] Relevant tests are added or updated.
- [ ] Relevant tests pass.
- [ ] No secrets or sensitive information are exposed.
- [ ] Logging is appropriate and sanitized.
- [ ] Documentation is updated where necessary.
- [ ] No unrelated changes are included.
- [ ] Known limitations are documented.

A feature is not complete merely because its happy path works.

---

## 25. Recommended Development Sequence

For a single developer, the recommended workflow is:

1. Select one task from `IMPLEMENTATION_PLAN.md`.
2. Read the relevant architecture and design documents.
3. Define the expected behavior.
4. Implement the smallest useful vertical slice.
5. Add tests.
6. Run the affected test suite.
7. Review security and architectural implications.
8. Update documentation.
9. Commit the change.
10. Move to the next task.

Prefer completing small end-to-end workflows over building large layers of unused infrastructure.

For example, implement investigation creation through the API, persistence, and tests before attempting to build every possible domain abstraction.

---

## 26. Out of Scope

This guide does not mandate:

- A specific enterprise branching strategy.
- Mandatory microservices.
- Mandatory CQRS frameworks.
- A generic repository for every entity.
- A general-purpose event bus.
- A complex domain event framework.
- A large custom frontend design system.
- Strict test coverage percentages.
- A specific commercial code quality platform.
- Mandatory pair programming or formal review processes for a single developer.

The engineering process should remain proportional to the size and maturity of the project.

---

## 27. Official References

### C# and .NET

- C# documentation: https://learn.microsoft.com/en-us/dotnet/csharp/
- .NET documentation: https://learn.microsoft.com/en-us/dotnet/
- C# coding conventions: https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions
- .NET dependency injection: https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection
- .NET configuration: https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration

### ASP.NET Core and EF Core

- ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/
- EF Core: https://learn.microsoft.com/en-us/ef/core/
- EF Core migrations: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/
- EF Core performance: https://learn.microsoft.com/en-us/ef/core/performance/

### Frontend

- TypeScript: https://www.typescriptlang.org/docs/
- React: https://react.dev/learn
- Vite: https://vite.dev/guide/
- TanStack Query: https://tanstack.com/query/latest/docs/framework/react/overview
- Playwright: https://playwright.dev/docs/intro

### Testing

- xUnit: https://xunit.net/
- Testcontainers for .NET: https://dotnet.testcontainers.org/
- Vitest: https://vitest.dev/
- React Testing Library: https://testing-library.com/docs/react-testing-library/intro/
- Playwright: https://playwright.dev/

### Security

- OWASP Top 10: https://owasp.org/www-project-top-ten/
- OWASP Application Security Verification Standard: https://owasp.org/www-project-application-security-verification-standard/
- OWASP SSRF Prevention Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html

### Git and CI/CD

- Git documentation: https://git-scm.com/doc
- GitHub Actions: https://docs.github.com/en/actions
- Conventional Commits: https://www.conventionalcommits.org/

---

## 28. Document Maintenance

Update this document when:

- Development conventions change.
- New frameworks or major dependencies are introduced.
- Repository structure changes.
- Architectural boundaries change.
- Testing standards change.
- Security requirements change.
- AI coding agent workflows change.

This document defines the default engineering practices for OpsPilot. Deviations should be intentional, justified, and documented when they have lasting architectural or operational consequences.
