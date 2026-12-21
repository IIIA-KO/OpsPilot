---
paths:
  - "**/*.cs"
  - "**/*.csproj"
---

# Backend C# conventions

Source: `docs/DEVELOPMENT_GUIDE.md` §6–§8, §13, §15. Read the section for the area you touch; this file lists what is most often missed.

- Nullable reference types on; treat warnings as errors where the build config says so. No `!` suppression to silence a real null case.
- Classes `sealed` unless designed for inheritance. Private fields `_camelCase`. Constructor injection only; no service locator.
- Every async method that does I/O takes a `CancellationToken` and passes it down. No `.Result`, `.Wait()` or `async void` (except event handlers).
- Configuration: strongly typed options with `ValidateOnStart()` and a validator for non-trivial rules (CONFIGURATION §22). Keys follow `Section__Key` in environment variables.
- Logging: application code uses `ILogger<T>`; Serilog is the backend, exporting via OpenTelemetry (D-11). Use message templates and `{Placeholders}`. Never string interpolation in log calls. Never log credentials, tokens, auth headers, full prompts or raw telemetry (OBSERVABILITY_DESIGN §5.5).
- HTTP clients via `IHttpClientFactory` with explicit timeouts. No `new HttpClient()` per request.
- API: routes under `/api/v1`, explicit request/response DTOs (never entities), errors as Problem Details with `code` and `traceId` (API_SPECIFICATION §8). DTO placement (Application vs Api) is open: D-58.
- Use cases return results for expected failures; exceptions are for unexpected ones. Map errors at the API edge, never leak exception messages or provider errors to clients.
- Time comes from an injected clock (`TimeProvider`); store and compare in UTC (`DateTimeOffset`).
- Do not add a package without saying why; versions go in `Directory.Packages.props` once it exists.
