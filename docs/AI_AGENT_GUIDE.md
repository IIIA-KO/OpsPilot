
# AI Agent Guide

## 1. Purpose

This document defines how AI coding agents should work within the OpsPilot repository.

It is intended for agents such as:

- OpenAI Codex
- Claude Code
- GitHub Copilot
- Cursor
- Other repository-aware coding assistants

The goal is to make agent-assisted development predictable, secure, reviewable, and consistent with the project's architecture.

AI agents are implementation assistants. They must not independently redefine product requirements, weaken security controls, introduce unnecessary infrastructure, or make irreversible changes without authorization.

This document complements `DEVELOPMENT_GUIDE.md`. It focuses on agent behavior and execution workflow rather than repeating every coding convention.

---

## 2. Source of Truth

Before implementing a task, identify the documentation relevant to it.

The following documents define different aspects of the system:

| Document | Primary responsibility |
|---|---|
| `PROJECT_SPEC.md` | Product scope, requirements, and MVP boundaries |
| `ARCHITECTURE.md` | System architecture and dependency boundaries |
| `DATA_MODEL.md` | Domain entities, persistence, and database constraints |
| `API_SPECIFICATION.md` | HTTP API contracts |
| `SECURITY.md` | Security and privacy requirements |
| `AI_DESIGN.md` | AI workflows, contracts, and safety requirements |
| `INTEGRATIONS_DESIGN.md` | Observability integration contracts |
| `DEPLOYMENT.md` | Deployment environments and infrastructure |
| `CONFIGURATION.md` | Application configuration contract |
| `TESTING.md` | Testing strategy and required coverage |
| `DEVELOPMENT_GUIDE.md` | Coding conventions and engineering practices |
| `IMPLEMENTATION_PLAN.md` | Development phases and implementation order |
| `AI_AGENT_GUIDE.md` | Rules for AI coding agents |

### 2.1 Documentation authority

Use the document responsible for the relevant area as the primary reference.

For example:

- API behavior must follow `API_SPECIFICATION.md`.
- Database changes must follow `DATA_MODEL.md`.
- Security-sensitive implementation must follow `SECURITY.md`.
- AI behavior must follow `AI_DESIGN.md`.
- Integration behavior must follow `INTEGRATIONS_DESIGN.md`.

Product requirements and security constraints apply across all areas.

### 2.2 Conflicting documentation

Documentation may contain unresolved decisions or become outdated as implementation progresses.

When conflicts are discovered:

1. Identify the conflicting statements.
2. Inspect the existing implementation and related tests.
3. Determine whether the conflict affects functionality, security, or architecture.
4. Report the conflict.
5. Propose a resolution.
6. Avoid silently choosing an interpretation when the decision materially affects the system.

Never weaken a security requirement merely because another implementation would be easier.

Do not assume that a more detailed document is automatically more authoritative than the document responsible for the relevant subject.

### 2.3 Documentation versus implementation

Documentation describes intended behavior. The repository describes current behavior.

Inspect both.

Do not blindly trust documentation when the implementation clearly differs. Do not blindly preserve existing code when it violates documented requirements.

When the implementation and documentation disagree, determine whether the task requires:

- Fixing the implementation.
- Updating outdated documentation.
- Revising an architectural decision.
- Reporting an unresolved product decision.

---

## 3. Repository Reconnaissance

Before modifying files, inspect the repository.

At minimum, understand:

- Repository structure.
- Git working tree status.
- Solution and project files.
- Relevant source code.
- Existing tests.
- Relevant documentation.
- Recent changes affecting the requested area.

Useful commands include:

```bash
git status --short
git log -5 --oneline
find . -maxdepth 3 -type f | sort
```

For .NET projects:

```bash
dotnet --info
dotnet sln list
dotnet build
dotnet test
```

For the frontend:

```bash
node --version
pnpm --version
pnpm run
```

Only run commands that are relevant and safe for the current repository state.

### 3.1 Preserve existing work

Assume that uncommitted changes belong to the user.

Never:

- Reset the repository to a previous commit.
- Revert unrelated changes.
- Overwrite files without inspecting their current contents.
- Delete files merely because they appear unused.
- Replace existing architecture without understanding its purpose.
- Assume the working tree is clean.

