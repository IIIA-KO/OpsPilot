
# CONFIGURATION.md

## 1. Purpose

This document defines the configuration model for OpsPilot.

It describes:

- Application configuration.
- API and Worker configuration.
- Database settings.
- Authentication and authorization settings.
- AI provider settings.
- Observability integration settings.
- Background processing settings.
- Security and encryption settings.
- Logging and monitoring settings.
- Frontend configuration.
- Docker Compose configuration.
- AWS deployment configuration.
- Configuration validation and troubleshooting.

The goal is to provide one consistent reference for configuring OpsPilot across local development, self-hosted installations, CI, and the hosted AWS demo.

This document complements:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `DATA_MODEL.md`
- `AI_DESIGN.md`
- `INTEGRATIONS_DESIGN.md`
- `SECURITY.md`
- `API_SPECIFICATION.md`
- `DEPLOYMENT.md`
- `DEVELOPMENT_GUIDE.md`

Configuration names and examples in this document represent the proposed configuration contract. Exact implementation names may be adjusted during development, but changes must be reflected here.

---

## 2. Configuration Principles

### 2.1 Centralized configuration

All application settings should follow a consistent naming convention.

Avoid defining the same setting differently across API, Worker, Docker Compose, and AWS.

### 2.2 Environment-based configuration

The same application image should work across environments.

Environment-specific behavior should be controlled through configuration rather than separate builds.

### 2.3 Secure secret handling

Secrets must never be committed to source control or embedded in container images.

Sensitive configuration must be supplied through secure runtime mechanisms.

### 2.4 Strongly typed configuration

Backend configuration should use strongly typed options classes.

Configuration should be validated during application startup.

Invalid configuration should produce clear startup errors.

### 2.5 Explicit defaults

Non-sensitive settings should have documented defaults where practical.

Security-sensitive settings should fail closed rather than silently selecting insecure defaults.

### 2.6 No unnecessary configuration

Do not expose every internal implementation detail as a user-configurable option.

A setting should be configurable only when there is a meaningful operational or product requirement.

---

## 3. Configuration Sources

OpsPilot uses the standard ASP.NET Core configuration system.

Recommended configuration precedence, from lowest to highest:

1. Application defaults.
2. `appsettings.json`.
3. Environment-specific application settings.
4. Environment variables.
5. Command-line arguments, where explicitly supported.
6. Secure runtime configuration providers.

Sensitive configuration should be provided through environment variables, mounted secret files, or secret management services.

### 3.1 Local Development

Recommended sources:

- `appsettings.json`
- `appsettings.Development.json`
- User Secrets.
- `.env` files for Docker Compose.
- Local environment variables.

### 3.2 Self-hosted Deployment

Recommended sources:

- Environment variables.
- Docker secrets where supported.
- Mounted secret files.
- External secret managers.

The customer controls the configuration and secret storage.

### 3.3 AWS Hosted Demo

Recommended sources:

- ECS task environment variables for non-sensitive values.
- AWS Secrets Manager for sensitive values.
- AWS Systems Manager Parameter Store for suitable non-secret deployment parameters.
- Terraform variables for infrastructure configuration.

Do not store plaintext secrets in Terraform source files or committed variable files.

---

## 4. Naming Conventions

### 4.1 .NET Environment Variables

Use standard ASP.NET Core hierarchical configuration names.

The double underscore `__` represents a configuration hierarchy separator.

Example:

```text
ConnectionStrings__DefaultConnection
AiLimits__MaximumTimeoutSeconds
Security__AiEndpoints__AllowedHosts__0
DataProtection__KeysPath
```

### 4.2 Naming Rules

- Use PascalCase for .NET configuration property names.
- Use double underscores for environment variable hierarchy.
- Use descriptive names.
- Avoid abbreviations unless they are established technical terms.
- Keep API and Worker configuration consistent where they share the same responsibility.

### 4.3 Configuration Ownership

Each setting should have one logical owner.

Examples:

| Configuration area | Owner |
|---|---|
| HTTP server | API |
| Database | API and Worker |
| Authentication | API; the Worker's operator commands read the password length |
| AI limits and the AI endpoint allowlist | API (connection test) and Worker (analysis). Both need the same values |
| Integration limits, endpoint allowlist, credential encryption | API (connection test) and Worker (evidence collection). `migrate` and the operator commands do not need the key |
| Evidence limits and retention | Worker |
| Background job processing | Worker |
| Logging | API and Worker |
| Frontend API URL | Frontend build/runtime configuration |
| AWS infrastructure | Terraform |

A process should not load secrets it does not need.

---

## 5. Configuration Overview

The following sections define the proposed configuration structure.

```text
ConnectionStrings
Authentication
Application
AiLimits
Investigations
Evidence
Integrations
BackgroundJobs
Security
Logging
Telemetry
Cors
RateLimiting
```

Not every section must be used by every process.

The API and Worker should share common configuration conventions while loading only the settings relevant to their responsibilities.

---

## 6. Database Configuration

### 6.1 Connection String

Configuration key:

```text
ConnectionStrings:DefaultConnection
```

Environment variable:

```text
ConnectionStrings__DefaultConnection
```

Example:

```text
Host=localhost;Port=5432;Database=opspilot;
Username=opspilot_app;Password=CHANGE_ME;
Pooling=true;Maximum Pool Size=50;
```

The example is illustrative. Actual connection parameters must match the selected Npgsql version and deployment environment.

### 6.2 Recommended Settings

| Setting | Purpose |
|---|---|
| Host | PostgreSQL hostname |
| Port | PostgreSQL port |
| Database | Database name |
| Username | Database account |
| Password | Database password |
| Pooling | Connection pooling |
| Maximum Pool Size | Maximum pooled connections |
| Timeout | Connection timeout |
| Command Timeout | Command execution timeout |
| SSL Mode | Database TLS configuration |

### 6.3 Environment Considerations

**Local**

Use the PostgreSQL service hostname when connecting from containers.

Use `localhost` only when connecting from the host machine.

**Self-hosted**

Support both bundled PostgreSQL and an externally managed PostgreSQL instance.

**AWS**

Use the private RDS endpoint.

Require TLS for database connections.

### 6.4 Connection Pooling

Configure connection pool limits based on:

- API concurrency.
- Worker concurrency.
- Database connection limits.
- Number of application replicas.

The combined maximum connection usage must not exceed the database's available connection capacity.

### 6.5 Startup Validation

The application should validate:

- Connection string presence.
- Required connection parameters.
- Database connectivity during readiness checks.
- Migration availability during deployment.

Do not perform destructive database operations automatically during ordinary application startup.

