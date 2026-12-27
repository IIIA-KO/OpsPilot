# 0005. Telemetry adapters and how they query

- **Status:** Accepted, 2026-12-25. Implemented in Phase 3
- **Related:** ADR 0011, 0023; INTEGRATIONS_DESIGN.md §5–§8; also covers the planned ADRs 0020 (Prometheus queries), 0021 (Loki queries) and 0024 (normalized results)

## Context

OpsPilot reads metrics from Prometheus and logs from Loki. Their query languages differ, and their answers can be very large. The rest of the application must not depend on either product.

## Decision

- `OpsPilot.Integrations.Abstractions` holds `IMetricsProvider`, `ILogsProvider` and the result types: series with samples, and log entries. Each adapter is a project of its own and turns the provider's JSON into these types.
- `IntegrationProviderRegistry` finds an adapter by provider and capability. Asking for logs from Prometheus is an error, never an empty result.
- Adapters only read: Prometheus `query` and `query_range`, Loki `query_range` and `labels`.
- The caller asks for a signal, such as the error rate; the adapter builds the query from its own templates (since Phase 4, D-65). The AI never writes one (D-44).
- Every answer has a size limit in bytes and in items. The adapter asks the provider for one item more than allowed, so it can tell a full result from a cut one and set `IsTruncated`.
- Every failure becomes one of the errors in `ProviderErrors`. The provider's own text is never passed on: it can contain internal names or secrets.
- Adapters do not retry. The caller asks `ProviderErrors.IsTransient` and decides, so that retries never nest.

All requests go through one `IIntegrationHttpClient`, which owns the address check, limits and logging. It keeps a single `HttpClient` for the life of the process, renews its connections every two minutes, and does not use `IHttpClientFactory`: the factory logs every URL, and the URLs contain customer queries.

## Alternatives considered

- **One common query language for all providers.** Rejected: it would be weaker than both real ones.
- **Community client packages.** Rejected: only four endpoints are needed, and a package would bypass the address check and the size limit.

## Consequences

- A new provider is a new project plus one registration.
- An older Prometheus (before 3.x) can ignore the `limit` parameter; the adapter still cuts the result itself.
- Loki in multi-tenant mode needs an `X-Scope-OrgID` header, which is not supported yet.
