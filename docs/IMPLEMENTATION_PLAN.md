
# OpsPilot — Implementation Plan

> **Document status:** Draft  
> **Version:** 1.0  
> **Depends on:**
> - `PROJECT_SPEC.md`
> - `ARCHITECTURE.md`
>
> **Target:** A working, publicly accessible AI-powered observability investigation platform with a self-hosted deployment option.

---

## 1. Implementation Strategy

### 1.1. Development Approach

OpsPilot must be developed incrementally.

Each phase must produce a working and testable result. Avoid implementing multiple infrastructure components, integrations, or architectural abstractions before they are required by a working use case.

The primary development strategy is:

1. Build the smallest working backend.
2. Establish the investigation lifecycle.
3. Add telemetry integrations.
4. Implement evidence collection and normalization.
5. Introduce AI analysis.
6. Build the user interface.
7. Create a realistic demonstration environment.
8. Deploy the application to AWS.
9. Harden the self-hosted deployment.
10. Improve documentation and engineering quality.

### 1.2. Development Constraints

- One primary developer.
- AI coding agents may assist with implementation.
- C# and ASP.NET Core are the primary backend technologies.
- React and TypeScript are used for the frontend.
- Docker Compose is the primary local deployment mechanism.
- AWS is used for the hosted demonstration environment.
- External AI services are used initially.
- The MVP must remain achievable without a paid enterprise infrastructure stack.

### 1.3. Definition of an Implementation Phase

Every phase must contain:

- Objective.
- Prerequisites.
- Implementation tasks.
- Expected deliverables.
- Acceptance criteria.
- Required tests.
- Explicit exclusions.

A phase is complete only when its acceptance criteria are satisfied.

Do not mark a phase complete merely because the code compiles.

---

# 2. Phase Overview

| Phase | Name | Priority | Expected Result |
|---|---|---|---|
| 0 | Project Foundation | Must | Repository and development environment |
| 1 | Core Backend | Must | Working investigation API |
| 2 | Persistence and Background Processing | Must | Durable asynchronous execution |
| 2.5 | Authentication | Must | Real sign-in replaces development authentication |
| 3 | Observability Integrations | Must | Prometheus and Loki connectivity |
| 4 | Evidence Collection | Must | Normalized investigation evidence |
| 5 | AI Investigation | Must | Structured evidence-based analysis |
| 5.5 | AI Evidence Requests | Should | The AI can ask for more evidence from a fixed read-only list |
| 6 | Frontend | Must | Complete investigation workflow |
| 7 | Synthetic Demo Environment | Must | Reproducible incident scenarios |
| 7.1 | Recorded Demo | Must | A public demo that shows real, recorded investigations and costs no AI calls |
| 7.2 | Website and User Documentation | Must | Landing page and a guide for people who install OpsPilot |
| 8 | AWS Deployment | Must | Public hosted demo |
| 9 | Security and Reliability Hardening | Must | Secure and reliable MVP |
| 10 | Self-Hosted Release | Must | Reproducible customer-controlled deployment |
| 11 | Advanced Integrations | Later | Elasticsearch, OpenTelemetry, MCP |
| 12 | Portfolio Polish | Should | Production-quality public presentation |

Phases should generally be implemented in order.

Some tasks may overlap when their dependencies are satisfied.

---

# 3. Phase 0 — Project Foundation

## Objective

Establish the repository, development tooling, solution structure, coding conventions, and local development environment.

The result must be a clean project foundation that can be built and tested locally.

## Tasks

### 0.1. Repository Setup

- [ ] Create the Git repository.
- [ ] Add `.gitignore`.
- [ ] Add `.editorconfig`.
- [ ] Add `README.md`.
- [ ] Add `LICENSE` (AGPL-3.0; `OPEN_DECISIONS.md` D-10).
- [ ] Configure the default branch.
- [ ] Define a basic branching strategy.
- [ ] Add pull request templates if useful.

### 0.2. .NET Solution

- [ ] Install and configure the selected .NET SDK.
- [ ] Create `OpsPilot.slnx` (the .NET 11 SDK default solution format; adopted in Phase 0).
- [ ] Create `OpsPilot.Domain`.
- [ ] Create `OpsPilot.Application`.
- [ ] Create `OpsPilot.Infrastructure`.
- [ ] Create `OpsPilot.Api`.
- [ ] Create `OpsPilot.Worker`.
- [ ] Configure project references.
- [ ] Add `Directory.Build.props`.
- [ ] Add `Directory.Packages.props`.
- [ ] Add `global.json`.
- [ ] Add `OpsPilot.Architecture.Tests` enforcing the `ARCHITECTURE.md` §6 dependency rules (D-08).
- [ ] Write ADRs 0001, 0002, 0011 and 0012 in `docs/adr/` (`ARCHITECTURE.md` §18, D-12).

Use .NET 11 (decided 2026-12-20, `OPEN_DECISIONS.md` D-02). Record the exact SDK version in `global.json`.

Create only projects that contain real code, and test projects only when they contain real tests (`ARCHITECTURE.md` §5.2). `OpsPilot.Integrations.*` projects are created in Phase 3 and `OpsPilot.AI.*` projects in Phase 5 (decided 2026-12-20, `OPEN_DECISIONS.md` D-03).

Do not upgrade the target framework casually after development begins.

### 0.3. Development Standards

- [ ] Enable nullable reference types.
- [ ] Configure implicit usings consistently.
- [ ] Enable appropriate compiler warnings.
- [ ] Configure formatting rules.
- [ ] Establish naming conventions.
- [ ] Define dependency injection conventions.
- [ ] Define exception handling conventions.

### 0.4. Frontend Foundation

- [ ] Initialize React application using Vite.
- [ ] Configure TypeScript.
- [ ] Configure linting and formatting.
- [ ] Configure development proxy to the API.
- [ ] Establish a basic application layout.

### 0.5. Docker Foundation

- [ ] Create API Dockerfile.
- [ ] Create Worker Dockerfile.
- [ ] Create frontend development container configuration if needed.
- [ ] Create initial Docker Compose file.
- [ ] Configure environment variables.
- [ ] Add health checks.

## Expected Deliverables

- Compilable .NET solution.
- React application.
- Docker Compose development environment.
- Basic repository documentation.
- Consistent development tooling.

## Acceptance Criteria