---

## 7. Authentication Configuration

OpsPilot uses ASP.NET Core Identity with cookie authentication (`AUTHENTICATION_DESIGN.md`, D-40). Invalid values stop the host at startup with a message that names the setting.

### 7.1 Accounts and sessions

| Setting | Default | Description |
|---|---|---|
| `Authentication:RegistrationEnabled` | `false` | Whether anyone who can reach the API can create an account. Emails are not confirmed, so turning it on lets strangers find out which emails have accounts and register emails that are not theirs |
| `Authentication:Cookie:ExpireMinutes` | 60 | Session lifetime without activity, 1 to 1440 |
| `Authentication:Cookie:SlidingExpiration` | `true` | Whether activity extends the session |
| `Authentication:Cookie:AbsoluteExpirationHours` | 12 | Maximum session age, which activity never extends, 1 to 720 |
| `Authentication:Password:RequiredLength` | 12 | Minimum password length, 8 to 128. There are no composition rules |
| `Authentication:Lockout:MaxFailedAccessAttempts` | 5 | Wrong passwords before sign-in to the account is locked, wrong passwords that a known browser may send despite that lock, and wrong current passwords before a session ends during a password change, 1 to 100 |
| `Authentication:Lockout:LockoutMinutes` | 15 | How long a lock lasts, 1 to 1440 |
| `Authentication:Lockout:KnownDeviceDays` | 90 | How long after its last sign-in a browser may still ignore a lock, 1 to 365 (ADR 0038) |

The operator commands create accounts, so they read the password length too. In Compose, set it on `api` and on `migrate`, the service that runs the commands.

There is no setting for the cookie's `Secure`, `HttpOnly` or `SameSite` attributes, or for allowing plain HTTP. Only the Development environment relaxes them.

### 7.2 Data Protection keys

| Setting | Default | Description |
|---|---|---|
| `DataProtection:KeysPath` | none; `.keys` in the API project in Development | Directory for the keys that protect cookies. Outside Development it is required and must already exist, be writable and survive restarts |
| `DataProtection:Certificate:Path`, `:Password` | none | PKCS#12 file with an RSA certificate and its private key, and the file's password. New key files are encrypted with it |
| `DataProtection:PreviousCertificates:0:Path`, `:Password` | none | Earlier certificates, which can still decrypt key files written with them |

Losing the directory signs every user out. Anyone who can read it can forge antiforgery tokens and cookies, though a forged cookie still needs the key of a stored session. Restrict access to it and never commit it.

Without a certificate the key files are plain text, and ASP.NET Core logs a warning about it. With one, a copy of the directory alone is useless. Three things to know:

- Keep the certificate away from the keys directory and its backups, for example as a Docker secret.
- Key files written before the certificate was set stay plain text. To replace them, stop the API, delete the files and start it again; everyone has to sign in again.
- When you replace the certificate, move the old one to `PreviousCertificates` for at least 90 days, the life of a key, plus the maximum session age. Without it the old keys cannot be read and everyone is signed out.

A certificate that cannot be used stops startup. Its expiry date is not checked.

### 7.3 Reverse proxy

| Setting | Default | Description |
|---|---|---|
| `ReverseProxy:TrustedProxies` | empty | IP addresses whose `X-Forwarded-For` header and protocol header (`ReverseProxy:ProtocolHeader`) are used |
| `ReverseProxy:TrustedNetworks` | empty | The same, as CIDR ranges |
| `ReverseProxy:ProtocolHeader` | `X-Forwarded-Proto` | Header that says whether the visitor used HTTPS. The only other value is `CloudFront-Forwarded-Proto`, for Amazon CloudFront, which removes the usual one. Use it only behind CloudFront: another proxy may pass on the value of a visitor |
| `ReverseProxy:ForwardLimit` | 1 | Number of proxies that add an address to `X-Forwarded-For`, 1 to 10. A load balancer that works on TCP adds none. Each of them must be in the lists above; reading stops at the first address that is not |

Nothing is trusted by default, not even loopback. List only the proxy: a trusted sender can claim any client address and claim that a request used HTTPS. `X-Forwarded-Host` is never used.

ASP.NET Core's own switch, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, trusts every sender, so the API refuses to start with it. An empty list entry, or a network that covers every address (`0.0.0.0/0`), also stops startup.

---

## 8. Application Configuration

### 8.1 Configuration Section

```text
Application
```

Proposed structure:

```json
{
  "Application": {
    "Name": "OpsPilot",
    "PublicBaseUrl": "http://localhost:8080",
    "Environment": "Development"
  }
}
```

### 8.2 Settings

| Setting | Type | Description |
|---|---|---|
| Name | String | Application name |
| PublicBaseUrl | URI | Externally visible application URL |
| Environment | String | Deployment environment |

The actual runtime environment should primarily use the standard ASP.NET Core environment variables.

Do not duplicate `ASPNETCORE_ENVIRONMENT` unless a specific application-level requirement exists.

`PublicBaseUrl` must be validated as an absolute URI.

---

## 9. AI Provider Configuration

### 9.1 Who configures what

Each workspace adds its own AI providers with their keys in OpsPilot, like an integration (D-75, D-77; `API_SPECIFICATION.md` §15.6). The operator sets only what every workspace has to respect: the highest limits here, and the private addresses that may receive evidence (`Security:AiEndpoints`, §14.2).

```text
AiLimits
```

```json
{
  "AiLimits": {
    "MaximumTimeoutSeconds": 300,
    "MaximumInputTokens": 200000,
    "MaximumOutputTokens": 32000,
    "MaximumConcurrentRequests": 3,
    "MaximumResponseBytes": 2097152,
    "MaximumProvidersPerWorkspace": 10,
    "MaximumAnalysesPerInvestigation": 10,
    "ConnectionTestTimeoutSeconds": 30
  }
}
```

The API and the Worker both read this section and need the same values.

### 9.2 Limits of the operator

| Setting | Default | Allowed | Description |
|---|---|---|---|
| MaximumTimeoutSeconds | 300 | 1 to 3600 | Highest timeout of a provider for one call. `BackgroundJobs:AnalysisTimeLimitSeconds` must be at least twice as long, because an answer can need one correction |
| MaximumInputTokens | 200000 | 12000 to 1000000 | Highest input limit of a provider |
| MaximumOutputTokens | 32000 | 1000 to 200000 | Highest output limit of a provider |
| MaximumConcurrentRequests | 3 | 1 to 100 | Analyses that one Worker runs at the same time. Another one waits for as long as its time limit still leaves room for two calls, and then tries again later. The API has the same number of slots of its own for connection tests, and one test per workspace at a time |
| MaximumResponseBytes | 2097152 | 65536 to 104857600 | A larger answer is rejected |
| MaximumProvidersPerWorkspace | 10 | 1 to 100 | A soft limit: requests at the same moment can exceed it slightly |
| MaximumAnalysesPerInvestigation | 10 | 1 to 100 | The first analysis and every further run, also failed ones |
| ConnectionTestTimeoutSeconds | 30 | 1 to 120 | Longest connection test |

