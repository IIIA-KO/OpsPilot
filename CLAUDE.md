# OpsPilot

AI-assisted incident investigation for engineering teams. An engineer opens an investigation; the Worker collects bounded, read-only evidence from the team's own Prometheus and Loki; an AI provider produces a structured, evidence-cited analysis (facts, hypotheses, next steps). OpsPilot never changes the systems it observes. Self-hosted with Docker Compose; a public demo runs on AWS with synthetic telemetry only.

**Current state:** Phases 0, 1, 2, 2.5, 3, 4, 5, 5.4 and 5.5 are implemented: the solution, investigations, background jobs, authentication, Prometheus and Loki integrations, evidence collection, AI analysis with an RCA draft and several AI providers per workspace, evidence requests of the AI, tests and Docker Compose. Phase 6 is implemented too: the site, served by the API, with sign-in, first setup, integrations, AI settings, investigations, evidence, AI results, RCA documents, people, events and workspace settings. Phase 7 is implemented: a sample shop with six incidents and a public demo mode (ADR 0044). Phase 7.1 is built: the public demo shows recorded investigations (`docker-compose.demo.yml`), and the live one needs an own AI key (`docker-compose.demo-live.yml`). Phase 7.2 is built: a separate static website with a landing page and the user documentation (`frontend/opspilot-site`, ADR 0045). Phase 8 is written: a second database account (ADR 0046), GitHub workflows, the website for GitHub Pages and the AWS demo in Terraform (ADR 0047). Nothing runs on AWS yet: the trial needs the owner's approval.

## Stack

- Backend: C# / .NET 11 (D-02), ASP.NET Core API + separate Worker process, EF Core, PostgreSQL.
- Background jobs: PostgreSQL-backed queue (atomic claim, leases, bounded retries, idempotent handlers).
- Frontend: React, TypeScript (strict), Vite, React Router, TanStack Query (FRONTEND_DESIGN §3).
- Integrations: Prometheus and Loki through provider-neutral abstractions.
- Tests: xUnit, Testcontainers (real PostgreSQL), WebApplicationFactory; Vitest, React Testing Library, Playwright.
- Deploy: Docker Compose (self-hosted); AWS ECS Fargate + RDS + Terraform (hosted demo); GitHub Actions with OIDC.

## Layout (ARCHITECTURE §5)

```
src/OpsPilot.{Domain,Application,Infrastructure,Api,Worker}
src/Shared/                                                (compiled into Api and Worker)
src/OpsPilot.Integrations.{Abstractions,Prometheus,Loki}
src/OpsPilot.AI.{Abstractions,OpenAICompatible,Anthropic}
frontend/opspilot-web/
frontend/opspilot-site/                                    (website and user documentation)
tests/OpsPilot.*.Tests/
docker-compose.yml, docker-compose.dev.yml, docker-compose.demo.yml, docker-compose.demo-live.yml
deploy/docker/
deploy/demo/                                               (sample shop with synthetic telemetry)
deploy/terraform/{base,demo}                               (AWS trial of the recorded demo)
.github/workflows/                                         (checks, website, AWS demo)
docs/   (specifications, OPEN_DECISIONS.md, adr/)
```

Dependency direction: ARCHITECTURE §6 (D-01 decided). Domain depends on nothing; provider contracts live in the Integrations/AI abstraction projects; adapters never reference Application; Api and Worker are composition roots; provider SDKs never reach Domain or Application.

## Documentation authority

Read only the documents a task needs. Detailed rules live in the documents; do not copy them here.

| Area | Authority |
|---|---|
| Product scope and requirements | `docs/PROJECT_SPEC.md` |
| Architecture and boundaries | `docs/ARCHITECTURE.md` |
| Phase order and acceptance criteria | `docs/IMPLEMENTATION_PLAN.md` |
| Domain and persistence | `docs/DATA_MODEL.md` |
| HTTP API contracts | `docs/API_SPECIFICATION.md` |
| Security (mandatory) | `docs/SECURITY.md` |
| Authentication and authorization design | `docs/AUTHENTICATION_DESIGN.md` |
| AI processing and output | `docs/AI_DESIGN.md` |
| Observability integrations (customer telemetry) | `docs/INTEGRATIONS_DESIGN.md` |
| OpsPilot's own logs, metrics, health | `docs/OBSERVABILITY_DESIGN.md` |
| Deployment | `docs/DEPLOYMENT.md` |
| CI/CD pipelines | `docs/CI_CD.md` |
| Configuration | `docs/CONFIGURATION.md` |
| Synthetic demo | `docs/DEMO_ENVIRONMENT.md` |
| Testing | `docs/TESTING.md` |
| Results of the AI evaluation | `docs/AI_EVALUATION.md` |
| Coding conventions | `docs/DEVELOPMENT_GUIDE.md` |
| Build and run from source | `docs/LOCAL_DEVELOPMENT.md` |
| Frontend structure and behaviour | `docs/FRONTEND_DESIGN.md` |
| Agent workflow and behaviour | `docs/AI_AGENT_GUIDE.md` |
| Known conflicts and open decisions | `docs/OPEN_DECISIONS.md` |