- [ ] `dotnet build` succeeds.
- [ ] `dotnet test` succeeds.
- [ ] Frontend builds successfully.
- [ ] API starts in a local container.
- [ ] Worker starts in a local container.
- [ ] Docker Compose starts the development environment.
- [ ] No secrets are committed.
- [ ] Project dependencies follow `ARCHITECTURE.md`.

## Tests

- Build validation.
- Container startup validation.
- Basic API health endpoint test.
- Frontend build validation.

## Out of Scope

- Business functionality.
- Authentication.
- Database schema.
- External integrations.
- AI functionality.

---

# 4. Phase 1 — Core Backend

## Objective

Implement the initial domain model and API for managing investigations.

At the end of this phase, a user should be able to create, retrieve, and list investigation records.

## Tasks

### 1.1. Domain Model

- [x] Implement `Investigation`.
- [x] Implement `InvestigationStatus`.
- [x] Implement investigation time range value object.
- [x] Implement investigation state transitions.
- [x] Implement domain validation.
- [x] Define domain error types.

### 1.2. Application Layer

- [x] Implement `CreateInvestigation`.
- [x] Implement `GetInvestigation`.
- [x] Implement `ListInvestigations`.
- [x] Implement request validation.
- [x] Define application interfaces.
- [x] Implement application-level error handling.

### 1.3. API

- [x] Implement investigation creation endpoint.
- [x] Implement investigation details endpoint.
- [x] Implement investigation listing endpoint.
- [x] Implement consistent HTTP error responses.
- [x] Add OpenAPI documentation.
- [x] Add the shared `SensitiveDataRedactor` (tokens, auth headers, passwords, connection strings, keys) and apply it to all Serilog output (D-20).

### 1.4. Initial Authentication Boundary

- [x] Define the authentication integration boundary.
- [x] Define the current user abstraction.
- [x] Define workspace ownership checks.
- [x] Enforce the workspace ownership check on every endpoint added from this phase on, with a cross-workspace access test per endpoint (D-18).
- [x] Prevent unauthenticated access to private investigation endpoints.

For the initial local development environment, a clearly isolated development authentication mechanism may be used.

It must not be enabled in the public deployment.

## Expected Deliverables

- Investigation domain model.
- Working REST API.
- Application use cases.
- Initial API tests.
- Documented API contracts.

## Acceptance Criteria

- [x] An investigation can be created through the API.
- [x] An investigation can be retrieved by ID.
- [x] Investigations can be listed.
- [x] Invalid time ranges are rejected.
- [x] Invalid state transitions are rejected.
- [x] API responses do not expose internal domain objects.
- [x] Authorization boundaries are defined and tested.
- [x] API errors follow a consistent format.

## Tests

- Domain unit tests.
- Application unit tests.
- API integration tests.
- Validation tests.
- Authorization tests.

## Out of Scope

- Background execution.
- Telemetry queries.
- AI analysis.
- Advanced user management.

---

# 5. Phase 2 — Persistence and Background Processing

## Objective

Introduce PostgreSQL persistence and reliable asynchronous investigation execution.

Long-running investigations must never depend on an HTTP request remaining open.

## Tasks

### 2.1. PostgreSQL

- [x] Add the PostgreSQL service to Docker Compose (not part of the Phase 0 stack; `OPEN_DECISIONS.md` D-04).
- [x] Configure Entity Framework Core.
- [x] Implement database context.
- [x] Implement investigation persistence.
- [x] Add database migrations.
- [x] Configure database transactions.
- [x] Configure UTC timestamp handling.
- [x] Add database indexes where justified.

### 2.2. Background Job Queue

Implement a PostgreSQL-backed job queue.

- [x] Define the background job model.
- [x] Implement job creation.
- [x] Implement atomic job claiming.
- [x] Implement worker leases.
- [x] Implement lease expiration.
- [x] Implement retry metadata.
- [x] Implement cancellation checks.
- [x] Implement job completion.
- [x] Implement job failure handling.

Use PostgreSQL transactions and row-level locking to prevent multiple workers from claiming the same active job.

Do not use an in-memory queue for production investigation execution.

### 2.3. Worker

- [x] Implement Worker hosted service.
- [x] Implement job polling.
- [x] Implement investigation job handler.
- [x] Implement cancellation handling.
- [x] Implement bounded concurrency.
- [x] Implement retry classification.
- [x] Implement graceful shutdown.
- [x] Persist execution status.

### 2.4. Investigation Lifecycle

- [x] Implement the seven domain states and transitions of `DATA_MODEL.md` §5.5 (D-26). There is no separate "partially completed" status: partial results are recorded on the result itself (Phases 4 and 5).

Until Phases 4 and 5 the evidence and analysis steps are empty, so a `Completed` investigation has passed through the pipeline without findings.

The application must enforce valid transitions.

### 2.5. API Integration

- [x] Creating an investigation schedules a job.
- [x] API returns immediately after scheduling.
- [x] Investigation status reflects Worker progress.
- [x] Add cancellation endpoint.
- [x] Add retry endpoint only after retry semantics are implemented.

## Expected Deliverables

- PostgreSQL persistence.
- Durable background job queue.
- Independent API and Worker processes.
- Asynchronous investigation lifecycle.

## Acceptance Criteria

- [x] API and Worker can run independently.
- [x] Jobs survive API and Worker restarts.
- [x] Multiple workers cannot process the same active job simultaneously.
- [x] Expired leases allow safe job recovery.
- [x] Cancellation is persisted.
- [x] Retries are bounded.
- [x] Failed jobs expose useful diagnostic information.
- [x] Investigation status is persisted correctly.

## Tests

- Database integration tests.
- Job claiming concurrency tests.
- Worker restart tests.
- Lease expiration tests.
- Cancellation tests.
- Retry policy tests.
- Investigation state transition tests.

Use Testcontainers for PostgreSQL integration tests where practical.

---

# 5.5. Phase 2.5 — Authentication

## Goal

Replace development authentication with real sign-in, using ASP.NET Core Identity and cookies (D-40, ADR 0028).

It follows Phase 2 because accounts and memberships need PostgreSQL. The design is `AUTHENTICATION_DESIGN.md`.

## Entry Gate

Decide D-32 (auth endpoints), D-34 (role matrix) and D-36 (antiforgery token and cookie name) before writing code.

## Tasks