If the operator lowers a limit later, providers with a higher value use the new limit.

### 9.3 Settings of a provider

An Owner or Admin sets these in the workspace:

| Setting | Default | Description |
|---|---|---|
| Provider | | `openai-compatible` (OpenAI, Google Gemini, Ollama, vLLM and similar) or `anthropic` (Claude) |
| Model | | The name that the provider uses |
| Base URL | Anthropic: its public address | For `openai-compatible` including a version path such as `/v1`. `http` only for an address that `Security:AiEndpoints` names |
| API key | none | Required for `anthropic`; local servers may not need one |
| Timeout | 240 s | Longest time for one call |
| Input tokens | 32000 | Budget for instructions, schema and evidence, at least 12000. OpsPilot counts two characters as one token, which is on the safe side. `Evidence:MaximumContextCharacters` also applies |
| Output tokens | Anthropic: 32000, others: 16000 | At least 1000. Includes the thinking of models that think first, such as Claude. `Analysis.Truncated` means that this limit was too low |

A local model server often has a small context by default and cuts the input without an error. Set its context to at least the input plus the output tokens; for Ollama this is `OLLAMA_CONTEXT_LENGTH`.

OpsPilot never falls back to another provider: evidence goes only to the one that was chosen, and only with the workspace's consent to it. Models differ in how reliably they keep to the answer format, so `AI_EVALUATION.md` lists the ones that were tested.

### 9.4 Security Requirements

- API keys are encrypted with `Security:CredentialEncryption` and never logged or returned. Without an encryption key OpsPilot refuses to save one.
- Provider addresses pass the SSRF checks when they are saved and again on every connection (`SECURITY.md` §9.0).
- TLS certificate validation stays enabled.
- Requests have bounded timeouts, sizes and attempts.

### 9.5 AI Usage Limits

`AiLimits` and the provider own the token limits (D-53, D-77). An analysis makes at most two calls to the model per attempt: the analysis and one correction. `BackgroundJobs:AnalysisMaximumAttempts` limits the attempts.

### 9.6 Missing Provider Configuration

Without a default provider the evidence is collected and kept. The investigation then fails with `Analysis.NotConfigured`, and a retry after the setup analyzes the kept evidence.

`AiProvider`, the section of earlier versions, is no longer used. The Worker does not start while it has a value, because ignoring it would silently stop the analysis. Remove it, then add the provider in the workspace.

---

## 10. Investigation Configuration

### 10.1 Configuration Section

```text
Investigations
```

Proposed structure:

```json
{
  "Investigations": {
    "DefaultTimeRangeMinutes": 30,
    "MaximumTimeRangeHours": 24,
    "MaximumInvestigationDurationMinutes": 10
  }
}
```

### 10.2 Settings

| Setting | Type | Purpose |
|---|---|---|
| DefaultTimeRangeMinutes | Integer | Default investigation time range |
| MaximumTimeRangeHours | Integer | Maximum allowed time range, at most `Integrations:MaximumQueryRangeHours` |
| MaximumInvestigationDurationMinutes | Integer | Investigation execution limit |
| DefaultPageSize | Integer | Page size when a list request gives none (Phase 1 default 20) |
| MaximumPageSize | Integer | Largest accepted `pageSize` (Phase 1 default 100) |
| MaximumPage | Integer | Largest accepted `page` (Phase 1 default 10000); bounds the list offset |
| MaximumSearchLength | Integer | Longest accepted `search` term (Phase 1 default 200) |

### 10.3 Validation

Validate:

- Positive time ranges.
- Maximum range not smaller than default range.
- Positive concurrency limits.
- Positive execution duration.
- Positive token budgets.
- Bounded AI request counts.

The exact limits may vary by deployment profile.

### 10.4 Deployment Profiles

Recommended conceptual profiles:

| Profile | Purpose |
|---|---|
| Development | Flexible local testing |
| Demo | Strict resource and usage limits |
| Self-hosted | Customer-configured limits |

Profiles should be implemented through configuration values rather than separate code paths.

---

## 11. Evidence Collection Configuration

### 11.1 Configuration Section

```text
Evidence
```

Structure:

```json
{
  "Evidence": {
    "MaximumEvidenceItems": 200,
    "MaximumLogEntries": 100,
    "MaximumEvidencePayloadBytes": 1048576,
    "MaximumSingleEvidenceItemBytes": 32768,
    "MaximumContextCharacters": 50000,
    "MaximumConcurrentSources": 3,
    "MaximumRedactionSecondsPerQuery": 10
  }
}
```

### 11.2 Settings

| Setting | Type | Description |
|---|---|---|
| MaximumEvidenceItems | Integer | Maximum evidence items per investigation, at most 10,000 and at least 30 more than `MaximumLogEntries` |
| MaximumLogEntries | Integer | Maximum log entries per investigation, at least 10 |
| MaximumEvidencePayloadBytes | Integer | Maximum total evidence payload, at most 100 MiB and at least 30 times `MaximumSingleEvidenceItemBytes` |
| MaximumSingleEvidenceItemBytes | Integer | Maximum size of one evidence item, at least 1,024 |
| MaximumContextCharacters | Integer | Maximum text context before AI preparation, 40,000 to 1,000,000 |
| MaximumConcurrentSources | Integer | Integrations that one investigation queries at the same time |
| MaximumRedactionSecondsPerQuery | Integer | Longest time spent on removing secrets from one answer, 1 to 60. The rest of the answer is left out and reported as incomplete |

The Worker reads this section and refuses to start with values outside these ranges. Keep `BackgroundJobs:MaximumConcurrentJobs` × `MaximumConcurrentSources` at or below `Integrations:MaximumConcurrentRequests` (3 × 3 and 10 by default); otherwise investigations wait for each other.

Actual limits should be validated through integration and performance testing.

### 11.3 Enforcement

Limits must be enforced during collection and normalization.

Do not collect unlimited provider responses and only truncate them before sending data to the AI provider.

The application should:

1. Validate query limits.
2. Request bounded provider responses.
3. Enforce response size limits.
4. Normalize data.
5. Apply redaction.
6. Enforce final context budgets.

