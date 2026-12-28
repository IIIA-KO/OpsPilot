# Open Decisions and Documentation Conflicts

Register of conflicts and unresolved decisions found in the specification set during repository onboarding (2026-12-20). Agents must check this file before choosing an interpretation that touches one of these items.

Rules:

- An entry is **Open** until the project owner decides. Agents report the entry ID and do not pick an answer on their own.
- A recommendation is a proposal, not a decision.
- When an entry is decided, record the decision (and an ADR when it is architectural, see `AI_AGENT_GUIDE.md` §16.1), update the affected documents, and mark the entry **Decided** with a one-line summary.
- Doc abbreviations: SPEC, ARCH, PLAN, DEV, DM (DATA_MODEL), API, AUTH, FE, SEC, AI, INT, OBS, DEP, CFG, DEMO, TEST, CICD. `§` numbers are the documents' own.

---

## A. Before or during Phase 0

| ID | Conflict | Impact | Recommendation |
|---|---|---|---|
| D-01 | **Decided 2026-12-20:** ARCH §6 is the graph, extended to AI the same way as Integrations (`AI.Abstractions` → Domain; provider contracts and `InvestigationContext`/`InvestigationAnalysis` live in the abstraction projects; adapters reference only their abstractions). DEV §5 rules 5 and 9 added to ARCH §6.1 as rules 9–10; DEV §5 now points to ARCH §6. ADR 0011, written in Phase 0. **Implementation note 2026-12-27:** `InvestigationContext` and the analysis report live in Application, because an adapter needs only text and a schema (ADR 0011). | — | — |
| D-02 | **Decided 2026-12-20:** .NET 11 (STS, released 2026-11-10, supported to 2028-11-14 per the official .NET support policy, same end date as .NET 10 LTS). Exact SDK pinned in `global.json` in Phase 0; PLAN §0.2 and DEV §3.1 updated. | — | — |
| D-03 | **Decided 2026-12-20:** no empty projects. Phase 0 creates Domain, Application, Infrastructure, Api, Worker and only test projects with real tests; `Integrations.*` in Phase 3, `AI.*` in Phase 5. PLAN §0.2 updated. | — | — |
| D-04 | **Decided 2026-12-20:** Phase 0 Compose has api and worker only. PostgreSQL joins Compose in Phase 2 (§2.1) together with the first migration and its Testcontainers tests. PLAN §2.1 updated. | — | — |
| D-05 | **Decided 2026-12-20:** DEMO §13.1 wins. Base Compose = api, worker (+ postgres from Phase 2); Prometheus, Loki, synthetic generator and Grafana under the `demo` profile. DEP §5.1 updated. | — | — |
| D-06 | **Decided 2026-12-20:** `deploy/docker/api.Dockerfile` and `deploy/docker/worker.Dockerfile` (DEP §5.2, ARCH §5 tree); synthetic demo services in `deploy/demo/<service>/Dockerfile` (Phase 7). CICD paths updated. | — | — |
| D-07 | **Decided 2026-12-20:** the Worker hosts a minimal ASP.NET Core health-check endpoint (`/health/live`, `/health/ready`) on an internal, unpublished port; liveness tracks the job-polling loop. DEP §11.1 updated. | — | — |
| D-08 | **Decided 2026-12-20:** `OpsPilot.Architecture.Tests` is created in Phase 0 with the ARCH §6 rules and grows with each new project; library chosen in Phase 0 after a maintenance check. TEST §15 and PLAN §0.2 updated. | — | — |
| D-09 | **Decided 2026-12-27:** one project, `OpsPilot.AI.Tests`, for the adapter tests, the made-up incidents and the evaluation. Tests that ask a real model are skipped unless they are switched on (TEST §12.7). ARCH §5 updated. | — | — |
| D-10 | **Decided 2026-12-20:** pnpm (version pinned via `packageManager` in `package.json`) and Node 26 pinned in `frontend/opspilot-web/.nvmrc`; CICD §8 and §18, TEST, SEC and AI_AGENT_GUIDE commands updated. License: **AGPL-3.0** (owner keeps the option of a hosted offering; PLAN §0.1 updated). | — | — |
| D-11 | **Decided 2026-12-20:** Serilog as the logging backend behind `ILogger<T>` (code never depends on Serilog types outside host setup), logs exported over OTLP; OpenTelemetry SDK for metrics and traces; trace/span IDs on every log event. Secret redaction (SEC) applies to Serilog enrichers and sinks. DEV §3.1 updated. | — | — |
| D-12 | **Decided 2026-12-20:** one ADR list = ARCH §18 (renumbered 0001–0012, incl. 0011 dependency graph and 0012 logging); files `docs/adr/NNNN-short-title.md`, each written in the first phase that implements it; Phase 0 writes 0001, 0002, 0011, 0012. DEV §19.1 points to ARCH §18. The ADR tables in AI_DESIGN, INTEGRATIONS_DESIGN and DATA_MODEL were folded in as 0013–0035 (three duplicates merged into 0004–0006). | — | — |
| D-13 | **Decided 2026-12-20:** CI selects tests by project, no traits. Fast group: Domain, Application, Architecture tests; integration group (Docker/Testcontainers): Infrastructure, Api tests; later projects join the group matching their dependencies. CICD §7.5–7.6 updated. | — | — |
| D-14 | **Decided 2026-12-20:** all five (`AI_AGENT_GUIDE`, `AUTHENTICATION_DESIGN`, `FRONTEND_DESIGN`, `OBSERVABILITY_DESIGN`, `CI_CD`) are full authorities for their areas, listed in root `CLAUDE.md`. Overlap rules: SECURITY wins everywhere; API_SPECIFICATION wins on contracts over FRONTEND_DESIGN; INTEGRATIONS_DESIGN = customer telemetry, OBSERVABILITY_DESIGN = OpsPilot's own; AI_AGENT_GUIDE governs agent workflow, not product behaviour. | — | — |