- [x] Store users with ASP.NET Core Identity in PostgreSQL (D-33).
- [x] Add login, logout, current-user and password-change endpoints.
- [x] Add registration, controlled by deployment configuration.
- [x] Use secure, HTTP-only cookies with a configurable expiration.
- [x] Store sessions in PostgreSQL, with only a protected session reference in the cookie; add the table to `DATA_MODEL.md`.
- [x] Delete the current session on logout, the user's other sessions on password change, and all of them when an account is disabled.
- [x] Remove expired sessions.
- [x] Require HTTPS outside local development, including behind a trusted reverse proxy, and document the setup for self-hosting.
- [x] Persist the Data Protection key ring outside the container (D-25).
- [x] Require antiforgery tokens on state-changing requests.
- [x] Rate-limit the authentication endpoints.
- [x] Read workspace memberships and roles from PostgreSQL.
- [x] Provide a way to create the first account and workspace.
- [x] Decide whether development authentication is removed or kept for local use (removed).

## Acceptance Criteria

- [x] A user can sign in, call the investigation endpoints and sign out.
- [x] The API is usable in Production, where development authentication cannot run.
- [x] A removed member loses access on the next request.
- [x] A copied cookie stops working after logout, password change (from another session) or account disabling.
- [x] Outside local development, the authentication cookie is always `Secure` and sign-in over plain HTTP is refused.
- [x] Sessions survive an API restart.
- [x] State-changing requests without a valid antiforgery token are rejected.
- [x] Login failures do not reveal whether an account exists.
- [x] Passwords and cookies never appear in logs or responses.

## Tests

- Sign-in, sign-out and session expiration tests.
- Session revocation tests that replay a copied cookie.
- HTTPS tests, direct and through a trusted proxy; forwarded headers from an untrusted source are ignored.
- Antiforgery and rate-limit tests.
- The existing 401, 403 and 404 tests pass with cookie authentication.

## Out of Scope

- Social login, SSO, multi-factor authentication and passkeys (`AUTHENTICATION_DESIGN.md` §3.2).
- Login pages (Phase 6).

---

# 6. Phase 3 — Observability Integrations

## Objective

Connect OpsPilot to Prometheus and Grafana Loki.

The application must retrieve telemetry through provider-specific adapters without introducing provider-specific dependencies into the core investigation domain.

## Tasks

### 3.1. Integration Contracts

- [x] Define metrics query contracts.
- [x] Define logs query contracts.
- [x] Define normalized query results.
- [x] Define provider capability metadata.
- [x] Define provider error categories.
- [x] Define timeout and cancellation behavior.

Avoid building an overly generic query language.

Each provider should expose only capabilities it actually supports.

### 3.2. Prometheus Adapter

- [x] Implement Prometheus HTTP client.
- [x] Implement instant query support.
- [x] Implement range query support.
- [x] Parse Prometheus responses.
- [x] Handle HTTP errors.
- [x] Handle malformed responses.
- [x] Apply timeouts.
- [x] Apply response limits.
- [x] Implement connection testing.

### 3.3. Loki Adapter

- [x] Implement Loki HTTP client.
- [x] Implement log range queries.
- [x] Parse Loki stream responses.
- [x] Preserve timestamps and labels.
- [x] Handle provider errors.
- [x] Apply timeouts.
- [x] Apply result limits.
- [x] Implement connection testing.

### 3.4. Integration Configuration

- [x] Define integration configuration model.
- [x] Implement create and update operations.
- [x] Store credential references securely.
- [x] Encrypt stored integration credentials with authenticated encryption; keys live outside the database (moved from §9.2, D-18).
- [x] Validate configured endpoints against SSRF: scheme, port, resolved addresses (IPv4 and IPv6), metadata ranges, redirects (moved from §9.3, D-18).
- [x] Redact credentials and auth headers from logs and errors (moved from §9.2, D-18).
- [x] Implement connection testing.
- [x] Implement enable/disable functionality.
- [x] Ensure secrets are never returned by API endpoints.

### 3.5. Development Environment

- [x] Add Prometheus to Docker Compose.
- [x] Add Loki to Docker Compose.
- [x] Configure synthetic metrics.
- [x] Configure synthetic log generation.
- [x] Document local integration setup.

## Expected Deliverables

- Working Prometheus adapter.
- Working Loki adapter.
- Integration configuration API.
- Local observability environment.
- Provider integration tests.

## Acceptance Criteria

- [x] Prometheus can be queried from OpsPilot.
- [x] Loki can be queried from OpsPilot.
- [x] Query results are mapped to internal models.
- [x] Provider failures are represented consistently.
- [x] Queries support cancellation.
- [x] Query limits are enforced.
- [x] Invalid credentials produce useful errors.
- [x] Secrets never appear in API responses or logs.

## Tests

- Prometheus adapter tests.
- Loki adapter tests.
- Provider contract tests.
- HTTP failure tests.
- Timeout tests.
- Cancellation tests.
- Integration configuration tests.

Use real provider containers for integration tests when practical.

---

# 7. Phase 4 — Evidence Collection

## Objective

Implement the pipeline that collects, limits, normalizes, and stores telemetry for an investigation.

This phase creates the foundation for meaningful AI analysis.

## Tasks

### 4.1. Evidence Model

- [x] Define evidence identifiers.
- [x] Define evidence source types.
- [x] Define evidence timestamps.
- [x] Define evidence categories.
- [x] Define evidence metadata.
- [x] Define provenance information.
- [x] Define evidence size constraints.

### 4.2. Collection Pipeline

- [x] Retrieve metrics for the investigation time range.
- [x] Retrieve logs for the investigation time range.
- [x] Associate evidence with the investigation.
- [x] Normalize timestamps.
- [x] Redact every evidence item with the shared `SensitiveDataRedactor` before it is persisted or added to AI context; always on (D-20).
- [x] Preserve source metadata.
- [x] Handle partial provider failures.
- [x] Track collection errors.

### 4.3. Data Limits

Implement configurable limits for:

- Maximum investigation time range.
- Maximum logs per query.
- Maximum metric result count.
- Maximum evidence payload size.
- Maximum total evidence size.
- Maximum concurrent provider requests.

### 4.4. Evidence Storage

- [x] Persist evidence metadata.
- [x] Persist bounded evidence content.
- [x] Preserve provider references where available.
- [x] Implement retention rules.
- [x] Avoid storing complete telemetry streams.

### 4.5. Investigation Context

- [x] Build an internal investigation context.
- [x] Include relevant evidence.
- [x] Include source information.
- [x] Include collection errors.
- [x] Include known limitations.
- [x] Ensure context size is bounded.

## Expected Deliverables

- Evidence collection pipeline.
- Normalized evidence model.
- Evidence persistence.
- Investigation context builder.