### 11.4 Evidence Requests of the AI

Section `EvidenceRequests`, read by the Worker (ADR 0039). It applies only to workspaces that have switched evidence requests on. The Worker refuses to start with values outside these ranges.

| Setting | Default | Range | Description |
|---|---:|---|---|
| MaximumRounds | 2 | 0 to 5 | How often the AI may ask per investigation. Every round is one more call to the provider. 0 switches the feature off for all workspaces |
| MaximumRequests | 6 | 1 to 30 | Accepted requests per investigation |
| MaximumRequestsPerRound | 3 | 1 to 10 | Accepted requests per round |
| MaximumLookbackMinutes | 60 | 0 to 1440 | How far before the incident a request may start |
| MaximumItemsPerRequest | 50 | 1 to 500 | Shared by the integrations that are asked, at least one item each |
| MaximumBytesPerRequest | 262144 | 32768 to 10485760 | Shared in the same way |
| CollectionTimeLimitSeconds | 60 | 1 to 600 | For all requests of one round together |

- **On top of §11.2.** Requested evidence does not count towards `MaximumEvidenceItems` and `MaximumEvidencePayloadBytes`. With the defaults an investigation can store 300 more items and 1.5 MiB more.

- **Time.** A round starts only when at least 30 seconds are left for its call: `AnalysisTimeLimitSeconds` − 2 × the timeout of the provider − `CollectionTimeLimitSeconds`. With 720 seconds for the job, a timeout of 240 leaves 180 seconds, 300 leaves 60, and 330 or more leaves no time, so the AI is never asked. The Worker then logs a warning. Raise `BackgroundJobs:AnalysisTimeLimitSeconds` for slow models.

Compose passes on the first four settings from `.env`.

---

## 12. Integration Configuration

### 12.1 Configuration Section

```text
Integrations
```

The configuration section contains global integration execution limits.

Individual integration endpoint and credential configurations belong to workspace-scoped persisted records.

Example:

```json
{
  "Integrations": {
    "DefaultTimeoutSeconds": 30,
    "MaximumTimeoutSeconds": 120,
    "ConnectionTestTimeoutSeconds": 10,
    "MaximumConcurrentRequests": 10,
    "MaximumResponseBytes": 5242880,
    "MaximumPerWorkspace": 50,
    "MaximumQueryRangeHours": 24,
    "MaximumSeries": 200,
    "MaximumSamplesPerSeries": 1000,
    "MaximumLogEntries": 500
  }
}
```

### 12.2 Global Settings

| Setting | Type | Description |
|---|---|---|
| DefaultTimeoutSeconds | Integer | Default provider request timeout |
| MaximumTimeoutSeconds | Integer | Maximum allowed provider timeout |
| ConnectionTestTimeoutSeconds | Integer | Longest connection test, even when the integration allows more |
| MaximumConcurrentRequests | Integer | Provider requests at the same time, per process and shared by all workspaces |
| MaximumResponseBytes | Integer | Maximum provider response size |
| MaximumPerWorkspace | Integer | Integrations per workspace. Simultaneous requests can exceed it slightly |
| MaximumQueryRangeHours | Integer | Longest time range of one query. Set the same value for the API and the Worker |
| MaximumSeries | Integer | Series per metric result; more are cut and marked |
| MaximumSamplesPerSeries | Integer | Samples per series |
| MaximumLogEntries | Integer | Entries per log result; more are cut and marked |

Invalid values fail startup. Redirects are never followed, so there is no setting for them (D-23).

### 12.3 Provider-Specific Settings

Prometheus and Loki may require provider-specific query behavior.

Examples:

**Prometheus**

- Query timeout.
- Maximum query range.
- Maximum returned series.
- Maximum response size.

**Loki**

- Query timeout.
- Maximum query range.
- Maximum returned log entries.
- Maximum response size.

Provider-specific settings should be introduced only when necessary.

Do not create a large generic integration configuration schema before implementing the actual adapters.

### 12.4 Workspace Integration Records

Each integration record should contain:

- Provider type.
- Display name.
- Endpoint.
- Authentication method.
- Encrypted credential material.
- Enabled state.
- Created and updated timestamps.

Credentials must be encrypted at rest according to `SECURITY.md` and `DATA_MODEL.md`.

The database must not contain plaintext integration credentials.

### 12.5 Endpoint Validation

All integration endpoints must be validated before network requests.

Configuration must not disable:

- SSRF protection.
- Private network restrictions.
- TLS validation.
- Response size limits.
- Request timeouts.

Any exceptions to endpoint restrictions must be explicit, documented, and restricted to trusted deployment administrators.

---

## 13. Background Job Configuration

### 13.1 Configuration Section

```text
BackgroundJobs
```

Proposed structure:

```json
{
  "BackgroundJobs": {
    "PollingIntervalMilliseconds": 1000,
    "MaximumConcurrentJobs": 3,
    "MaximumConcurrentJobsPerWorkspace": 2,
    "LeaseDurationSeconds": 120,
    "HeartbeatIntervalSeconds": 10,
    "MaximumAttempts": 3,
    "InitialRetryDelaySeconds": 5,
    "MaximumRetryDelaySeconds": 300,
    "ExecutionTimeLimitSeconds": 600,
    "AnalysisMaximumAttempts": 3,
    "AnalysisTimeLimitSeconds": 720
  }
}
```

### 13.2 Settings

| Setting | Type | Description |
|---|---|---|
| PollingIntervalMilliseconds | Integer | Delay between job polling attempts |
| MaximumConcurrentJobs | Integer | Maximum active jobs per Worker |
| MaximumConcurrentJobsPerWorkspace | Integer | Maximum active jobs of one workspace over all Workers. Keep it below the total number of jobs, so that one workspace with slow sources cannot make the others wait. An installation with one workspace can raise it. Two Workers that claim at the same moment can exceed it by one |
| LeaseDurationSeconds | Integer | Job ownership lease duration |
| HeartbeatIntervalSeconds | Integer | Lease renewal interval; also how often a running job notices a cancellation request |
| MaximumAttempts | Integer | Maximum job execution attempts. The API reads it when it queues a job and stores it on that job; changing it on the Worker has no effect |
| InitialRetryDelaySeconds | Integer | Initial retry delay |
| MaximumRetryDelaySeconds | Integer | Maximum retry delay |
| ExecutionTimeLimitSeconds | Integer | Longest time one attempt may run before it is stopped and retried |
| AnalysisMaximumAttempts | Integer | Like `MaximumAttempts`, for the analysis job. The Worker reads it when it queues the analysis |
| AnalysisTimeLimitSeconds | Integer | Like `ExecutionTimeLimitSeconds`, for the analysis job |