If a requested change overlaps with existing uncommitted work, inspect the differences carefully and preserve them.

### 3.2 Inspect before creating

Before adding a new class, interface, project, configuration file, or abstraction:

1. Search for an existing equivalent.
2. Inspect its responsibilities.
3. Determine whether it can be extended.
4. Follow existing naming and organizational conventions.

Avoid duplicate abstractions and parallel implementations of the same responsibility.

---

## 4. Task Classification and Scope

Classify each task before implementation.

Common task types:

- Bug fix
- Feature implementation
- Refactoring
- Documentation
- Infrastructure and deployment
- Security improvement
- AI workflow implementation
- Observability integration
- Testing and reliability

Identify:

- Expected behavior.
- Relevant acceptance criteria.
- Affected projects and layers.
- Existing dependencies.
- Required tests.
- Documentation that may need updating.
- Potential security or data implications.

### 4.1 Keep the scope controlled

Implement only what is required to complete the task.

Do not introduce unrelated improvements while working on a feature.

Examples of unnecessary scope expansion:

- Replacing the logging framework while implementing an API endpoint.
- Introducing a message broker for a background job.
- Rewriting the frontend architecture to add one page.
- Adding Kubernetes deployment before the Docker Compose deployment works.
- Building a generic plugin framework for two known integrations.

If a related improvement is genuinely necessary, explain why before expanding the implementation.

### 4.2 Handle ambiguity explicitly

If a missing decision materially affects the implementation:

1. Check whether an existing document resolves it.
2. Inspect established project conventions.
3. Choose a conservative implementation only when the decision is low-risk and reversible.
4. Otherwise, report the ambiguity and request clarification.

Do not invent product behavior to make an implementation appear complete.

---

## 5. Execution Workflow

Use the following workflow for non-trivial tasks.

### Step 1: Understand

Read the task and identify the expected outcome.

Translate vague requirements into observable behavior.

### Step 2: Inspect

Review the relevant documentation, implementation, tests, and current Git state.

Understand existing dependencies and architectural boundaries.

### Step 3: Plan

Create a short implementation plan.

A plan should identify:

- Files or projects likely to change.
- Main implementation steps.
- Required tests.
- Potential risks.

Do not spend time creating a detailed plan for a trivial one-line correction.

### Step 4: Implement

Make the smallest coherent change that satisfies the requirement.

Prefer a complete vertical slice over unrelated infrastructure or abstractions.

### Step 5: Test incrementally

Run focused tests during implementation.

Fix regressions before expanding the test scope.

### Step 6: Review

Inspect the final diff.

Check for:

- Unintended modifications.
- Missing validation.
- Incorrect dependency direction.
- Security regressions.
- Unhandled failure paths.
- Missing tests.
- Documentation inconsistencies.

### Step 7: Update documentation

Update relevant documentation when the implementation changes an established contract or architectural decision.

Do not update unrelated documents simply to make the change look comprehensive.

### Step 8: Report

Provide a concise summary of what changed, what was tested, and what remains unresolved.

Never claim that a test or deployment succeeded unless its result was actually observed.

---

## 6. Planning and Task Decomposition

Break large tasks into small, independently verifiable steps.

Prefer this order:

1. Domain contracts and invariants.
2. Application use cases.
3. Persistence and infrastructure.
4. External integration adapters.
5. API endpoints.
6. Frontend functionality.
7. Integration and end-to-end tests.
8. Documentation and operational improvements.

Adjust the order when existing dependencies require a different sequence.

### 6.1 Task boundaries

A task should ideally produce an observable result.

Examples:

- Add an investigation state transition and unit tests.
- Implement a Prometheus range query adapter.
- Persist evidence collected during an investigation.
- Add workspace authorization to an endpoint.
- Display investigation status in the frontend.

Avoid tasks such as:

- Implement the entire backend.
- Build a complete AI platform.
- Improve security everywhere.
- Refactor all existing code.

These are not useful implementation boundaries.

### 6.2 Avoid speculative implementation

Do not implement future requirements merely because they appear in architectural documentation.

Future capabilities may be described without being part of the MVP.

Follow `IMPLEMENTATION_PLAN.md` and the explicitly requested task scope.

---

## 7. Mandatory Architectural Constraints

The following constraints must be preserved unless an explicit project decision changes them.