## Acceptance Criteria

- [x] An investigation can collect logs and metrics.
- [x] Evidence retains source provenance.
- [x] Partial results are supported.
- [x] Evidence limits are enforced.
- [x] Collection errors are persisted.
- [x] Context generation is deterministic for the same input.
- [x] No unlimited telemetry data is stored.

## Tests

- Evidence normalization tests.
- Evidence persistence tests.
- Size limit tests.
- Partial failure tests.
- Context generation tests.
- Retention tests.

---

# 8. Phase 5 — AI Investigation

## Objective

Introduce AI analysis that produces structured, evidence-based investigation results.

The AI must assist with reasoning, not act as an unrestricted operator.

## Tasks

### 5.1. AI Provider Abstraction

- [x] Define investigation analyzer contract.
- [x] Define AI request model.
- [x] Define AI response model.
- [x] Define provider error categories.
- [x] Define provider configuration.
- [x] Implement an adapter for the OpenAI-compatible API with a configurable `BaseUrl` (D-19).
- [x] Implement an adapter for the Anthropic API (D-45).
- [x] Select the adapter from the server settings; an unknown provider or a missing key stops the Worker at startup.
- [x] Run the evaluation scenarios against each provider that has a key, and document the tested models.
- [x] Require per-workspace opt-in before any evidence is sent to the AI endpoint, and record exactly what was sent (D-19).
- [x] Run one end-to-end test against a local model server through `BaseUrl` (D-19).

### 5.2. Prompt and Context Design

- [x] Define system instructions.
- [x] Define evidence serialization format.
- [x] Clearly separate trusted instructions from untrusted telemetry.
- [x] Include source identifiers.
- [x] Include investigation metadata.
- [x] Include data limitations.
- [x] Define maximum context size.
- [x] Define token budget.

### 5.3. Structured Output

- [x] Define versioned analysis schema.
- [x] Require structured AI responses.
- [x] Validate required fields.
- [x] Validate enum values.
- [x] Validate evidence references.
- [x] Reject malformed responses.
- [x] Handle incomplete responses.

### 5.3.1. RCA Draft

- [x] Add impact and timeline to the analysis schema, each entry citing evidence.
- [x] Build a root cause analysis draft from the validated result (`AI_DESIGN.md` §7.9).
- [x] Mark it as a draft and name the cause as likely, not confirmed.

### 5.4. Evidence Validation

- [x] Assign stable evidence identifiers.
- [x] Validate every referenced evidence identifier.
- [x] Reject unknown references.
- [x] Distinguish supporting and contradicting evidence.
- [x] Prevent unsupported conclusions from being presented as facts.

### 5.5. Failure Handling

- [x] Run the analysis as its own job, with its own attempts and time limit (D-69).
- [x] Handle provider timeouts.
- [x] Handle rate limits.
- [x] Handle token limits.
- [x] Handle invalid structured output.
- [x] Implement bounded retries.
- [x] Persist AI processing metadata.
- [x] Track token consumption where supported.

### 5.6. AI Evaluation

Create a deterministic evaluation dataset.

Initial scenarios:

| Scenario | Expected Analytical Behavior |
|---|---|
| Latency Spike | Identify increased latency and inspect related evidence |
| HTTP 5xx Spike | Identify elevated error rate |
| Database Timeout | Correlate database errors and application failures |
| Dependency Failure | Identify downstream dependency symptoms |
| Queue Backlog | Identify growing processing delay |
| Insufficient Evidence | Explicitly report uncertainty |

Evaluation must test more than whether the model returns valid JSON.

It must also assess:

- Evidence reference validity.
- Unsupported claim frequency.
- Correct identification of known symptoms.
- Appropriate uncertainty.
- Compliance with safety constraints.

AI evaluation results must be recorded with the model and prompt version.

## Expected Deliverables

- Working AI analysis provider.
- Structured analysis schema.
- Evidence validation.
- AI failure handling.
- Initial evaluation suite.

## Acceptance Criteria

- [x] A completed evidence collection can be analyzed.
- [x] AI returns structured results.
- [x] Invalid evidence references are rejected.
- [x] Missing evidence is reported.
- [x] A completed analysis produces an RCA draft in which every claim cites evidence.
- [x] AI failures do not corrupt investigation state.
- [x] Credentials are never sent to the AI provider.
- [x] Evaluation scenarios produce reproducible test inputs.
- [x] AI output quality is assessed using explicit criteria.

## Tests

- AI request serialization tests.
- Response schema tests.
- Evidence validation tests.
- Provider failure tests.
- Prompt injection regression tests.
- AI evaluation tests.

Use mocked AI providers for normal automated tests.

Do not make paid external AI calls during every unit test run.

---

# 8.4. Phase 5.4 — Choosing and Comparing AI Providers

## Objective

Let a workspace use several AI providers, hosted or self-hosted, switch between them and compare their results on the same evidence (D-75).

## Entry Gate

- The defects of local models listed in `AI_EVALUATION.md` are fixed, so that a comparison measures the models.

## Tasks

- [x] Support several named providers, each with its own address, model, limits and key. An Owner or Admin enters them; keys are encrypted and never returned (D-75).
- [x] Let an Owner or Admin choose the default provider of the workspace without a restart, and audit the change.
- [x] Give consent per provider. Consent to one provider never covers another.
- [x] Test the connection to a provider without sending evidence.
- [x] Analyze the kept evidence of an investigation again with another provider, and keep every result.
- [x] Return the results for comparison: likely cause, confidence, time and tokens.

## Out of Scope

Automatic fallback to another provider, choosing a provider automatically, and the pages for all this (Phase 6).

## Acceptance Criteria

- [x] A workspace switches between a hosted and a self-hosted model without a restart.
- [x] Evidence is never sent to a provider without the workspace's consent to that provider.
- [x] Two providers can analyze the same evidence, and both results stay available.
- [x] A failed provider never causes a call to another one.
- [x] Provider keys never appear in logs, prompts or API responses.

---

# 8.5. Phase 5.5 — AI Evidence Requests

## Objective

Let the AI follow a lead: it may ask for more evidence, and the application decides and collects it (ADR 0039).

## Tasks

- [x] Add evidence requests: signal, service, time range and reason. They have their own small schema and call before the report, so the report schema stays as it is.
- [x] Check every request against the investigation's integrations, workspace, time range and limits.
- [x] Collect through the normal evidence path, with the same redaction and size limits.
- [x] Limit rounds and requests per investigation in configuration.
- [x] Store every request and its outcome, also rejected ones.
- [x] Add evaluation scenarios whose cause the fixed signals do not show.