### 13.3 Validation

Validate:

- Positive polling interval.
- Positive concurrency.
- Lease duration greater than heartbeat interval.
- Positive attempt count.
- Non-negative retry delays.
- Maximum retry delay not smaller than initial delay.
- Positive execution time limit.
- Every time setting at most one day.

Shutdown timings are fixed in code, because they must fit the 30-second Compose `stop_grace_period`: running jobs get 15 seconds to finish, then they are released to the queue.

### 13.4 Retention

| Setting | Default | Description |
|---|---|---|
| `Retention:FinishedJobsDays` | 30 | Days after which the Worker deletes completed, failed and cancelled jobs, 1 to 3650. The investigations stay |
| `Retention:EvidenceDays` | 90 | Days after an investigation finished when the Worker deletes its evidence and the record of what was sent to the AI provider, 1 to 3650. The investigation stays |
| `Retention:AuditEventsDays` | 365 | Days after which the Worker deletes audit events, 1 to 3650 |

There is no value that keeps them forever. Export audit events that you must keep longer.

### 13.5 Operational Considerations

The Worker must not claim more jobs than it can process.

Lease renewal must happen before lease expiration.

Job processing must support cancellation and graceful shutdown.

The database-backed queue must remain the source of truth for job state.

---

## 14. Security Configuration

### 14.1 Configuration Section

```text
Security
```

Proposed structure:

```json
{
  "Security": {
    "CredentialEncryption": {
      "KeyVersion": "1",
      "PreviousKeys": {}
    },
    "IntegrationEndpoints": {
      "AllowedNetworks": ["10.20.0.0/16"],
      "AllowedHosts": ["prometheus"]
    },
    "AiEndpoints": {
      "AllowedNetworks": [],
      "AllowedHosts": ["host.docker.internal"]
    }
  }
}
```

### 14.2 Settings

| Setting | Type | Description |
|---|---|---|
| CredentialEncryption:Key | Secret | 32 random bytes in base64 (`openssl rand -base64 32`). Without it the API starts but refuses to store credentials |
| CredentialEncryption:KeyVersion | String | Name of the current key, stored with each credential. Letters and digits, default `1` |
| CredentialEncryption:PreviousKeys | Map | Older keys by version, only for reading |
| EnableSensitiveDataRedaction | Boolean | Not implemented: redaction is always on and cannot be disabled (D-20) |
| Redaction:AdditionalPatterns | String array | Operator regular expressions added to the built-in `SensitiveDataRedactor` rules; a named group `secret` masks only that group. Invalid patterns fail startup |
| IntegrationEndpoints:AllowedNetworks | String array | Private networks (CIDR) that integrations may use |
| IntegrationEndpoints:AllowedHosts | String array | Host names that may have a private address |
| AiEndpoints:AllowedNetworks, AiEndpoints:AllowedHosts | String array | The same for the AI provider. Separate, because evidence is sent there (ADR 0019) |

### 14.3 Credential Encryption

Credential encryption must use a supported authenticated encryption mechanism.

Key material must:

- Be securely generated.
- Be provided outside the database.
- Be stable across restarts.
- Be accessible only to authorized application processes.
- Support controlled rotation.
- Never appear in logs or API responses.

The algorithm and the way to change a key are in ADR 0030. The API also reads settings from files in `/run/secrets`: the file `Security__CredentialEncryption__Key` holds the key.

### 14.4 Private Endpoint Access

Private integration endpoint access should be denied by default.

Enabling private endpoints can expose the application to SSRF and internal network access risks.

If private endpoints are supported in a self-hosted deployment, the configuration must not bypass other endpoint validation controls.

Private ranges are allowed only through one global, operator-controlled allowlist of CIDR ranges or hostnames in deployment configuration (`SECURITY.md` §9.0, D-23). The hosted demo uses the same mechanism, listing only its own internal telemetry hostnames (D-24). There is no mode switch that skips validation. The keys are `Security:IntegrationEndpoints:AllowedNetworks` and `AllowedHosts`; both are empty by default. Loopback, link-local and metadata addresses stay blocked even when listed (ADR 0023).

### 14.5 Fail-Closed Behavior

Security-sensitive settings must use safe defaults.

Examples:

- TLS validation enabled.
- Sensitive data redaction enabled.
- Redirects disabled unless explicitly required.
- Authentication enabled for non-demo deployments.
- Secrets required where cryptographic operations depend on them.

---

## 15. Logging Configuration

### 15.1 Configuration Section

```text
Logging
```

