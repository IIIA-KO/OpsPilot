# 0026. The connection test runs in the API

- **Status:** Accepted, 2026-12-25 (owner decision). Implemented in Phase 3
- **Related:** ADR 0002, 0011; API_SPECIFICATION.md §12.7; INTEGRATIONS_DESIGN.md §4.2

## Context

After entering an address and a token, a user wants to know at once whether they work. ADR 0002 says the API never calls telemetry providers, because slow investigations must not slow down HTTP requests.

## Decision

- `POST .../integrations/{id}/test` calls the provider inside the request and returns the result.
- The connection tests are the only provider calls the API makes. Since Phase 5.4 there is one for AI providers too: it asks the model for a tiny answer, sends no workspace data and lasts at most `AiLimits:ConnectionTestTimeoutSeconds` (30). Investigations stay in the Worker.
- The API therefore references the adapter projects and holds the credential key. It decrypts credentials only for this test.
- The test lasts at most `Integrations:ConnectionTestTimeoutSeconds` (10), counts against `RateLimiting:IntegrationTest`, and is open to Owners and Admins only.
- Prometheus is tested with a tiny query and Loki with a labels request. A ready endpoint would not do: it often answers without credentials.
- Success sets the status to `active`, failure to `error`. If the integration changed while the test ran, the result is returned but not stored. A failed query during an investigation does not change the status.

## Alternatives considered

- **A background job.** Keeps the API away from providers. Rejected: the user would have to poll for an answer that takes milliseconds.

## Consequences

- Both the API and the Worker need the key and a network route to the providers.
- Architecture tests allow only Api and Worker to reference the adapters.