## Out of Scope

MCP, queries written by the AI, source code access (D-68) and any write operation.

## Acceptance Criteria

- [x] The AI can get additional evidence and cite it.
- [x] A request outside the list, the workspace or the limits is rejected and recorded.
- [x] Instructions inside telemetry cannot widen what may be asked.
- [x] The analysis finishes when the limit is reached.

---

# 9. Phase 6 — Frontend

## Objective

Build the interface required to configure integrations, create investigations, monitor execution, and review AI results.

The UI must demonstrate the product without requiring users to understand its internal architecture.

## Parts

The phase has two parts, each tested and committed on its own (decided 2026-12-29).

- **6A:** sign-in, first setup, integrations and AI settings (§6.0, §6.1, §6.6, §6.7). Done.
- **6B:** dashboard, investigations, evidence, AI results and RCA drafts (§6.2 to §6.5, §6.8). Done.
- **6C:** menu with names, workspace switcher, people, events and workspace settings (§6.9, ADR 0043). Done.

## Tasks

### 6.0. Accounts and First Setup

- [x] Serve the site from the API container (D-48).
- [x] Sign in, sign out and change the password.
- [x] Create the first owner with a one-time setup code (D-76).
- [x] Show a checklist of what is still to set up.

### 6.1. Application Layout

- [x] Implement navigation.
- [x] Implement application shell.
- [x] Implement loading states.
- [x] Implement error states.
- [x] Implement empty states.
- [x] Implement responsive layout.

### 6.2. Dashboard

- [x] Display recent investigations.
- [x] Display investigation statuses.
- [ ] Display basic investigation statistics. Left out: a small workspace has too few investigations for numbers that say something.
- [x] Provide shortcuts to create investigations.

### 6.3. Investigation Workflow

- [x] Implement investigation creation form.
- [x] Implement service selection.
- [x] Implement time range selection.
- [x] Implement investigation list.
- [x] Implement investigation details.
- [x] Implement status polling.
- [x] Implement cancellation where supported.

### 6.4. Evidence Viewer

- [x] Display collected metrics.
- [x] Display relevant logs.
- [x] Display source information.
- [x] Display timestamps.
- [x] Display collection failures.
- [x] Display evidence referenced by AI hypotheses.

### 6.5. AI Analysis Viewer

- [x] Display summary.
- [x] Display affected components, as part of the impact and the causes.
- [x] Display hypotheses.
- [x] Display supporting evidence.
- [x] Display contradictory evidence.
- [x] Display recommended next steps.
- [x] Display data limitations.

### 6.6. Integration Management

- [x] Implement integration list.
- [x] Implement integration creation.
- [x] Implement integration editing.
- [x] Implement connection testing.
- [x] Implement enable/disable controls.
- [x] Never display stored credentials.

### 6.7. AI Settings

- [x] Add, edit, test and delete AI providers.
- [x] Give and withdraw the consent to send evidence.
- [x] Choose the provider for the analysis.
- [x] Switch the analysis and the evidence requests on and off.

### 6.8. RCA Drafts

- [x] Store a draft per investigation, apart from the AI result (D-70).
- [x] Edit and approve a draft.
- [x] Export a draft as Markdown.

### 6.9. People, Events and Workspace Settings

- [x] Show names in the menu and switch between workspaces.
- [x] Invite people with a link, change roles and remove people.
- [x] Show the audit events of a workspace with filters.
- [x] Rename the workspace.
- [ ] Export and import the settings of a workspace. Later.
- [ ] Create workspaces in the site. Later: it needs a role for the whole server.

## Expected Deliverables

- Functional React application.
- Complete investigation workflow.
- Integration configuration interface.
- Evidence and AI result visualization.

## Acceptance Criteria

- [x] User can create an investigation.
- [x] User can monitor its status.
- [x] User can inspect completed results.
- [x] User can navigate from hypotheses to evidence.
- [x] User can configure Prometheus and Loki.
- [x] API failures are presented clearly.
- [x] UI handles empty and partial results.
- [x] No secrets are exposed in browser storage or responses.

## Tests

- Component tests.
- API client tests.
- Form validation tests.
- Investigation workflow tests.
- Evidence rendering tests.
- End-to-end tests for the main workflow.

---

# 10. Phase 7 — Synthetic Demo Environment

## Objective

Create a reproducible environment that generates realistic telemetry and demonstrates the complete OpsPilot investigation workflow.

The demo must not depend on real customer infrastructure.

## Tasks

### 7.1. Synthetic Application

Implement a small distributed-style sample application.

Suggested components:

- Orders API.
- Payment API.
- Database dependency.
- Background processing service.

The sample application does not need to be a production-grade business application.

Its purpose is to generate realistic operational behavior.

### 7.2. Telemetry Generation

- [x] Generate application metrics.
- [x] Generate structured logs.
- [x] Include service identifiers.
- [x] Include correlation identifiers where applicable.
- [x] Include timestamps.
- [x] Generate normal baseline traffic.
- [x] Generate incident-related telemetry.

### 7.3. Incident Scenarios

Implement reproducible scenarios:

1. Latency Spike.
2. HTTP 5xx Spike.
3. Database Timeout.
4. Dependency Failure.
5. Queue Backlog.
6. Resource Saturation.

Each scenario must define:

- Initial system state.
- Trigger conditions.
- Expected metrics.
- Expected log patterns.
- Expected affected components.
- Expected analytical observations.
- Recovery behavior.

### 7.4. Demo Isolation

- [x] Use a dedicated demo configuration.
- [x] Use synthetic telemetry only.
- [x] Disable the integration create and update endpoints in the demo configuration; visitors use pre-seeded integrations only (D-24).
- [x] Allowlist only the demo's own internal Prometheus and Loki hostnames in the deployment allowlist (`SECURITY.md` §9.0, D-24). No code-level SSRF bypass.
- [x] Apply execution limits.
- [x] Apply AI request limits.
- [x] Prevent access to private integrations.
- [x] Reset demo data periodically or through a controlled mechanism.

### 7.5. Demo UX

- [x] Add scenario selection.
- [x] Explain the selected scenario.
- [x] Allow the visitor to launch an investigation.
- [x] Show the generated telemetry.
- [x] Show AI investigation results.
- [x] Provide a short explanation of the architecture.

