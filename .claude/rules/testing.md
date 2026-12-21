---
paths:
  - "tests/**"
  - "**/*.Tests/**"
  - "frontend/**/*.test.ts"
  - "frontend/**/*.test.tsx"
  - "frontend/**/tests/**"
  - "frontend/**/e2e/**"
---

# Testing

Source: `docs/TESTING.md`, `AI_AGENT_GUIDE.md` §13. Tool picks and commands in TESTING are representative; follow what the repository actually uses once it exists.

- xUnit; prefer handwritten fakes, use NSubstitute only when a fake would be worse. Builders and fixtures live in shared test utilities.
- Database tests use real PostgreSQL via Testcontainers. Never the EF in-memory provider.
- API tests use `WebApplicationFactory`; external HTTP (Prometheus, Loki, AI) is faked at the HTTP boundary (e.g. WireMock.Net), never called for real.
- AI: deterministic fake provider with failure modes (malformed JSON, unknown evidence IDs, refusal, timeout, rate limit, partial output). Include prompt-injection and unsupported-claim regression cases. No paid AI calls in default suites.
- Security regressions to cover when the feature exists: cross-workspace access, credential leakage in responses and logs, SSRF (private, loopback, metadata, DNS, redirects), payload and query limits, cancellation, job lease recovery and duplicate execution.
- No `Thread.Sleep`/fixed delays; use `TimeProvider` fakes and polling with timeouts.
- Do not create empty test projects (TESTING §6). CI groups tests by project, not traits (D-13): a test that needs Docker goes in an integration project (Infrastructure, Api), never in Domain/Application/Architecture tests. Architecture tests enforce ARCHITECTURE §6 from Phase 0 and are extended whenever a project is added (D-08 decided).
- Test observable behaviour. Never weaken an assertion or delete a failing test to get green; if the requirement changed, replace the test and say so.
- Coverage is diagnostic, not a target (TESTING §23).
- Report: commands run, passed, failed, not run (and why). Never report a result you did not observe.