All documents above are authoritative for their area (D-14). Where two areas overlap: SECURITY wins over AUTHENTICATION_DESIGN, CI_CD and every other document; API_SPECIFICATION wins over FRONTEND_DESIGN on request/response contracts; INTEGRATIONS_DESIGN owns customer telemetry, OBSERVABILITY_DESIGN owns OpsPilot's own; AI_AGENT_GUIDE governs how agents work, never what the product does.

Conflicts: follow `AI_AGENT_GUIDE.md` §2.2. Check `docs/OPEN_DECISIONS.md` first; if the item is listed and Open, report its ID and do not pick an answer. Examples, JSON samples, SQL and numeric limits in the docs are illustrative unless a document says they are a contract.

## Fixed decisions (do not change without the owner's explicit approval and an ADR)

- Modular monolith; API and Worker are separate processes from one codebase. No microservices, Kubernetes, Helm, service mesh or event streaming.
- PostgreSQL job queue. No RabbitMQ or SQS unless explicitly approved (D-15).
- Prometheus and Loki first; integrations are read-only, always (D-17).
- AI assists and never remediates (D-16). No AI tool calling or MCP in the MVP, except evidence requests from a fixed read-only list in Phase 5.5 (ADR 0039).
- Customer telemetry and credentials stay under the customer's control; self-hosted never depends on OpsPilot Cloud.
- Public demo uses synthetic telemetry only.
- Docker Compose for self-hosting; AWS for the hosted demo.

## Security non-negotiables

Full requirements: `docs/SECURITY.md`. Never weaken a control to make code or a test easier.

- Workspace authorization is enforced server-side on every operation, including in Worker jobs. A known ID is never authorization.
- Credentials never appear in logs, prompts, API responses, job payloads, evidence or frontend code. Stored credentials are encrypted; keys live outside the database.
- User-configured endpoints pass SSRF validation, including resolved addresses and redirects.
- Telemetry and AI output are untrusted input. AI output is schema-validated, and every evidence reference must resolve to application-provided evidence for the same investigation and workspace.
- Every external call has limits, timeouts, cancellation and payload caps.
- Nothing executes shell commands or destructive operations based on AI output.
- A security control ships in the phase that introduces the risk, not later (D-18 decided; see IMPLEMENTATION_PLAN §1.4, §3.4, Phase 8 entry gate).

## Workflow

- Implement phases with `/implement-phase <n>`; never start the next phase automatically.
- Review with `/review-implementation` and `/verify-architecture`.
- Steps, task boundaries and definition of done: `AI_AGENT_GUIDE.md` §5, §6, §17. Report format: §18.

## Agent delegation

The main session orchestrates and owns every architectural decision.

| Agent | Use for | Writes |
|---|---|---|
| `architect` | Design and boundary review | No |
| `security-reviewer` | Security review of changes | No |
| `backend-developer` | C# / EF Core / API / Worker work | Yes |
| `frontend-developer` | React / TypeScript work | Yes |
| `test-engineer` | Tests and acceptance checks | Tests only |

- Run agents in parallel only when they touch different files. Never let two agents edit the same file.
- Implementation agents must report changed files and test results; review their diff before accepting it.
- `architect` and `security-reviewer` have no shell: give them the changed file list and the relevant diff hunks.
- After combining work, run the integrated build and tests yourself.

## Testing

- Run focused tests first, then broader suites (`TESTING.md`). No paid AI calls in default tests; use the fake provider.
- Report tests as passed, failed, not run or skipped, with the command used. Never claim a result you did not observe.

## Code comments

- Write no comments by default, including `///` summaries and tests. The only exception: one line on why, where the code looks wrong or removable and changing it would cause a bug (`DEVELOPMENT_GUIDE.md` §6.1.1).

## Git and operational safety

- Inspect `git status` before changing files; uncommitted work belongs to the user.
- Never commit, push, reset, rebase, force, delete branches, drop databases or volumes, run destructive migrations, rotate secrets or deploy without explicit approval in the current conversation.
- Never print secret values. Do not create paid cloud resources to test a change.