## Expected Deliverables

- Synthetic sample application.
- Reproducible incident scenarios.
- Public demo workflow.
- Isolated demo configuration.

## Acceptance Criteria

- [x] Every scenario produces expected telemetry.
- [x] Scenarios are reproducible.
- [x] The same scenario can be used in automated tests.
- [x] Demo users cannot access arbitrary network endpoints.
- [x] No customer credentials are accepted.
- [x] Demo resources are bounded.
- [x] An external visitor can complete the main investigation workflow.

## Tests

- Synthetic telemetry tests.
- Scenario behavior tests.
- Demo isolation tests.
- End-to-end demo tests.
- Resource limit tests.

---

# 10.1. Phase 7.1 — Recorded Demo

This is a phase of its own, not task 7.1 of Phase 7.

## Objective

Let any number of visitors see finished investigations without an AI call. The owner decided on 2026-12-30 that a public demo must not cost money for each visitor (D-49, ADR 0044).

## Tasks

- [x] Give demo mode two forms: `Recorded` for the public site and `Live` for people who run it themselves with their own key.
- [x] Save a finished investigation of the live demo as a file: evidence, analysis and RCA document, without accounts, credentials or AI settings.
- [x] Load the recordings when a recorded demo starts.
- [x] Show on the demo page and in each investigation that it is a recording, with the model and the date.
- [x] Refuse every change except sign-in and sign-out in a recorded demo.
- [x] Lower the default daily limit of the live demo from 40 to 10 investigations.
- [x] Record all six incidents with a real model.

## Acceptance Criteria

- [x] A recorded demo runs with PostgreSQL, the API and the Worker only, and needs no AI key.
- [x] Nobody can start an AI call in a recorded demo.
- [x] Every recording can be loaded into the current database schema (automated test).
- [x] The live demo works as before.
- [x] A visitor can open all six incidents.

## Tests

- Export and import tests against PostgreSQL.
- API tests for the refused changes.
- Browser tests for both forms of the demo.

---

# 10.2. Phase 7.2 — Website and User Documentation

## Objective

Explain OpsPilot to someone who has never seen it, and help them install and use it.

The documents in `docs/` are specifications for building OpsPilot. They are not a user guide.

## Tasks

- [x] Landing page: the problem, how OpsPilot works, real screenshots, what it never does to the observed systems, and links to the demo, the documentation and the source code.
- [x] User documentation: installation, first setup, connecting Prometheus and Loki, choosing an AI provider, the first investigation, RCA documents, roles, security, configuration, API and troubleshooting.
- [x] Build both as one static site with Astro and Starlight, separate from the application, with search.
- [x] Check every command of the installation guide on a clean copy of the repository.
- [x] Demo in the browser at `/demo/`: the real application with the recorded investigations, without a server (ADR 0045).

## Acceptance Criteria

- [ ] A person who does not know the project can install OpsPilot and finish an investigation with the documentation alone. Every command and step was run on a clean copy; a trial by such a person is still missing.
- [x] The site makes no claim that the product does not meet.
- [x] Every internal link works (automated check).
- [x] A visitor opens the demo from the landing page without an account, and no request leaves for an API.
- [x] The pages work on a phone, in light and dark mode, and with a keyboard.

## Open Points

- Decided 2026-12-30: the repository is public, and the website goes to GitHub Pages (ADR 0047).

---

# 11. Phase 8 — AWS Deployment

## Objective

Deploy the hosted demonstration environment to AWS using Infrastructure as Code.

The deployment must be repeatable and reasonably inexpensive.

**Decided 2026-12-30 (ADR 0046, 0047):** the website with the demo in the browser goes to GitHub Pages. The demo on AWS is a trial: created with Terraform, tested and removed. The API and the Worker get their own database account.

## Entry Gate

Phase 8 must not deploy anything publicly until authentication is final, the development authentication mechanism is disabled, workspace isolation is tested on every endpoint, and the SSRF and credential controls from Phase 3 are in place (D-18). The load balancer must be a trusted proxy (`ReverseProxy:TrustedProxies` or `ReverseProxy:TrustedNetworks`), shown by a test with two client addresses: otherwise all visitors of the demo share one limit (CONFIGURATION §18.3).

## Tasks

A checked box means that the code exists and was tested without AWS. The open boxes need the trial.

### 8.1. AWS Foundation

- [x] Select an AWS region.
- [x] Define environment configuration.
- [x] Configure IAM roles.
- [x] Configure network infrastructure.
- [x] Define security groups.
- [x] Configure secrets management.
- [x] Configure logging.

### 8.2. Terraform

- [x] Create Terraform project.
- [x] Define networking.
- [x] Define ECS cluster.
- [x] Define ECS task definitions.
- [x] Define ECS services.
- [x] Define load balancer (a private network load balancer behind CloudFront, ADR 0047).
- [x] Define RDS PostgreSQL.
- [x] Define CloudWatch log groups.
- [x] Define Secrets Manager secrets.
- [x] Define required IAM policies.
- [x] Configure Terraform state management.

Terraform state must not be committed to source control.

### 8.3. Application Deployment

- [x] Build API container image.
- [x] Build Worker container image.
- [ ] Push images to Amazon ECR.
- [ ] Deploy API service.
- [ ] Deploy Worker service.
- [x] Configure database connectivity.
- [x] Configure health checks.
- [x] Configure deployment rollback behavior.

### 8.4. Public Access

- [x] Configure HTTPS.
- [x] Configure DNS: not needed, CloudFront brings an address.
- [x] Configure frontend hosting.
- [x] Configure API routing.
- [x] Configure CORS: not needed, the API serves the site (ADR 0041).
- [x] Configure demo access restrictions.

### 8.5. CI/CD

Implement GitHub Actions workflows:

- Pull request build.
- Unit tests.
- Integration tests.
- Frontend build.
- Docker image build.
- Container image publishing.
- Deployment workflow.

Production deployment must require the appropriate approval mechanism.

### 8.6. Cost Controls

- [x] Set AWS budget alerts.
- [x] Configure resource limits.
- [x] Review RDS sizing.
- [x] Review ECS task sizing.
- [x] Avoid unnecessary NAT gateways where possible.
- [x] Configure log retention.
- [ ] Review idle resource costs.

## Expected Deliverables

- Terraform infrastructure.
- Public HTTPS endpoint.
- Hosted demo.
- CI/CD pipeline.
- Documented deployment procedure.

## Acceptance Criteria