Example:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning",
      "Microsoft.EntityFrameworkCore": "Warning"
    }
  }
}
```

### 15.2 Logging Requirements

- Use structured logging.
- Include correlation identifiers.
- Avoid logging credentials.
- Avoid logging raw AI requests containing sensitive data.
- Avoid excessive debug logging in hosted environments.
- Keep log retention bounded.

### 15.3 Environment Defaults

| Environment | Default level |
|---|---|
| Development | Debug or Information |
| CI | Information |
| Hosted Demo | Information |
| Self-hosted | Information |

Debug logging should not be enabled by default in production-like environments.

---

## 16. Telemetry Configuration

### 16.1 Configuration Section

```text
Telemetry
```

This section describes OpsPilot's own application telemetry, not customer telemetry collected during investigations.

Example:

```json
{
  "Telemetry": {
    "EnableOpenTelemetry": false,
    "ServiceName": "OpsPilot",
    "OtlpEndpoint": ""
  }
}
```

### 16.2 Settings

| Setting | Type | Description |
|---|---|---|
| EnableOpenTelemetry | Boolean | Enables application instrumentation export |
| ServiceName | String | Application telemetry service name |
| OtlpEndpoint | URI | Optional OTLP collector endpoint |

This configuration is optional for the MVP.

Do not confuse application observability with the customer observability integrations used by investigation workflows.

### 16.3 Data Protection

Application telemetry must not expose:

- Customer credentials.
- Raw authorization headers.
- Sensitive log contents.
- AI provider API keys.
- Encryption keys.

---

## 17. CORS Configuration

Not implemented, because the API serves the site from the same address (ADR 0041). The hosted demo does the same (ADR 0047), so this section applies to nothing at present.

### 17.1 Configuration Section

```text
Cors
```

Example:

```json
{
  "Cors": {
    "AllowedOrigins": [
      "http://localhost:5173"
    ]
  }
}
```

### 17.2 Requirements

- Use explicit origin allowlists.
- Avoid wildcard origins in authenticated deployments.
- Do not combine wildcard origins with credentials.
- Configure hosted frontend origins explicitly.
- Keep development origins out of production configuration.

CORS is not an authorization mechanism.

The API must independently enforce authentication and workspace authorization.

---

## 18. Rate Limiting Configuration

### 18.1 Configuration Section

```text
RateLimiting
```

Example:

```json
{
  "RateLimiting": {
    "PermitLimit": 100,
    "WindowSeconds": 60,
    "QueueLimit": 0
  }
}
```

### 18.2 Requirements

Rate limits should be applied to public API operations.

Different policies may be needed for:

- Authentication.
- Investigation creation.
- Investigation execution.
- Integration connection tests.
- General API reads.

The hosted demo should use stricter limits than unrestricted self-hosted installations.

Rate limiting must not rely exclusively on IP addresses when a more appropriate authenticated user or workspace identity is available.

`RateLimiting:Authentication` (default 10 requests per 60 seconds) limits login, registration and first setup per client address, and password change per user. `RateLimiting:SetupStatus` (default 60) limits asking per address whether the first setup is open.

Implemented from Phase 1: `RateLimiting:InvestigationCreation` (`PermitLimit`, `WindowSeconds`, `QueueLimit`), a fixed window per authenticated user. Rejections return `429` Problem Details (`General.RateLimitExceeded`) with `Retry-After`. Invalid values fail startup.

`RateLimiting:InvestigationCancellation` (default 30 requests per 60 seconds) limits cancelling per user. It is separate from creation, so that a user who has used up the creation limit can still cancel.

`RateLimiting:IntegrationManagement` (default 30 requests per 60 seconds) limits integration changes per user, and `RateLimiting:IntegrationTest` (default 10 per 60 seconds) limits connection tests.

`RateLimiting:WorkspaceManagement` (default 30 requests per 60 seconds) limits changes of people, invitations and the workspace per user. `RateLimiting:Invitation` (default 20) limits looking up and accepting invitation codes per address; creating an account with one counts towards `RateLimiting:Authentication`.

`RateLimiting:AISettings` (default 10 requests per 60 seconds) limits changes of the workspace's AI setting per user. `RateLimiting:AIProviderManagement` (30) limits changes of its AI providers, `RateLimiting:AIProviderTest` (10) their connection tests, and `RateLimiting:AnalysisRun` (10) new analyses of an investigation and the choice of its main result. `RateLimiting:RcaDocument` (30) limits creating, saving and approving RCA documents.

---

### 18.3 Demo mode

`Demo:Enabled` turns an installation into the public demo (ADR 0044). Never set it where real data is: the API then refuses changes, and the Worker of a live demo deletes old investigations of the demo workspace. Use `docker-compose.demo.yml` for a recorded demo or `docker-compose.demo-live.yml` for a live one. Each has its own database. Started from the folder of a normal installation it reads the same `.env` and the same encryption key file, so put a public demo in a folder of its own. The API and the Worker need the same values.

| Key | Default | Meaning |
|---|---|---|
| `Demo:Enabled` | `false` | Demo mode. |
| `Demo:Mode` | `Recorded` | `Recorded` shows recorded investigations and calls no AI, Prometheus, Loki or sample shop. `Live` plays the incidents and investigates them. The settings below, except the two addresses that `prepare-demo` stores, have an effect only in `Live`. |
| `Demo:IncidentServiceUrl` | `http://demo-telemetry:8080` | The sample shop that plays the incidents. |
| `Demo:PrometheusUrl`, `Demo:LokiUrl` | `http://prometheus:9090`, `http://loki:3100` | The addresses that `prepare-demo` stores as integrations. In `Live` both hosts must be in `AllowedHosts`. A later change does not update integrations that exist. |
| `Demo:MaximumInvestigationsPerDay` | `10` | New investigations in 24 hours, for all visitors together. 1 to 1000. |
| `Demo:KeepInvestigationsHours` | `24` | Age at which a finished investigation is deleted. 1 to 24, because the link between an incident and its investigation lives 24 hours. |
| `Demo:RequestTimeoutSeconds` | `5` | Longest wait for the sample shop. 1 to 60. |

The Worker of a recorded demo runs no jobs. It keeps the evidence of the recordings: `Retention:EvidenceDays` does not delete it.

Start-up fails in demo mode when registration is on, when `Security:IntegrationEndpoints:AllowedNetworks` has a value, or when `AllowedHosts` names another host than those of the two URLs.

`RateLimiting:Demo` (default 10 requests per 60 seconds) limits starting and investigating incidents, `RateLimiting:DemoState` (120) reading the state. In demo mode `RateLimiting:DemoRequests` (600) limits all requests under `/api` together, before anything else happens. All three count per client address, because all visitors share one account. Behind a proxy, set `ReverseProxy:TrustedProxies` or `ReverseProxy:TrustedNetworks`: without them all visitors have the address of the proxy and share one limit.

The daily number counts investigations, not calls to the AI. With the values of `docker-compose.demo-live.yml` one investigation makes at most four: two attempts, each with one answer and one correction. That is at most 40 calls a day, so also set a spending limit at the provider. Evidence requests of the AI are off, and the site of a demo cannot turn them on.

The sample shop has its own settings: `Incidents:DurationSeconds` (300), `Incidents:ReadySeconds` (180), `Incidents:LeadSeconds` (180) and `Incidents:QuietSeconds` (480).

---

## 19. Frontend Configuration

### 19.1 Build-Time Configuration

The React application requires a backend API base URL.

Example:

```text
VITE_API_BASE_URL=/api/v1
```

Only public configuration may use the `VITE_` prefix.

Vite exposes prefixed variables to browser code.

Never place secrets in frontend environment variables.

### 19.2 Runtime Configuration

For self-hosted deployments, consider serving a small public runtime configuration object.

This allows the same frontend image to be reused across environments without rebuilding it for every API URL.

Example:

```json
{
  "apiBaseUrl": "/api/v1"
}
```

The runtime configuration must contain only public values.

### 19.3 Frontend Configuration Rules

- Never include AI provider credentials.
- Never include integration credentials.
- Never include encryption keys.
- Never include database credentials.
- Never expose internal service URLs unnecessarily.

---

## 20. Docker Compose Configuration

### 20.1 Environment File

A local `.env.example` should document the required variables.

Example:

```dotenv
POSTGRES_PASSWORD=CHANGE_ME       # role opspilot: owns the database, used by migrate
POSTGRES_APP_PASSWORD=CHANGE_ME   # role opspilot_app: used by the API and the Worker
```

The actual `.env` file must be excluded from source control.

