---
paths:
  - "**/*.cs"
  - "**/*.csproj"
  - "frontend/**"
  - "deploy/**"
  - ".github/**"
  - "**/Dockerfile*"
  - "**/*.Dockerfile"
  - "**/docker-compose*.yml"
  - "**/compose*.yml"
  - "**/appsettings*.json"
  - "**/.env*"
---

# Security and privacy (mandatory)

Source: `docs/SECURITY.md` (authoritative), `AUTHENTICATION_DESIGN.md`, `AI_AGENT_GUIDE.md` §8. If a requirement here seems to block the task, stop and report; never weaken it. Limit keys and defaults are owned by `CONFIGURATION.md` (D-22): read them from configuration, never hard-code numbers.

Authorization
- Enforce workspace authorization server-side on every endpoint and every job. Use permission policies, not role-name checks (AUTH §11.2).
- Prevent cross-workspace access through direct IDs and through related entities. Client-side checks are UX only.
- 403 vs 404 for cross-workspace access is open (D-35); use one helper so the choice is made in one place.

Credentials and secrets
- Never in source, images, logs, exceptions, prompts, evidence, job payloads, API responses or frontend code. APIs return only `authenticationConfigured: true/false` (SEC §8.3).
- Encrypt stored credentials with .NET `AesGcm` (no custom crypto), storing a key-version ID with each ciphertext; the master key comes from a Docker secret or AWS Secrets Manager, never PostgreSQL. Data Protection is for auth cookies only, key ring on a mounted volume (D-25). Decrypt only after authorization, on the execution path, and keep plaintext short-lived.
- Central redaction for logs (auth headers, API keys, bearer tokens, passwords, connection strings, sensitive query parameters) through the same `SensitiveDataRedactor` used for evidence (D-20). Never print secret values while debugging.

SSRF (any user-configurable URL)
- Validate scheme, port and host; reject embedded credentials. Resolve DNS and check every resolved address (IPv4 and IPv6) against loopback, private, link-local and cloud-metadata ranges; connect to the validated address.
- Do not follow redirects unless each hop is re-validated; never forward auth headers cross-origin. Never disable TLS validation.
- The full endpoint contract is SECURITY §9.0 (D-23): http/https only, redirects never followed, connect to the validated IP, loopback/link-local/metadata always blocked. Private ranges only via the operator's global allowlist in deployment config (demo: D-24), never a mode bypass and never widenable in-app.

Untrusted input
- Telemetry, provider responses and AI output are data, never instructions. Render them as text in the UI (no raw HTML).
- Parameterized SQL only.

Resource limits
- Every external call: timeout, `CancellationToken`, response-size cap (stream with a byte cap, never buffer unbounded bodies), concurrency cap. Rate-limit auth, investigation creation, integration config and AI endpoints.

Forbidden
- Shell, script, filesystem, database-write or HTTP actions triggered by AI output. Any write to Prometheus, Loki or customer systems. Autonomous remediation (D-16).

Phase rule: a control ships in the same phase as the feature that creates the risk (D-18). Request a `security-reviewer` pass for changes touching auth, credentials, endpoints, AI or job authorization.