- [ ] Infrastructure can be provisioned through Terraform.
- [ ] API and Worker run in ECS.
- [ ] Database is not publicly accessible.
- [ ] Secrets are supplied securely.
- [ ] Application health checks work.
- [ ] Deployment can be repeated.
- [ ] CI/CD validates changes before deployment. (Written, first run after the push.)
- [ ] Hosted demo uses synthetic telemetry.
- [ ] Budget monitoring is configured.

## Tests

- Terraform validation.
- Terraform formatting.
- Container build tests.
- Deployment smoke tests.
- Health check tests.
- Public endpoint tests.
- Database access restriction tests.

---

# 12. Phase 9 — Security and Reliability Hardening

## Objective

Review the complete system and address security, reliability, and operational weaknesses before presenting the MVP as a finished product.

Controls are built in the phase that introduces each risk (D-18): workspace checks from Phase 1, SSRF validation and credential encryption in Phase 3, authentication in Phase 2.5. In this phase the tasks below that name those controls mean verify, test and harden what already exists, not build it for the first time.

## Tasks

### 9.1. Authentication and Authorization

- [ ] Finalize authentication mechanism.
- [ ] Implement workspace isolation.
- [ ] Verify resource ownership on every relevant endpoint.
- [ ] Test cross-workspace access prevention.
- [ ] Protect administrative functionality.

### 9.2. Secret Management

- [ ] Implement secure credential storage.
- [ ] Encrypt integration secrets at rest.
- [ ] Define encryption key management.
- [ ] Prevent secrets from entering logs.
- [ ] Prevent secrets from entering AI context.
- [ ] Document secret rotation.

### 9.3. Network Security

- [ ] Validate integration endpoints.
- [ ] Prevent SSRF.
- [ ] Restrict internal network access.
- [ ] Apply outbound network restrictions where practical.
- [ ] Configure TLS for external connections.
- [ ] Review container permissions.

### 9.4. AI Security

- [ ] Review prompt injection protections.
- [ ] Review untrusted telemetry handling.
- [ ] Validate AI-generated output.
- [ ] Verify evidence references.
- [ ] Verify that AI cannot execute arbitrary actions.
- [ ] Verify that credentials are excluded from AI requests.

### 9.5. Reliability

- [ ] Review retry policies.
- [ ] Review job recovery.
- [ ] Test worker crashes.
- [ ] Test provider outages.
- [ ] Test AI provider outages.
- [ ] Review database connection limits.
- [ ] Review application shutdown behavior.

### 9.6. Operational Observability

- [ ] Add structured application logs.
- [ ] Add useful application metrics.
- [ ] Add distributed tracing where appropriate.
- [ ] Track investigation execution duration.
- [ ] Track provider failure rates.
- [ ] Track AI request latency.
- [ ] Track background queue depth.

## Expected Deliverables

- Security review.
- Reliability review.
- Documented operational metrics.
- Resolved critical and high-severity issues.

## Acceptance Criteria

- [ ] No known critical security issues remain.
- [ ] No known high-severity issue remains without documented mitigation.
- [ ] Cross-workspace access tests pass.
- [ ] SSRF protections are tested.
- [ ] Secret handling is verified.
- [ ] Worker recovery is verified.
- [ ] Provider failure scenarios are tested.
- [ ] AI safety constraints are tested.

---

# 13. Phase 10 — Self-Hosted Release

## Objective

Provide a reproducible deployment that customers can run in their own infrastructure.

The self-hosted version must not require access to OpsPilot's AWS environment.

## Tasks

### 10.1. Docker Compose

- [ ] Finalize production Dockerfiles.
- [ ] Create production Compose configuration.
- [ ] Define persistent database volumes.
- [ ] Define environment configuration.
- [ ] Define secret configuration.
- [ ] Define health checks.
- [ ] Define restart policies.
- [ ] Document upgrade procedure.
- [ ] Document backup and restore.

### 10.2. Configuration

- [ ] Document required settings.
- [ ] Document AI provider configuration.
- [ ] Document Prometheus configuration.
- [ ] Document Loki configuration.
- [ ] Define secure default settings.
- [ ] Provide example environment file without real secrets.

### 10.3. Operational Documentation

- [ ] Installation guide.
- [ ] Configuration guide.
- [ ] Troubleshooting guide.
- [ ] Backup and restore guide.
- [ ] Upgrade guide.
- [ ] Security guide.

### 10.4. Independence Validation

- [ ] Run without AWS credentials.
- [ ] Run without OpsPilot Cloud connectivity.
- [ ] Run with customer-controlled PostgreSQL.
- [ ] Run with customer-configured AI provider.
- [ ] Verify evidence leaves the environment only to the configured AI endpoint, only after workspace opt-in, and that the recorded sent data matches the request (D-19).

## Expected Deliverables

- Production Docker Compose deployment.
- Self-hosted installation guide.
- Configuration documentation.
- Backup and upgrade documentation.

## Acceptance Criteria

- [ ] A clean installation works using documented instructions.
- [ ] No AWS services are mandatory.
- [ ] No OpsPilot-hosted services are mandatory.
- [ ] Database persistence works.
- [ ] Credentials are securely configured.
- [ ] The application works with customer-controlled telemetry providers.
- [ ] Backup and restore procedures are tested.

---

# 14. Phase 11 — Advanced Integrations

## Objective

Expand the integration ecosystem after the core product has been validated.

These features are not required for the initial MVP.

## 14.1. Elasticsearch

- [ ] Implement Elasticsearch adapter.
- [ ] Support relevant search operations.
- [ ] Normalize search results.
- [ ] Apply query limits.
- [ ] Add provider contract tests.
- [ ] Document supported Elasticsearch versions.

## 14.2. OpenTelemetry

Evaluate the integration model before implementation.

Potential approaches:

- Query existing OpenTelemetry-compatible backends.
- Consume selected telemetry through OpenTelemetry Collector.
- Integrate with trace backends.

Do not automatically ingest every telemetry stream.

Implement only the capabilities required by concrete investigation scenarios.

## 14.3. MCP

MCP should expose explicitly approved investigation tools to AI workflows.

Requirements:

- Read-only.
- Explicit tool allowlist.
- Argument validation.
- Execution timeouts.
- Audit logging.
- Tool-level authorization.
- No arbitrary shell execution.
- No write operations. Any write capability needs a separate security design and an approved ADR (`OPEN_DECISIONS.md` D-17).

MCP must not be used as the primary transport for bulk telemetry ingestion.