## B. Fixed constraints that some documents state more weakly

The project owner's fixed decisions win. The weaker wording should be corrected in the documents.

| ID | Document wording | Fixed decision |
|---|---|---|
| D-15 | **Fixed 2026-12-20:** ARCH §8.2 now says no external broker (SQS/RabbitMQ) without an owner-approved ADR. | No RabbitMQ/SQS unless explicitly approved through an ADR (ARCH §19.9, AI_AGENT_GUIDE §7.2). |
| D-16 | **Fixed 2026-12-20:** SPEC §10, DEMO §21 and ARCH §10.5 now say remediation is excluded permanently and the model has no tools in the MVP. **Changed 2026-12-27:** from Phase 5.5 the model may ask for more evidence from a fixed read-only list that the application checks and runs (ADR 0039). | AI assists, never remediates. No other AI tool use, and no MCP before Phase 11. |
| D-17 | **Fixed 2026-12-20:** SPEC §1.4.7/§5.1 and the PLAN MCP section now say read-only, always; writes need a separate security design and ADR. | Integrations are read-only. Write capability needs a separate security design (AI_AGENT_GUIDE §8.5). |

## C. Security and privacy (cross-phase)

| ID | Conflict | Impact | Recommendation |
|---|---|---|---|
| D-18 | **Decided 2026-12-20:** each control ships in the phase that creates the risk. PLAN updated: §1.4 workspace check + cross-workspace test on every endpoint from Phase 1; §3.4 credential encryption, SSRF validation and log redaction (moved from §9.2–9.3); Phase 8 entry gate (final auth, dev auth off, isolation tested); Phase 9 becomes verify-and-harden. | — | — |
| D-19 | **Decided 2026-12-20:** honest promise plus local path. SPEC §8.2 reworded (redacted evidence goes only to the operator-configured AI endpoint, opt-in per workspace, sent data visible); FR-027 is Must via an OpenAI-compatible provider with configurable `BaseUrl`; PLAN Phase 5 adds opt-in, sent-data record and a local-model test; §10.4 check made verifiable; AI_DESIGN §16.2 and config updated. | — | — |
| D-20 | **Decided 2026-12-20:** one always-on `SensitiveDataRedactor` rule set, used in Serilog output (PLAN §1.3, Phase 1) and in the evidence pipeline before persistence and AI context (PLAN §4.2, Phase 4). Operators can add patterns, never disable. SEC §10.3 updated. | — | — |
| D-21 | **Decided 2026-12-20:** never log full prompts or responses, no debug switch; metadata only. Inspection goes through the D-19 sent-data record. AI §10.4 updated. | — | — |
| D-22 | **Decided 2026-12-20:** `CONFIGURATION.md` owns every limit key and default; other docs describe intent and defer to it. Starting values: 5 MB provider response, 50,000 AI input characters (INT §12.1 changed from 10 MB). Evidence-record counting and aggregation settled in Phase 4 with measurements. | — | — |
| D-23 | **Decided 2026-12-20:** contract in SEC §9.0. http/https only (HTTPS required in hosted demo); any port; no URL credentials; redirects never followed; resolve once, validate all addresses, connect to the validated IP; loopback/link-local/metadata always blocked; private ranges blocked unless on one operator-controlled global allowlist in deployment config, never widenable in-app. | — | — |
| D-24 | **Decided 2026-12-20:** the demo uses the normal allowlist, listing only its own internal Prometheus/Loki hostnames; integration create/update endpoints are disabled in the demo configuration (pre-seeded integrations only). No code bypass. PLAN §7.4 and CFG §14.4 updated. | — | — |
| D-25 | **Decided 2026-12-20:** credentials stored in PostgreSQL as AES-GCM ciphertext + key-version ID; master key from a Docker secret (self-hosted) or AWS Secrets Manager (demo), never in the DB. Data Protection for auth cookies only, key ring on a mounted volume. ARCH §7.4, SEC §8.2, AUTH §15.5 updated. | — | — |