### 7.1 Application architecture

- Use C# and .NET for the backend.
- Use React, TypeScript, and Vite for the frontend.
- Use PostgreSQL as the primary relational database.
- Use EF Core for persistence.
- Preserve the modular monolith architecture.
- Keep API and Worker as separate executable processes sharing the codebase.
- Respect the dependency direction defined in `ARCHITECTURE.md`.

Do not introduce microservices merely to separate logical modules.

### 7.2 Background processing

For the MVP:

- Use a PostgreSQL-backed job queue.
- Implement atomic job claiming.
- Use leases and expiration handling.
- Support bounded retries.
- Respect cancellation.
- Design jobs for idempotent execution.

Do not introduce RabbitMQ, AWS SQS, or another message broker unless explicitly requested or approved through an architectural decision.

### 7.3 Integrations

- Keep integration contracts provider-independent.
- Isolate provider-specific behavior inside adapters.
- Use read-only access by default.
- Apply query limits and timeouts.
- Do not expose provider credentials outside the trusted backend.
- Preserve partial evidence when collection is incomplete.

### 7.4 AI behavior

- AI assists investigations; it does not control infrastructure.
- AI output must be validated.
- Every evidence reference must resolve to application-provided evidence.
- Unsupported claims must not be presented as facts.
- AI must report insufficient evidence when appropriate.
- No autonomous remediation in the MVP.

### 7.5 Deployment

- Docker Compose is the primary self-hosted deployment approach for the MVP.
- Self-hosted installations must not depend on OpsPilot Cloud.
- The public AWS demo must use synthetic telemetry only.
- Customer credentials and customer telemetry must not be sent to a hosted control plane.

### 7.6 Avoid unnecessary infrastructure

Do not introduce the following into the MVP without explicit approval:

- Kubernetes.
- Helm.
- Service mesh.
- Multi-region deployment.
- Distributed microservices.
- Dedicated event streaming infrastructure.
- Custom telemetry storage.
- Custom LLM training.
- Autonomous remediation infrastructure.

---

## 8. Security and Privacy Rules

Security requirements are mandatory, not optional implementation enhancements.

### 8.1 Authorization

- Enforce authorization on the server.
- Scope workspace-owned resources to the authenticated user's permissions.
- Never rely on frontend visibility or client-side filtering as authorization.
- Prevent cross-workspace access through direct IDs and indirect relationships.
- Apply authorization consistently to background jobs.

Every operation involving workspace data must have an explicit authorization boundary.

### 8.2 Credentials and secrets

Never:

- Commit credentials.
- Return credentials in API responses.
- Include credentials in application logs.
- Send integration credentials to AI providers.
- Expose secrets to frontend code.
- Store encryption keys alongside encrypted credentials in the database.

Use the project's approved secret management and encryption mechanisms.

Credentials must be handled only by components that require them.

### 8.3 SSRF protection

Integration endpoints are potentially dangerous because users may configure external URLs.

Validate user-controlled endpoints.

Account for:

- Loopback addresses.
- Private network addresses.
- Link-local addresses.
- Cloud metadata endpoints.
- DNS resolution behavior.
- DNS rebinding.
- Redirects to prohibited destinations.
- Non-HTTP protocols.
- Unexpected ports.

Do not assume that validating a hostname once is sufficient.

Do not automatically follow redirects without enforcing the endpoint security policy.

### 8.4 Untrusted telemetry

Logs, traces, labels, annotations, and external responses are untrusted input.

They may contain:

- Malformed data.
- Extremely large payloads.
- Sensitive information.
- HTML or script-like content.
- Prompt injection instructions.
- Misleading or fabricated operational messages.

Never treat telemetry as trusted instructions.

Escape output appropriately and apply redaction before data is sent to AI providers.

### 8.5 Execution restrictions

Never introduce arbitrary shell execution or unrestricted command execution as part of an investigation workflow.

Do not allow AI output to directly trigger:

- Shell commands.
- Infrastructure modifications.
- Database mutations outside approved application workflows.
- Deployment operations.
- Credential changes.
- Destructive actions.

Future write-capable integrations require a separate security design and explicit authorization model.

### 8.6 Resource protection

Apply bounded limits to:

- HTTP request sizes.
- Query execution time.
- Returned telemetry volume.
- AI context size.
- AI output size.
- Background job duration.
- Retry attempts.
- Concurrent investigations.
- Pagination sizes.

Use cancellation tokens and timeouts for operations that can block or consume external resources.

---

## 9. AI-Specific Implementation Rules

AI functionality requires stricter validation than ordinary text processing.

### 9.1 Facts, hypotheses, and recommendations

Keep these concepts separate.

- Facts must be supported by collected evidence.
- Hypotheses are possible explanations that require verification.
- Recommendations are suggested next steps, not executed actions.

Do not present a plausible explanation as a confirmed root cause.

### 9.2 Evidence references

The application generates evidence IDs.

AI may reference only IDs included in its investigation context.

After receiving an AI response:

1. Validate the response schema.
2. Validate every referenced evidence ID.
3. Reject or safely handle unknown references.
4. Ensure referenced evidence belongs to the current investigation.
5. Verify that required evidence metadata exists.
6. Persist only validated results.

Never trust AI-generated evidence IDs.

### 9.3 Structured output

Use the structured output contract defined in `AI_DESIGN.md`.

Avoid parsing free-form prose when a structured response is expected.

Version AI response schemas when incompatible changes are introduced.

Handle:

- Missing fields.
- Invalid enum values.
- Malformed JSON.
- Unknown evidence references.
- Excessively long output.
- Provider refusal.
- Provider timeout.
- Rate limits.
- Partial responses.

### 9.4 Uncertainty

The system must be able to communicate:

- Insufficient evidence.
- Conflicting evidence.
- Low confidence.
- Missing telemetry sources.
- Incomplete collection.
- Unsupported conclusions.

Do not artificially increase confidence to make results look useful.

### 9.5 Testing

Use deterministic fake AI providers for ordinary automated tests.

Do not make paid external LLM calls part of the default unit or integration test suite.

Live AI evaluation should be an optional, separately controlled process.

Include regression tests for prompt injection and unsupported claims.

---

## 10. Integration Implementation Rules

Integration adapters isolate external systems from the core application.

### 10.1 Adapter boundaries

Provider-specific details must remain inside their respective adapters.

For example:

- PromQL belongs to the Prometheus integration.
- LogQL belongs to the Loki integration.
- Provider-specific response models belong to the corresponding adapter.

Do not leak provider-specific response types into Domain entities.

### 10.2 HTTP communication

Use managed HTTP clients and dependency injection.

Every external request should consider:

- Cancellation.
- Connection and request timeouts.
- Response size limits.
- Error mapping.
- Authentication.
- TLS validation.
- Safe endpoint handling.

Avoid creating a new unmanaged HTTP client for every request.

### 10.3 Retry behavior

Retry only failures that are likely to be transient.

Examples may include:

- Temporary network failures.
- Selected server errors.
- Provider rate limits, respecting retry guidance.

Do not retry:

- Invalid queries.
- Authentication failures.
- Authorization failures.
- Unsupported operations.
- Permanent configuration errors.

Use bounded retries and avoid retry storms.

### 10.4 Partial collection

An unavailable provider must not automatically be interpreted as a healthy system.

Distinguish between:

- Successful query with no matching data.
- Provider unavailable.
- Authentication failure.
- Query failure.
- Timeout.
- Partial response.
- Malformed response.

Preserve successfully collected evidence even if another collection step fails.

---

## 11. Database and Background Job Rules

### 11.1 Persistence

Follow `DATA_MODEL.md`.

- Use explicit workspace ownership relationships.
- Enforce important invariants at the appropriate application and database layers.
- Use foreign keys and unique constraints where required.
- Add indexes based on actual access patterns.
- Keep migrations reviewable.
- Avoid unnecessary schema complexity.

Do not modify production or persistent database data without explicit authorization.

### 11.2 Transactions

Use transactions to protect logically related database operations.

Do not hold database transactions open while waiting for:

- External telemetry providers.
- AI providers.
- Long-running network operations.
- Background processing.

Prefer short transactions around state changes and persistence.

### 11.3 Job processing

Background jobs must account for process crashes and concurrent workers.

Follow the job lifecycle defined in `ARCHITECTURE.md` and `DATA_MODEL.md`.

Verify:

- Atomic claiming.
- Lease ownership.
- Lease expiration.
- Heartbeats where needed.
- Bounded retries.
- Cancellation.
- Idempotency.
- Crash recovery.
- Duplicate execution handling.

Never assume that a job will execute exactly once.

Design job handlers so that repeated execution does not produce unintended duplicate effects.

---

## 12. Frontend Rules

Frontend implementation must follow the API contract and established application structure.

### 12.1 API boundaries

- Use documented API endpoints.
- Keep API communication in the appropriate client/service layer.
- Do not duplicate backend business rules as the only enforcement mechanism.
- Do not expose integration credentials or AI provider secrets.
- Handle authentication through the approved application mechanism.

### 12.2 User experience

For asynchronous operations, implement meaningful states:

- Initial.
- Loading.
- Running.
- Completed.
- Failed.
- Cancelled.
- Empty.

Display partial collection and provider errors clearly.

Do not silently convert failures into empty successful results.

### 12.3 Data validation

Validate user input before submission for usability.

The backend remains responsible for authoritative validation and authorization.

Do not trust client-provided IDs, workspace ownership, or permissions.

---

## 13. Testing Requirements

Tests are part of the implementation, not optional cleanup.

Follow `TESTING.md`.

### 13.1 Testing workflow

Run tests in increasing scope:

1. Relevant unit tests.
2. Relevant application tests.
3. Relevant integration tests.
4. Relevant API or frontend tests.
5. Broader regression suite when practical.

Run the appropriate build and formatting checks.

If a test cannot run because of missing infrastructure, unavailable services, or environment limitations, report that explicitly.

### 13.2 Important regression areas

Pay particular attention to:

- Workspace authorization.
- Cross-workspace data isolation.
- Credential leakage.
- SSRF protection.
- Query and payload limits.
- Cancellation behavior.
- Job concurrency and lease recovery.
- AI schema validation.
- Evidence reference validation.
- Prompt injection resistance.
- Provider timeout and failure handling.
- Partial telemetry collection.

### 13.3 Test quality

Tests should verify observable behavior.

Avoid tests that merely reproduce implementation details.

Do not weaken assertions to make a failing test pass.

Do not remove an existing test because it exposes a bug unless the requirement has genuinely changed and the replacement test covers the new behavior.

### 13.4 Honest reporting

Distinguish between:

- Tests executed and passed.
- Tests executed and failed.
- Tests not executed.
- Tests skipped because of environmental limitations.

Never report a successful test run based only on code inspection.

---

## 14. Tool Usage and Operational Safety

AI agents may have access to terminals, repository tools, cloud environments, and external services.

Use them conservatively.

### 14.1 Inspect commands first

Before executing an unfamiliar command:

1. Understand what it does.
2. Determine whether it modifies files or external state.
3. Check whether it requires elevated permissions.
4. Confirm that it is appropriate for the task.

Prefer targeted commands over broad operations.

### 14.2 Destructive operations

Do not perform the following without explicit user authorization:

- Deleting user data.
- Resetting databases.
- Dropping database tables.
- Rewriting Git history.
- Running `git reset --hard`.
- Force-pushing.
- Deleting cloud resources.
- Deploying to production.
- Rotating credentials.
- Modifying access policies.
- Replacing persistent storage.
- Running destructive migrations against persistent environments.

A task request to implement a feature does not imply permission to perform unrelated destructive operations.

### 14.3 External services and costs

Do not make unnecessary external API calls.

Avoid paid AI provider calls by default.

Do not create expensive cloud resources simply to validate a small code change.

For AWS-related tasks, inspect the current infrastructure configuration and estimated impact before applying changes.

### 14.4 Environment variables and secrets

Never print secret values while inspecting configuration.

Use placeholders in examples.

If a secret appears in command output, logs, or a diff, treat it as a potential exposure and report it.

---

## 15. Git and Change Management

### 15.1 Git operations

Agents may inspect Git history and working tree state.

Agents must not commit, push, create releases, or rewrite history unless explicitly requested.

Do not change the user's branch or discard existing work.

### 15.2 Change isolation

Keep changes focused.

Avoid unrelated formatting changes across large parts of the repository.

Do not modify generated code, lock files, or build artifacts unless the task requires it.

If dependency files change, explain why.

### 15.3 Final diff review