---

# 15. Phase 12 — Portfolio Polish

## Objective

Present OpsPilot as a serious engineering project.

The public repository and demo should demonstrate architecture, backend engineering, cloud infrastructure, AI integration, security, and practical problem-solving.

## Tasks

### 15.1. Documentation

- [ ] Complete project README.
- [ ] Add architecture diagrams.
- [ ] Add deployment diagrams.
- [ ] Add local setup instructions.
- [ ] Add self-hosted setup instructions.
- [ ] Add API documentation.
- [ ] Add integration documentation.
- [ ] Add security documentation.
- [ ] Add architectural decision records.

### 15.2. Demonstration

- [ ] Ensure public demo is available.
- [ ] Add example incident scenarios.
- [ ] Add a guided demo workflow.
- [ ] Explain how AI analysis works.
- [ ] Explain how evidence is validated.
- [ ] Explain data ownership and privacy.

### 15.3. Engineering Quality

- [ ] Review code quality.
- [ ] Review dependency usage.
- [ ] Review test coverage.
- [ ] Review Terraform.
- [ ] Review CI/CD.
- [ ] Review application observability.
- [ ] Review failure handling.

### 15.4. Portfolio Presentation

The README should explain:

- What problem OpsPilot solves.
- Why it exists.
- How it works.
- Which technologies are used.
- How it is deployed.
- How AI is integrated.
- How customer data is protected.
- What engineering challenges were addressed.

Avoid presenting unverified performance or business-impact claims.

---

# 16. Milestone Strategy

The implementation should be organized around working milestones.

## Milestone 1 — Backend Foundation

Includes:

- Phase 0.
- Phase 1.
- Initial part of Phase 2.

Result:

A running backend that can persist investigations and schedule background jobs.

## Milestone 2 — Telemetry Integration

Includes:

- Remaining Phase 2.
- Phase 2.5.
- Phase 3.
- Phase 4.

Result:

OpsPilot can retrieve and persist bounded telemetry evidence.

## Milestone 3 — AI Investigation

Includes:

- Phase 5.

Result:

OpsPilot can analyze collected evidence and produce validated structured results.

## Milestone 4 — Complete User Workflow

Includes:

- Phase 6.
- Phase 7.

Result:

A user can interact with the complete product locally using synthetic incidents.

## Milestone 5 — Public Deployment

Includes:

- Phase 8.
- Phase 9.

Result:

A publicly accessible AWS demonstration environment with basic security and operational safeguards.

## Milestone 6 — Self-Hosted Release

Includes:

- Phase 10.

Result:

A documented and independently deployable application.

---

# 17. Recommended Development Order for a Single Developer

The phase structure defines dependencies, but implementation should prioritize complete vertical slices.

Recommended order:

1. Create a minimal solution and run it locally.
2. Create an investigation through the API.
3. Persist the investigation in PostgreSQL.
4. Execute a background job.
5. Sign in with a real account.
6. Connect to a local Prometheus instance.
7. Retrieve metrics for an investigation.
8. Connect to a local Loki instance.
9. Retrieve relevant logs.
10. Build a normalized evidence context.
11. Send the context to an AI provider.
12. Validate and persist the AI response.
13. Display the result in a minimal frontend.
14. Generate a reproducible synthetic incident.
15. Deploy the working workflow to AWS.
16. Harden and document the self-hosted deployment.

At every stage, maintain a working application.

---

# 18. Rules for AI Coding Agents

AI coding agents must execute implementation tasks incrementally.

## 18.1. Task Execution

For every assigned task:

1. Read the relevant specification.
2. Inspect the existing repository.
3. Identify affected projects and dependencies.
4. Describe the intended implementation briefly.
5. Implement only the requested scope.
6. Add or update tests.
7. Run relevant tests.
8. Review the resulting changes.
9. Update documentation if necessary.
10. Report completed work and remaining issues.

## 18.2. Implementation Restrictions

Agents must not:

- Implement multiple unrelated phases in one task.
- Introduce unrequested infrastructure.
- Create speculative abstractions.
- Add dependencies without justification.
- Modify unrelated files.
- Remove failing tests to make a build pass.
- Replace real implementations with placeholders.
- Claim that an integration works without testing it.
- Hardcode credentials or environment-specific values.
- Change architectural decisions without documenting the change.

## 18.3. Task Sizing

A task should normally represent one independently reviewable unit of work.

Good examples:

- Implement Investigation status transitions.
- Add PostgreSQL persistence for Investigation.
- Implement Prometheus instant query support.
- Add Loki connection validation.
- Implement evidence reference validation.

Bad examples:

- Build the entire backend.
- Implement all integrations.
- Finish the AI system.
- Make the application production-ready.

## 18.4. Progress Tracking

Maintain a development checklist.

Each task should have:

- Task identifier.
- Description.
- Dependencies.
- Acceptance criteria.
- Test requirements.
- Completion status.

Do not mark a task complete until its acceptance criteria are verified.

---

# 19. Global Definition of Done

A feature is complete only when:

- [ ] The implementation satisfies its acceptance criteria.
- [ ] Relevant tests exist and pass.
- [ ] Error handling is implemented.
- [ ] Security implications have been considered.
- [ ] No secrets are exposed.
- [ ] Logging is sufficient for troubleshooting.
- [ ] Public contracts are documented.
- [ ] No unnecessary dependencies were introduced.
- [ ] The application builds successfully.
- [ ] Existing tests continue to pass.
- [ ] Documentation is updated where necessary.

A successful compilation alone is not sufficient.

---

# 20. Final MVP Completion Criteria

OpsPilot MVP is complete when the following end-to-end scenario works:

1. The application is started locally or accessed through the hosted demo.
2. A user selects or configures an observability environment.
3. A user creates an investigation for a specific service and time range.
4. The API persists the investigation.
5. A Worker processes the investigation asynchronously.
6. Prometheus provides metrics.
7. Loki provides logs.
8. OpsPilot normalizes and limits the collected evidence.
9. The AI provider analyzes the evidence.
10. OpsPilot validates the structured response and evidence references.
11. The result is persisted.
12. The frontend displays the summary, hypotheses, evidence, and recommendations.
13. Provider and AI failures are handled without corrupting the investigation.
14. The complete workflow is covered by automated tests.
15. The hosted demo runs on AWS using synthetic telemetry.
16. The self-hosted version works independently of OpsPilot-hosted infrastructure.

**End of Implementation Plan**