## D. Domain and API contracts (Phases 1–5)

| ID | Conflict | Recommendation |
|---|---|---|
| D-26 | **Decided 2026-12-21:** DM §5.5 owns the seven domain states; creating an investigation schedules it (lands in `Queued`, no separate Start use case); the API exposes five public values through one mapping (Draft/Queued → `pending`, CollectingEvidence/Analyzing → `running`). Transitions follow DM §5.5, including Draft/Queued → Cancelled and the explicit Failed → Queued retry. API §7.4 updated; ADR 0036. | — |
| D-27 | **Decided 2026-12-25:** API statuses are `pending`, `active`, `error`, `disabled`, with `lastValidatedAt`; the AI provider is not an integration. `POST .../disable` and `.../enable` (Owner, Admin, audited): disabling keeps the credentials, enabling returns to `pending`. A changed scheme, host or port needs new credentials in the same request. API §7.3, §12, INT §4.2 and AUTH §11.2 updated. | — |
| D-28 | **Decided 2026-12-21:** the API keeps `integrationIds[]`; DM gets a many-to-many association (as DM §5.5 already prescribes for several integrations). Both arrive in Phase 3 with integrations; Phase 1 create has no integration field. API §13.2 updated. | — |
| D-60 | **Decided 2026-12-27:** creating an investigation accepts an optional `context.serviceName` (200 characters, no control characters). It limits every evidence query through the integration's `serviceLabel`; without it, all services are queried within the limits. `environment` is not part of the contract. API §13.2, DM §5.5 and §8.5 updated. | — |
| D-61 | **Decided 2026-12-22:** the incident time range is required and its end is strictly after its start (API §13). Columns `incident_started_at` and `incident_ended_at` are NOT NULL with a strict CHECK; `started_at` records when processing started. DM §5.5, §8.5 updated. | — |
| D-62 | The API, Worker and `migrate` share one database role. It is not a superuser, but it owns the database, so the API and Worker could change the schema (SEC §13.1, CI §14.3). | Before the first self-hosted release or the AWS demo. Recommended: a second role for the API and Worker that can only read and write rows. |
| D-63 | **Decided 2026-12-22:** Phase 2.5 adds `audit_events` for account, sign-in and workspace events and for creating and cancelling investigations. DM §5.11 lists the actions. | — |
| D-64 | **Decided 2026-12-24:** the Worker's maintenance deletes audit events after `Retention:AuditEventsDays` (365 by default, 1 to 3650) and finished jobs after `Retention:FinishedJobsDays` (30). DM §12.5, §12.7 and CFG §13.4 updated. | — |
| D-65 | **Decided 2026-12-27:** the adapters own PromQL and LogQL. The Application asks for a neutral signal (request rate, error rate, latency, error logs) with a time range, service label and optional service. A signal the source does not have is recorded as a limitation. INT §7.3 and §8.3 updated; ADR 0025. | — |
| D-66 | **Decided 2026-12-27:** the Worker may query every integration except disabled and deleted ones, so `pending` and `error` are tried. It checks the status when the job runs. INT §9.1 updated. | — |
| D-67 | **Decided 2026-12-27:** a job waits for the longer of its normal retry delay and the provider's `Retry-After`, never longer than `BackgroundJobs:MaximumRetryDelaySeconds`. INT §13.2 updated. | — |
| D-68 | Should OpsPilot read the customer's source code (GitHub first), so that an analysis can point to a likely file, line and change? No document plans it; Phase 11 lists only Elasticsearch, OpenTelemetry and MCP. Open: how to learn which commit runs in production, how a service maps to a repository, how a customer opts in to sending code to the AI provider, how secrets in code are redacted, and in which phase. | After Phase 5; nothing in Phases 4 and 5 depends on it. Recommended: a read-only Git adapter with a code evidence type. The application, not the model, selects files from stack traces and from changes between releases. Code is untrusted input, and a cause stays a hypothesis (PROJECT_SPEC §2.2). |
| D-69 | **Decided 2026-12-27:** the analysis is a separate job, queued when collection has finished, with its own attempts and time limit. Implemented in Phase 5 (ADR 0040). | — |
| D-71 | **Decided 2026-12-27:** Owners and Admins switch the AI analysis of a workspace on and off; it is off at first and every change is audited. AUTH §11.2 and API §15.5 updated. | — |
| D-72 | **Decided 2026-12-27:** without a provider or without the workspace's consent the evidence is collected and kept, and the investigation then fails with a reason. A retry analyzes the kept evidence. Wrong or incomplete AI settings stop the Worker's start. CFG §9.6 updated. | — |
| D-73 | **Decided 2026-12-27:** the exact redacted context that is sent is stored with its model, prompt version and evidence IDs. Workspace members can read it; it is deleted with the evidence. DM §5.7.1, API §15.4; ADR 0040. | — |
| D-74 | **Decided 2026-12-27:** the AI provider has its own allowlist for private addresses, `Security:AiEndpoints`. SEC §9.0, CFG §14.2; ADR 0019. | — |
| D-70 | The RCA draft (AI §7.9) is built from the stored result, and an engineer edits and approves it. Open: where the edited text is stored, who may approve it, and in which formats it can be exported. | Before Phase 6. Recommended: a separate document per investigation, so the AI result stays unchanged; Members edit their own, Owners and Admins approve; Markdown export first. |
| D-29 | **Decided 2026-12-27:** evidence types are `Log`, `Metric`, `Trace`, `Event` and `Context`. Phase 4 produces `Log` and `Metric`; the others are reserved. API §7.5 updated. The response shape of the evidence endpoints (API §14) comes with them in Phase 6. | — |
| D-30 | **Decided 2026-12-20:** results with invalid evidence references are rejected, never stored as completed (API §15.3 updated). Result shape and `/result` version: Phase 5. | — |
| D-31 | **Decided 2026-12-22:** an idempotency key is unique per workspace, user and operation, and lives for 24 hours. DM §5.9, §8.9 and API §20 updated. | — |
| D-32 | **Decided 2026-12-22:** all authentication endpoints live under `/api/v1/auth`: `antiforgery`, `login`, `logout`, `me`, `change-password`, `register`. API §10 rewritten. | — |
| D-33 | **Decided 2026-12-20:** `IdentityUser<Guid>` mapped onto `users`, unique normalized-email index (DM updated). | — |
| D-34 | **Decided 2026-12-22:** the AUTH §11.2 matrix applies. Viewers read; Members create investigations and cancel their own; Owners and Admins cancel any, and only they manage or test integrations. AUTH §11.2, API §12.7 and §13.4 updated. | — |
| D-35 | **Decided 2026-12-21:** a workspace the user is not a member of answers 404 (`Workspaces.NotFound`), the same as one that does not exist; a member without the permission gets 403 (`Workspaces.AccessDenied`). One helper (`WorkspaceAuthorization`) makes the choice. AUTH §9.7 and API §8.2 updated; ADR 0029. | — |
| D-36 | **Decided 2026-12-22:** the frontend gets the token from `GET /api/v1/auth/antiforgery` and sends it in `X-CSRF-TOKEN`. Cookies use the `__Host-` prefix everywhere except the Development environment, which allows plain HTTP. AUTH §8.1, §8.5, §13 updated. | — |
| D-37 | **Decided 2026-12-22:** a job stores its initiating user. The Worker rechecks that user's access every time it claims the job; without access the job and the investigation are cancelled. AUTH §10.5, DM §5.8 updated. | — |
| D-38 | **Decided 2026-12-22:** an integration that investigations refer to is disabled and its credentials removed, never deleted as a row (added 2026-12-25 in Phase 3, owner confirmation pending: the row is marked with `deleted_at`, so that it cannot be enabled again and its name is free); audit events have no foreign keys to workspaces or users, so history outlives them; referenced tables are created first. Applies when those tables arrive (Phase 3 and the first audit events). DM §8.11, §12.3, §12.7 updated. | — |
| D-39 | **Decided 2026-12-22:** optimistic concurrency uses PostgreSQL's `xmin` as the EF Core row version, on `investigations` first. Jobs are guarded by a lease token instead (ADR 0004). DM §3 updated. | — |
| D-40 | **Decided 2026-12-20:** ASP.NET Core Identity with cookie authentication per AUTH. ARCH §20, SEC §6.1 updated; CFG §7 token settings removed. Reasons, server-side sessions and the HTTPS rule: ADR 0028 (2026-12-22). | — |
| D-41 | **Decided 2026-12-27:** hypotheses have an `id` that actions refer to. Severity is `Low`, `Medium`, `High` or `Critical`; importance, priority and confidence are `Low`, `Medium` or `High`, with no numeric score. Findings use `evidenceIds`; hypotheses use `supportingEvidenceIds` and `contradictingEvidenceIds`. Every finding and hypothesis cites at least one piece of evidence. Action types are `Investigation`, `Diagnostic`, `Mitigation` (reduce the effect now) and `Prevention` (stop it from happening again); all are suggestions for a person, never actions of OpsPilot. AI §7, §8.2 and DEV §8.2 updated. | — |
| D-42 | **Decided 2026-12-20:** each analysis run persists the evidence ID set that was in its context (AI §8.3 updated). | — |
| D-43 | **Decided 2026-12-27:** prompts are versioned files in the repository, and each result records its prompt version. A malformed answer gets one repair attempt, then the analysis fails. AI §4.6, §8.5, §20 updated. | — |
| D-44 | **Decided 2026-12-20:** application-controlled query templates only; the LLM never writes queries (INT §21 Q1 answered). `ServiceName`-to-label mapping (decided 2026-12-25): each integration has an optional `serviceLabel`, default `service`, which the Phase 4 templates use. | — |
| D-45 | **Decided 2026-12-27:** the customer chooses the AI provider and brings their own key or a local model. Phase 5 builds two adapters: one for the OpenAI-compatible API (OpenAI, Google Gemini, Ollama, vLLM and similar) and one for Anthropic's own API, because Anthropic describes its OpenAI-compatible endpoint as meant mainly for testing. Gemini gets its own adapter only if it fails the evaluation. One provider per installation, set in the server settings with the key as a secret; a provider per workspace may come later (AI §16.1). OpsPilot never switches to another provider by itself. Every answer passes the same validation, and the docs list the models that were tested. The fake exists only in test code and test images; E2E tests reach it as a test server through `BaseUrl`. During development, prompts are tried by hand in a separate Claude Code session without tools, with made-up incidents only. CFG §9, AI §4.5, ARCH §5 and TEST §17.3 updated. | — |
| D-46 | **Decided 2026-12-20:** paid live AI evals run only on prompt/model/schema change or manually, never scheduled (TEST §21.3 updated). | — |