### 20.2 Configuration Mapping

Docker Compose environment variables should map directly to the ASP.NET Core configuration hierarchy.

Example:

```yaml
environment:
  ConnectionStrings__DefaultConnection: ${DATABASE_CONNECTION_STRING}
  AiLimits__MaximumTimeoutSeconds: ${AI_MAXIMUM_TIMEOUT_SECONDS}
```

The credential encryption key is a file, not a variable: `secrets/credential_encryption_key`, mounted as a Docker secret (ADR 0030).

Avoid maintaining duplicate configuration values when one environment variable can be reused.

### 20.3 Required Configuration

The deployment must provide all settings required for secure startup.

A missing encryption key must not cause the application to silently use an insecure fallback.

Development-only defaults must be clearly separated from production configuration.

---

## 21. AWS Configuration

### 21.1 Non-sensitive Configuration

Use ECS task environment variables for non-sensitive values.

Examples:

```text
ASPNETCORE_ENVIRONMENT
Application__PublicBaseUrl
AiLimits__MaximumTimeoutSeconds
BackgroundJobs__MaximumConcurrentJobs
Evidence__MaximumEvidenceItems
```

### 21.2 Sensitive Configuration

Use AWS Secrets Manager for:

- Database credentials.
- Authentication signing keys.
- The key that encrypts integration credentials and AI provider keys.

### 21.3 IAM Permissions

API and Worker tasks should receive only the permissions they need.

For example:

**API**

- Read required application secrets.
- Connect to PostgreSQL.
- Write application logs.

**Worker**

- Read AI and integration-related secrets.
- Connect to PostgreSQL.
- Write application logs.

The exact permissions depend on which secrets and operations each process requires.

### 21.4 Terraform Variables

Terraform should manage infrastructure configuration.

Examples:

```text
aws_region
environment_name
application_name
vpc_cidr
database_instance_class
ecs_api_cpu
ecs_api_memory
ecs_worker_cpu
ecs_worker_memory
```

Sensitive Terraform values must be handled carefully.

Prefer creating or referencing secrets through secure mechanisms rather than passing plaintext secret values through Terraform state.

---

## 22. Configuration Validation

### 22.1 Startup Validation

Use strongly typed options and startup validation.

Example:

```csharp
services
    .AddOptions<AILimits>()
    .Bind(configuration.GetSection(AILimits.SectionName))
    .Validate(
        options => options.IsValid,
        "AiLimits has a value that is out of range.")
    .ValidateOnStart();
```

Use dedicated validators when validation rules become more complex.

### 22.2 Validation Categories

**Required settings**

Missing values must prevent the relevant process from starting when the setting is essential.

**Optional settings**

Missing values should use documented defaults or disable the associated optional capability.

**Conditional settings**

Required only when a specific provider or feature is enabled.

Example:

An AI API key is required when the selected provider uses API key authentication.

### 22.3 Process-Specific Validation

API and Worker should validate only the configuration they require.

For example:

- API requires authentication and database settings.
- Worker requires database, AI, integration, and job processing settings.
- Frontend requires a public API URL.

Shared configuration sections may be reused, but each process should avoid loading unnecessary secrets.

### 22.4 Validation Errors

Configuration errors should identify:

- The missing or invalid setting.
- The expected format or constraint.
- The affected capability.

Never include actual secret values in validation errors.

---

## 23. Configuration Profiles

The following profiles provide a practical starting point.

### 23.1 Development

Characteristics:

- Local PostgreSQL.
- Local Prometheus and Loki.
- Synthetic telemetry.
- Debug logging.
- Local AI provider credentials.
- Relaxed resource limits for development.
- Sign-in over plain HTTP.

Development must still enforce basic security protections.

### 23.2 Hosted Demo

Characteristics:

- AWS RDS.
- AWS Secrets Manager.
- `Demo:Mode` `Recorded`: no AI usage and no new investigations.
- Synthetic telemetry only.
- Public API behind CloudFront and a private load balancer.
- Structured logging.
- Bounded resource usage.
- No customer integration credentials.

### 23.3 Self-hosted

Characteristics:

- Customer-managed PostgreSQL.
- Customer-managed secrets.
- Customer-selected AI provider.
- Customer-managed integrations.
- Configurable resource limits.
- Customer-controlled network access.
- No dependency on OpsPilot Cloud.

The same application code should support all three profiles.

---

## 24. Example Configuration File

The following example illustrates the overall structure.

It is not intended to contain production secrets.

```json
{
  "Application": {
    "Name": "OpsPilot",
    "PublicBaseUrl": "http://localhost:8080"
  },
  "Authentication": {
    "RegistrationEnabled": false,
    "Cookie": {
      "ExpireMinutes": 60,
      "SlidingExpiration": true,
      "AbsoluteExpirationHours": 12
    }
  },
  "AiLimits": {
    "MaximumTimeoutSeconds": 300,
    "MaximumInputTokens": 200000,
    "MaximumOutputTokens": 32000,
    "MaximumConcurrentRequests": 3
  },
  "Investigations": {
    "DefaultTimeRangeMinutes": 30,
    "MaximumTimeRangeHours": 24,
    "MaximumInvestigationDurationMinutes": 10
  },
  "Evidence": {
    "MaximumEvidenceItems": 200,
    "MaximumLogEntries": 100,
    "MaximumEvidencePayloadBytes": 1048576,
    "MaximumSingleEvidenceItemBytes": 32768,
    "MaximumContextCharacters": 50000,
    "MaximumConcurrentSources": 3,
    "MaximumRedactionSecondsPerQuery": 10
  },
  "Integrations": {
    "DefaultTimeoutSeconds": 30,
    "MaximumTimeoutSeconds": 120,
    "MaximumConcurrentRequests": 10,
    "MaximumResponseBytes": 5242880
  },
  "BackgroundJobs": {
    "PollingIntervalMilliseconds": 1000,
    "MaximumConcurrentJobs": 3,
    "MaximumConcurrentJobsPerWorkspace": 2,
    "LeaseDurationSeconds": 120,
    "HeartbeatIntervalSeconds": 10,
    "MaximumAttempts": 3,
    "InitialRetryDelaySeconds": 5,
    "MaximumRetryDelaySeconds": 300,
    "ExecutionTimeLimitSeconds": 600,
    "AnalysisMaximumAttempts": 3,
    "AnalysisTimeLimitSeconds": 720
  },
  "Security": {
    "IntegrationEndpoints": {
      "AllowedNetworks": [],
      "AllowedHosts": []
    }
  },
  "Telemetry": {
    "EnableOpenTelemetry": false,
    "ServiceName": "OpsPilot"
  },
  "Cors": {
    "AllowedOrigins": [
      "http://localhost:5173"
    ]
  },
  "RateLimiting": {
    "PermitLimit": 100,
    "WindowSeconds": 60,
    "QueueLimit": 0
  }
}
```