Before reporting completion, inspect:

```bash
git status --short
git diff --stat
git diff
```

Check for:

- Unexpected files.
- Accidentally included secrets.
- Debug code.
- Temporary files.
- Unnecessary dependencies.
- Unrelated formatting.
- Missing tests.
- Incomplete implementation.

---

## 16. Documentation and Architectural Decisions

Documentation should remain consistent with actual behavior.

Update relevant documentation when changing:

- API contracts.
- Domain entities.
- Database schema.
- Configuration.
- Security behavior.
- AI response contracts.
- Integration capabilities.
- Deployment procedures.
- Architectural boundaries.

### 16.1 Architectural Decision Records

Use ADRs for decisions that materially affect the architecture.

Examples:

- Changing the authentication mechanism.
- Introducing a message broker.
- Changing the job processing model.
- Adding a new persistence technology.
- Introducing a new deployment mode.
- Changing how AI providers are integrated.

Do not create an ADR for every minor implementation choice.

An ADR should include:

- Context.
- Decision.
- Alternatives considered.
- Consequences.
- Status.

Do not silently turn an unresolved question in the documentation into a permanent architectural decision.

---

## 17. Definition of Done

A task is complete when all applicable conditions are satisfied.

### Implementation

- [ ] The requested behavior is implemented.
- [ ] Existing functionality remains intact.
- [ ] Architectural boundaries are respected.
- [ ] Security requirements are preserved.
- [ ] Error handling is implemented.
- [ ] Cancellation and resource limits are considered where relevant.
- [ ] No unrelated scope was introduced.

### Quality

- [ ] Relevant tests were added or updated.
- [ ] Relevant tests were executed.
- [ ] Build and validation checks were executed where practical.
- [ ] The final diff was reviewed.
- [ ] No accidental secrets or temporary files were introduced.

### Documentation

- [ ] Relevant documentation was updated.
- [ ] API or configuration contracts remain consistent.
- [ ] Architectural decisions are recorded when necessary.

### Reporting

- [ ] Changed files are summarized.
- [ ] Test results are reported accurately.
- [ ] Known limitations are disclosed.
- [ ] Unresolved decisions are identified.

Not every task requires every checklist item. Mark items as not applicable when appropriate rather than performing unnecessary work.

---

## 18. Final Response Format

After completing a task, provide a concise report.

Use the following structure:

### Summary

Describe the implemented behavior and the reason for the change.

### Changed Files

List the important files and briefly explain their purpose.

### Tests

Report:

- Commands executed.
- Tests passed.
- Tests failed.
- Tests not executed and why.

### Limitations and Risks

Mention unresolved issues, assumptions, and known limitations.

### Follow-up

Mention only genuinely necessary next steps.

Do not:

- Claim completion when implementation is partial.
- Claim tests passed when they were not executed.
- Hide known failures.
- Describe speculative future work as implemented functionality.
- Provide long explanations of routine code changes.

---

## 19. Recommended Task Prompt Template

The following template can be used when assigning work to an AI coding agent.

```text
Task:
[Describe the required change.]

Expected behavior:
[Describe observable behavior and acceptance criteria.]

Relevant documentation:
[List relevant documents, or ask the agent to identify them.]

Constraints:
- Follow AI_AGENT_GUIDE.md.
- Preserve existing user changes.
- Do not introduce unrelated features.
- Follow existing architecture and security requirements.
- Do not perform destructive operations without authorization.

Testing:
[Specify required tests, or ask the agent to determine them.]

Expected result:
- Implementation.
- Relevant tests.
- Documentation updates where necessary.
- Concise completion report.
```

Agents must still inspect the repository independently. This template does not replace repository reconnaissance.

---

## 20. Document Maintenance

This guide should evolve alongside the project.

Update it when:

- The development workflow changes.
- New agent-specific risks are identified.
- Repository conventions change.
- Security requirements change.
- Repeated agent mistakes reveal missing guidance.

Keep this document focused on agent behavior.

Detailed technical standards belong in their respective documents, especially `DEVELOPMENT_GUIDE.md`, `SECURITY.md`, and `TESTING.md`.

The objective is not to make agents follow a large collection of arbitrary rules. It is to make their work predictable, safe, maintainable, and aligned with the actual OpsPilot implementation.