## E. Deployment, demo, configuration, CI (Phases 7–10)

| ID | Conflict | Recommendation |
|---|---|---|
| D-47 | AWS topology: DEMO §14.1 runs Prometheus, Loki and synthetic services on Fargate; DEP §8 and ARCH §14.2 show only API and Worker. Always-on vs scheduled demo open (DEP §19 Q6); NAT gateway vs VPC endpoints open (DEP §8.3). | Decide with a written monthly cost estimate before Phase 8. |
| D-48 | Frontend hosting: S3 (SPEC §9.3) vs CloudFront (ARCH §14.2) vs container image (CICD §10); same-origin cookie auth vs CORS and `VITE_API_BASE_URL` (CFG §17, §19.1); self-hosted serving undefined. | Phase 6/8. |
| D-49 | Demo auth model and who may run failure scenarios (DEMO §12.2 vs §16.2; CFG §14.5). | Phase 7. |
| D-50 | Scenario lists differ (DEP §8.7, TEST §20.1, DEMO §9); TEST §13 `api-latency-001` needs a deployment-timestamp signal DEMO does not generate. | Phase 7. |
| D-51 | DEMO §7 collects logs with Alloy: needs the Docker socket in Compose (against DEP §6.2) and does not map cleanly to Fargate. | Phase 7/8. |
| D-52 | **Decided 2026-12-20:** no published observability ports by default (local access via a `127.0.0.1` override file); every image pinned to an exact tag. DEP §5.3 updated. | — |
| D-53 | Configuration: `Application.Environment` duplicates `ASPNETCORE_ENVIRONMENT`; no demo-quota or migration-identity settings. **AI token limits decided 2026-12-27:** `AiProvider` owns them, CFG §9 and §10 updated. | Fix the rest in CONFIGURATION as each area is built. |
| D-54 | `.env.example` lists `POSTGRES_PASSWORD` (CFG §20.1) but Compose maps `DATABASE_CONNECTION_STRING` (CFG §20.2); DEP §5.3 builds the string inline. | Phase 0 Compose. |
| D-55 | Terraform directory unspecified in DEP/CFG/CICD (ARCH §5 says `deploy/terraform`); CICD §4.3 ephemeral staging vs §26 "no destructive Terraform"; Terraform/app pipeline split open (CICD §25 Q6). | Phase 8. |
| D-56 | **Decided 2026-12-20:** real workflows pin actions by full commit SHA with a version comment; doc tags are illustrative. CICD §7.1 updated. | — |
| D-57 | **Decided 2026-12-20:** no identifiers in metric labels, ever (OBS rule). AI §15 updated. | — |
| D-58 | **Decided 2026-12-21:** no domain events in the MVP (DEV §8.4); HTTP request/response contracts live in Api, use cases return Application read models (e.g. `InvestigationDetails`), so domain objects never cross the API edge. ARCH §4 and DEV §4.1 updated. | — |
| D-59 | **Decided 2026-12-20:** modules are feature folders inside the layered projects, with namespace-level architecture tests; recorded in ADR 0001 (Phase 0). ARCH §5.1 updated. | — |