Connection strings and secrets are intentionally excluded.

---

## 25. Configuration Reference Checklist

Before releasing a deployment, verify:

### Database

- [ ] Connection string is configured.
- [ ] Credentials are secure.
- [ ] TLS is configured where required.
- [ ] Connection pool limits are appropriate.
- [ ] Database availability is monitored.

### Authentication

- [ ] The API is reachable over HTTPS only, and `ReverseProxy` lists the proxy and nothing else.
- [ ] `DataProtection:KeysPath` is on persistent storage with restricted access.
- [ ] `DataProtection:Certificate` is set and stored elsewhere, or plain-text key files are accepted.
- [ ] Registration is off, or on by intent.
- [ ] Session lifetimes fit the deployment.

### AI

- [ ] Provider is configured.
- [ ] Model is configured.
- [ ] API key is securely provided.
- [ ] Request timeout is bounded.
- [ ] Token limits are configured.
- [ ] Retry policy is bounded.

### Integrations

- [ ] Provider endpoints are validated.
- [ ] Credentials are encrypted.
- [ ] Request timeouts are configured.
- [ ] Response limits are configured.
- [ ] SSRF protections are enabled.

### Background Jobs

- [ ] Polling interval is configured.
- [ ] Concurrency is bounded.
- [ ] Lease duration is valid.
- [ ] Heartbeat interval is valid.
- [ ] Retry limits are configured.
- [ ] Retention periods meet your audit requirements.

### Deployment

- [ ] Environment is correctly identified.
- [ ] Public URL is configured.
- [ ] CORS origins are explicit.
- [ ] Logging level is appropriate.
- [ ] Resource limits are configured.
- [ ] Secrets are not present in source control.

---

## 26. Troubleshooting

### 26.1 Application Fails During Startup

Check:

- Required configuration values.
- Environment variable names.
- Database connection string.
- Encryption key availability.
- Authentication configuration.
- Strongly typed options validation errors.

Do not disable validation merely to make startup succeed.

### 26.2 Database Connection Fails

Check:

- Hostname resolution.
- Port.
- Credentials.
- Database name.
- Network security rules.
- TLS configuration.
- Database availability.
- Connection pool limits.

### 26.3 AI Provider Requests Fail

Check:

- Provider identifier.
- Model availability.
- API key validity.
- Account quota.
- Network access.
- Endpoint configuration.
- Request timeout.
- Provider response format.

Do not log the API key while debugging.

### 26.4 Integration Connection Fails

Check:

- Endpoint format.
- DNS resolution.
- Network access.
- Authentication configuration.
- Provider permissions.
- TLS certificate validity.
- SSRF validation result.
- Provider availability.

### 26.5 Worker Does Not Process Jobs

Check:

- Worker process status.
- Database connectivity.
- Job status.
- Job availability time.
- Lease ownership.
- Lease expiration.
- Maximum concurrency.
- Configuration validation errors.

---

## 27. Out of Scope

The initial configuration system does not require:

- A centralized remote configuration service.
- Dynamic configuration synchronization across clusters.
- A customer-facing configuration management portal.
- Complex feature flag infrastructure.
- Configuration changes without application restart for every setting.
- A managed OpsPilot secrets service.
- Enterprise configuration policy management.
- Automatic secret rotation across arbitrary external providers.

These capabilities may be introduced when justified by actual product requirements.

---

## 28. Guidance for AI Coding Agents

When implementing configuration:

1. Read this document before adding new settings.
2. Reuse existing configuration sections.
3. Use strongly typed options classes.
4. Validate required settings at startup.
5. Keep secrets out of committed configuration.
6. Never expose secrets through API responses or logs.
7. Keep API and Worker configuration responsibilities separate.
8. Use standard ASP.NET Core configuration conventions.
9. Add tests for configuration validation.
10. Update this document when introducing or changing settings.
11. Do not silently introduce insecure defaults.
12. Avoid adding configuration options that do not solve an actual requirement.
13. Ensure local, self-hosted, and AWS deployments use consistent names.
14. Never assume that a missing configuration value means an empty credential is acceptable.

Configuration changes must be reviewed for security, compatibility, and deployment impact.

---

## 29. Open Questions

The following decisions should be finalized during implementation:

1. Which authentication mechanism will be used for the initial MVP?
2. Which cryptographic key representation will be used for credential encryption?
3. Should self-hosted deployments support mounted secret files in addition to environment variables?
4. Decided (D-49): the hosted demo uses no AI provider.
5. Which settings should be configurable per workspace rather than globally?
6. Should integration-specific query limits be configurable by administrators?
7. Should application OpenTelemetry export be enabled by default in self-hosted deployments?
8. Which configuration values can safely change without restarting API or Worker processes?

Record decisions that materially affect the architecture as ADRs.

---

## 30. Official References

### ASP.NET Core Configuration

- Configuration in .NET: https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration
- Configuration providers: https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration-providers
- Options pattern: https://learn.microsoft.com/en-us/dotnet/core/extensions/options
- Options validation: https://learn.microsoft.com/en-us/dotnet/core/extensions/options-validation

### .NET Security

- ASP.NET Core security: https://learn.microsoft.com/en-us/aspnet/core/security/
- Data protection: https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/introduction

### Docker

- Docker Compose environment variables: https://docs.docker.com/compose/how-tos/environment-variables/
- Docker secrets: https://docs.docker.com/engine/swarm/secrets/

### AWS

- AWS Secrets Manager: https://docs.aws.amazon.com/secretsmanager/latest/userguide/intro.html
- AWS Systems Manager Parameter Store: https://docs.aws.amazon.com/systems-manager/latest/userguide/systems-manager-parameter-store.html
- ECS task definitions: https://docs.aws.amazon.com/AmazonECS/latest/developerguide/task_definitions.html
- IAM best practices: https://docs.aws.amazon.com/IAM/latest/UserGuide/best-practices.html

---

## 31. Document Maintenance

Update this document whenever:

- Configuration sections are introduced or removed.
- Environment variable names change.
- Defaults or validation rules change.
- Secret management changes.
- New deployment profiles are introduced.
- Authentication or encryption configuration changes.
- AI provider configuration changes.
- Integration execution limits change.

This document is the central configuration reference for OpsPilot.

All implemented configuration behavior should remain consistent with this specification.
