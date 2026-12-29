
# API_SPECIFICATION.md

## 1. Purpose

This document defines the HTTP API contract for OpsPilot.

It describes:

- API conventions.
- Resource models.
- Endpoint definitions.
- Request and response structures.
- Authentication and authorization requirements.
- Validation rules.
- Error handling.
- Pagination and filtering.
- Investigation lifecycle.
- Integration configuration.
- Evidence access.
- Background processing.
- API versioning.

The API is designed to support the OpsPilot React frontend and future external clients.

The API must remain independent of specific frontend implementation details.

## 2. API Design Principles

### 2.1 REST-oriented design

OpsPilot uses resource-oriented HTTP endpoints.

Resources are identified by stable IDs and manipulated through standard HTTP methods.

### 2.2 Explicit contracts

Every endpoint must define:

- HTTP method.
- URL.
- Authentication requirements.
- Authorization requirements.
- Request schema.
- Response schema.
- Possible error responses.
- Relevant validation rules.

### 2.3 Consistent behavior

Endpoints should follow consistent conventions for:

- Naming.
- Status codes.
- Pagination.
- Filtering.
- Error responses.
- Date and time representation.
- Resource identifiers.

### 2.4 No infrastructure leakage

API consumers must not receive internal infrastructure implementation details unless explicitly required.

For example, API responses should not expose:

- Database entities.
- EF Core implementation details.
- Raw provider SDK models.
- Internal job queue records.
- Credentials.
- Internal exception messages.

### 2.5 Workspace isolation

Every workspace-scoped operation must enforce authorization on the server.

Knowing a resource ID must never be sufficient to access it.

## 3. API Base URL

The initial API is hosted under:

```text
/api/v1
```

Example:

```text
https://opspilot.example.com/api/v1/investigations
```

The API should use HTTPS in hosted and production deployments.

Local development may use HTTP.

## 4. General Conventions

### 4.1 HTTP methods

| Method | Purpose |
|---|---|
| GET | Retrieve resources |
| POST | Create resources or initiate operations |
| PUT | Replace a resource representation |
| PATCH | Partially update a resource |
| DELETE | Remove a resource |

Use HTTP methods consistently.

Avoid creating action-oriented endpoints when a resource-oriented operation is more appropriate.

For example:

```text
POST /investigations
POST /investigations/{id}/cancel
```

The cancellation endpoint is an explicit lifecycle operation and is acceptable because cancellation is not a simple resource update.

### 4.2 Content type

Requests and responses use:

```http
Content-Type: application/json
```

Successful responses containing JSON should use:

```http
Accept: application/json
```

### 4.3 Date and time

All timestamps must use ISO 8601 UTC representation.

Example:

```text
2026-12-20T14:30:00Z
```

Clients must not assume that timestamps are in the user's local timezone.

### 4.4 Identifiers

Use opaque identifiers.

The initial implementation may use UUIDs.

Example:

```text
019b3f1e-8c22-7a41-9d50-6d3e2f1a8b90
```

The API must not expose sequential database identifiers when they could reveal internal record counts or facilitate enumeration.

### 4.5 Nullability

Distinguish between:

- Required properties.
- Optional properties.
- Nullable properties.
- Missing properties.

Use consistent JSON serialization settings.

Do not return empty strings as substitutes for missing values unless the contract explicitly requires them.

### 4.6 Naming

Use camelCase for JSON properties.

Example:

```json
{
  "investigationId": "019b3f1e-8c22-7a41-9d50-6d3e2f1a8b90",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

## 5. Authentication and Authorization

### 5.1 Authentication

All protected endpoints require an authenticated user.

The exact authentication mechanism is deployment-dependent and must be configured by the authentication implementation.

Possible mechanisms include:

- ASP.NET Core Identity.
- OpenID Connect.
- OAuth 2.0-based authentication.

The API contract must not depend on a particular identity provider.

### 5.2 Authorization

Protected resources are workspace-scoped.

The authenticated user must have appropriate access to the requested workspace and resource.

Authorization must be enforced server-side.

### 5.3 Workspace context

Workspace context is derived from the authenticated user's permissions and the requested resource.

An optional workspace identifier may be supplied in a request when an operation explicitly requires selecting a workspace.

The server must verify membership and permissions.

Never trust a workspace identifier supplied by the client without validation.

### 5.4 Demo authentication

The public demo may expose a restricted authentication flow.

Demo users must only access synthetic demo data.

Demo authentication must not provide administrative access to the hosted infrastructure.

## 6. Resource Overview

The API exposes the following primary resources:

| Resource | Purpose |
|---|---|
| Users | Current authenticated user |
| Workspaces | Workspace metadata and membership |
| Integrations | External observability and AI provider configuration |
| Investigations | Investigation lifecycle and metadata |
| Evidence | Collected telemetry references and content |
| Investigation Results | AI-generated analysis |
| Jobs | Background processing status |
| Health | Application health information |

The API should not expose internal database tables directly.

## 7. Common Response Models

### 7.1 User

```json
{
  "id": "user-123",
  "email": "engineer@example.com",
  "displayName": "Alex Engineer"
}
```

Only expose user information required by the client.

### 7.2 Workspace

```json
{
  "id": "workspace-123",
  "name": "Production",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

### 7.3 Integration summary

```json
{
  "id": "integration-123",
  "name": "Production Prometheus",
  "provider": "prometheus",
  "status": "active",
  "authenticationConfigured": true,
  "lastValidatedAt": "2026-12-20T14:35:00Z",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

Statuses (D-27): `pending` (not tested since the last change), `active` (the last test succeeded), `error` (the last test failed), `disabled`.

The integration summary must never contain credentials. It does not contain the base URL either, because every member can read the list.

### 7.4 Investigation status

Supported statuses:

| Status | Meaning |
|---|---|
| Pending | Created but not yet processed |
| Running | Processing is in progress |
| Completed | Processing completed successfully |
| Failed | Processing failed |
| Cancelled | Processing was cancelled |

The domain uses the seven states in `DATA_MODEL.md` §5.5; the API exposes them through this mapping (D-26):

| Domain status | API status |
|---|---|
| Draft, Queued | `pending` |
| CollectingEvidence, Analyzing | `running` |
| Completed | `completed` |
| Failed | `failed` |
| Cancelled | `cancelled` |

Status values are lowercase in responses and in the `status` filter. Filtering by `running` matches both running domain states.

Status transitions follow `DATA_MODEL.md` §5.5.

### 7.5 Evidence types

Initial evidence types:

- Metric.
- Log.
- Trace, reserved for future integrations.
- Event, reserved for future integrations.
- Context, reserved for information that does not come from a provider.

Do not implement unsupported provider capabilities merely because the API model contains a future-compatible enum value.

## 8. Error Handling

Use RFC 9457 Problem Details for HTTP APIs.

Reference:

https://www.rfc-editor.org/rfc/rfc9457.html

### 8.1 Error response

Example:

```json
{
  "type": "https://opspilot.example.com/problems/validation-error",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more request properties are invalid.",
  "instance": "/api/v1/investigations",
  "code": "General.Validation",
  "errors": [
    {
      "code": "Investigations.TitleRequired",
      "description": "Title is required."
    }
  ],
  "traceId": "00-abc123-def456-01"
}
```

The `code` property is an application-specific extension.

The `errors` property is optional and lists each validation failure as its own `code` and `description`.

The `traceId` property should help correlate API failures with application logs.

### 8.2 Standard status codes

| Status | Meaning |
|---|---|
| 200 | Successful request |
| 201 | Resource created |
| 202 | Request accepted for asynchronous processing |
| 204 | Successful request with no response body |
| 400 | Invalid request |
| 401 | Authentication required |
| 403 | Access denied |
| 404 | Resource not found |
| 409 | Conflict with current resource state |
| 413 | Request payload too large |
| 415 | Unsupported media type |
| 422 | Semantically invalid request, where used |
| 429 | Rate limit exceeded |
| 500 | Unexpected internal error |
| 502 | Invalid upstream response |
| 503 | Required service unavailable |
| 504 | Upstream timeout |

Use `404` consistently for resources that do not exist or are intentionally concealed because the user lacks access, according to the authorization policy.

A workspace the caller is not a member of returns `404` with code `Workspaces.NotFound`, exactly as a workspace that does not exist. A member who lacks the permission for an operation gets `403` with code `Workspaces.AccessDenied` (D-35).

Do not expose resource existence through inconsistent authorization responses.

### 8.3 Error codes

Application error codes should be stable and machine-readable. They use the form `Area.Reason` in PascalCase: the area is a module or aggregate, or `General` for errors that are not specific to one.

Examples:

- `General.Validation`
- `General.NotFound`
- `General.Forbidden`
- `General.RateLimitExceeded`
- `General.ServerFailure`
- `General.HttpsRequired`
- `General.InvalidAntiforgeryToken`
- `Accounts.InvalidCredentials`
- `Workspaces.AccessDenied`
- `Investigations.NotFound`
- `Investigations.InvalidStateTransition`
- `Investigations.AlreadyRunning`
- `Investigations.CannotBeCancelled`
- `Integrations.Unavailable`
- `Integrations.Unauthorized`
- `Integrations.Busy`
- `Analysis.NotEnabled`
- `Analysis.InvalidOutput`

A problem the framework produces without an application error (unknown route, unsupported method, unhandled exception) gets a `General.*` code derived from its status.

Error codes should not contain internal exception names.

## 9. Health Endpoints

### 9.1 Liveness

```http
GET /health/live
```

Indicates whether the application process is alive.

Example:

```json
{
  "status": "Healthy",
  "totalDuration": "00:00:00.0021000",
  "entries": {
    "self": {
      "data": {},
      "duration": "00:00:00.0020000",
      "status": "Healthy",
      "tags": ["live"]
    }
  }
}
```

This endpoint should not depend on external providers.

### 9.2 Readiness

```http
GET /health/ready
```

Indicates whether the application is ready to accept requests.

`database` fails while PostgreSQL is unreachable. `migrations` also fails while the database lacks migrations that this version needs.

Example:

```json
{
  "status": "Healthy",
  "totalDuration": "00:00:00.0021000",
  "entries": {
    "database": {
      "data": {},
      "duration": "00:00:00.0020000",
      "status": "Healthy",
      "tags": ["ready"]
    },
    "migrations": {
      "data": {},
      "duration": "00:00:00.0020000",
      "status": "Healthy",
      "tags": ["ready"]
    }
  }
}
```

The response also lists `self`. An unhealthy result is 503 with the same shape.

Health responses contain only check names, statuses, durations and tags. Descriptions, exception messages and data are removed. Check names stay generic (`database`), never a host or a product.

### 9.3 Dependency diagnostics

Anything more detailed than §9.2, if implemented, must require administrative authorization or remain restricted to internal infrastructure monitoring.

The public hosted demo must not expose internal infrastructure topology.

## 10. Authentication Endpoints

All authentication endpoints live under `/api/v1/auth` (D-32). Responses carry `Cache-Control: no-store`. The session is an `HttpOnly` cookie; no endpoint returns it, or any other credential, in a body.

Every `POST`, `PUT`, `PATCH` and `DELETE` under `/api/v1`, sign-in included, needs an antiforgery token (§10.1). A missing or invalid token returns `400` with `General.InvalidAntiforgeryToken`; where sign-in is required, an anonymous request gets `401` first. Outside local development a plain HTTP request returns `400` with `General.HttpsRequired` (health endpoints excepted).

Login, registration and password change are rate-limited (`429`, `General.RateLimitExceeded`).

### 10.1 Get an antiforgery token

```http
GET /api/v1/auth/antiforgery
```

Authentication: None.

Response: `200 OK`

```json
{ "token": "CfDJ8..." }
```

Send the token in the `X-CSRF-TOKEN` header together with the cookies. A token belongs to the user it was issued to, so fetch a new one after signing in and after signing out.

### 10.2 Sign in

```http
POST /api/v1/auth/login
```

```json
{ "email": "engineer@example.com", "password": "..." }
```

Response: `200 OK` with the body of §10.4, the session cookie and a device cookie, which lets this browser sign in while wrong passwords from elsewhere keep the account locked (ADR 0038).

A missing or over-long field returns `400` with `General.Validation`. Every other failure returns the same `401` with `Accounts.InvalidCredentials`: unknown email, wrong password, disabled or locked account. Signing in always starts a new session and ends the one the browser held before.

### 10.3 Sign out

```http
POST /api/v1/auth/logout
```

Authentication: Required. Response: `204 No Content`. The session is deleted, so a copy of the cookie stops working too.

### 10.4 Get current user

```http
GET /api/v1/auth/me
```

Authentication: Required.

Response: `200 OK`

```json
{
  "id": "0193f0a0-0000-7000-8000-000000000001",
  "email": "engineer@example.com",
  "displayName": "Alex Engineer",
  "workspaces": [
    {
      "id": "0193f0a0-0000-7000-8000-0000000000a1",
      "name": "Production",
      "slug": "production",
      "role": "Owner"
    }
  ]
}
```

`role` is for display. The server checks permissions on every request.

### 10.5 Change password

```http
POST /api/v1/auth/change-password
```

```json
{ "currentPassword": "...", "newPassword": "..." }
```

Authentication: Required. Response: `204 No Content`. The user's other sessions end; the current one stays, with a new cookie.

A wrong current password returns `400` with `Accounts.InvalidCurrentPassword`, so that a client does not mistake it for an expired session. After too many wrong passwords (`Authentication:Lockout:MaxFailedAccessAttempts`) the session ends and the next request gets `401`. The sign-in lock does not block this endpoint: anyone who knows the email can cause that lock.

A new password that breaks the policy returns `400` with `General.Validation` and, for example, `Accounts.PasswordTooShort`, or `Accounts.Rejected` when no more specific code exists. If the account changes at the same moment, the answer is `409` with `Accounts.ConcurrentChange`. If the session or the account ended meanwhile, it is `401`.

### 10.6 Register

```http
POST /api/v1/auth/register
```

```json
{ "email": "engineer@example.com", "displayName": "Alex Engineer", "password": "..." }
```

Returns `403` with `Accounts.RegistrationDisabled` unless the deployment enables registration (`Authentication:RegistrationEnabled`, off by default).

When enabled, the response is `202 Accepted` without a body, whether or not the email already has an account. This does not fully hide accounts: whoever registers an email can try to sign in with it and learn whether it was free. Email confirmation would close that gap (AUTHENTICATION_DESIGN §19). A new account has no workspace and is not signed in. Invalid input returns `400` with `General.Validation`.

Limits for all endpoints in this section: email 320 characters, display name 150, password 1024.

## 11. Workspace Endpoints

### 11.1 List workspaces

```http
GET /api/v1/workspaces
```

Authentication: Required.

Response: `200 OK`

```json
{
  "items": [
    {
      "id": "workspace-123",
      "name": "Production",
      "createdAt": "2026-12-20T14:30:00Z"
    }
  ]
}
```

Only workspaces accessible to the authenticated user may be returned.

### 11.2 Get workspace

```http
GET /api/v1/workspaces/{workspaceId}
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK`

```json
{
  "id": "workspace-123",
  "name": "Production",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

### 11.3 Create workspace

```http
POST /api/v1/workspaces
```

Authentication: Required.

Request:

```json
{
  "name": "Production"
}
```

Response: `201 Created`

```json
{
  "id": "workspace-123",
  "name": "Production",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

Workspace creation must be subject to deployment-specific limits.

## 12. Integration Endpoints

Integrations represent connections to external systems.

Initial supported providers:

- Prometheus.
- Loki.

AI providers are not integrations (D-27); §15.6 describes them.

Additional providers may be introduced later.

### 12.1 List integrations

```http
GET /api/v1/workspaces/{workspaceId}/integrations
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK`

```json
{
  "items": [
    {
      "id": "integration-123",
      "name": "Production Prometheus",
      "provider": "prometheus",
      "status": "active",
      "authenticationConfigured": true,
      "lastValidatedAt": "2026-12-20T14:35:00Z",
      "createdAt": "2026-12-20T14:30:00Z"
    }
  ]
}
```

Credentials must never be returned.

### 12.2 Create integration

```http
POST /api/v1/workspaces/{workspaceId}/integrations
```

Authentication: Required.

Authorization: Permission to manage workspace integrations required.

Prometheus request:

```json
{
  "name": "Production Prometheus",
  "provider": "prometheus",
  "configuration": {
    "baseUrl": "https://prometheus.example.internal",
    "timeoutSeconds": 15,
    "serviceLabel": "job"
  },
  "credentials": {
    "type": "bearerToken",
    "value": "secret-value"
  }
}
```

Loki request:

```json
{
  "name": "Production Loki",
  "provider": "loki",
  "configuration": {
    "baseUrl": "https://loki.example.internal",
    "timeoutSeconds": 15
  },
  "credentials": {
    "type": "bearerToken",
    "value": "secret-value"
  }
}
```

Properties:

| Property | Required | Description |
|---|---|---|
| name | Yes | At most 150 characters, unique in the workspace |
| provider | Yes | `prometheus` or `loki`; cannot be changed later |
| configuration.baseUrl | Yes | `http` or `https`, without user name, password, query or fragment (`SECURITY.md` §9.0) |
| configuration.timeoutSeconds | No | Default and maximum: `CONFIGURATION.md` §12 |
| configuration.serviceLabel | No | The label that holds the service name in this system. Default `service` (D-44) |
| credentials | No | `{"type":"bearerToken","value"}`, `{"type":"basic","userName","password"}` or `{"type":"none"}` |

Response: `201 Created`

```json
{
  "id": "integration-123",
  "name": "Production Prometheus",
  "provider": "prometheus",
  "status": "pending",
  "authenticationConfigured": true,
  "lastValidatedAt": null,
  "createdAt": "2026-12-20T14:30:00Z"
}
```

The response must not include the submitted credential.

### 12.3 Get integration

```http
GET /api/v1/workspaces/{workspaceId}/integrations/{integrationId}
```

Authentication: Required.

Authorization: Owner or Admin (D-34). The address of an internal system is not shown to other members.

Response: `200 OK`

```json
{
  "id": "integration-123",
  "name": "Production Prometheus",
  "provider": "prometheus",
  "configuration": {
    "baseUrl": "https://prometheus.example.internal",
    "timeoutSeconds": 15
  },
  "status": "active",
  "authenticationConfigured": true,
  "lastValidatedAt": "2026-12-20T14:35:00Z",
  "createdAt": "2026-12-20T14:30:00Z"
}
```

### 12.4 Update integration

```http
PUT /api/v1/workspaces/{workspaceId}/integrations/{integrationId}
```

Authentication: Required.

Authorization: Permission to manage workspace integrations required.

Request:

```json
{
  "name": "Production Prometheus",
  "configuration": {
    "baseUrl": "https://prometheus-new.example.internal",
    "timeoutSeconds": 20
  }
}
```

Omitted optional values return to their defaults. The stored credentials stay unless the request contains `credentials`. When the scheme, host or port changes and credentials are stored, `credentials` is required; otherwise the answer is `400` with `Integrations.CredentialsRequired`.

Response: `200 OK`

Returns the updated integration summary.

### 12.5 Update integration credentials

```http
PUT /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/credentials
```

Authentication: Required.

Authorization: Permission to manage workspace integrations required.

Request:

```json
{
  "type": "bearerToken",
  "value": "new-secret-value"
}
```

Response: `204 No Content`

The credential must be encrypted before persistence.

### 12.6 Delete integration

```http
DELETE /api/v1/workspaces/{workspaceId}/integrations/{integrationId}
```

Authentication: Required.

Authorization: Permission to manage workspace integrations required.

Response: `204 No Content`

An integration that no investigation uses is removed. One that is in use loses its credentials and is marked as deleted, but its row stays, so that old investigations remain readable (D-38). In both cases the API answers `404` for it afterwards, it cannot be enabled again, and its name is free.

### 12.7 Test integration connection

```http
POST /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/test
```

Authentication: Required.

Authorization: Owner or Admin (D-34). A test sends a request to a customer system, so read access is not enough.

Response: `200 OK`

```json
{
  "status": "successful",
  "testedAt": "2026-12-20T14:30:00Z",
  "durationMs": 245
}
```

Failure response:

```json
{
  "status": "failed",
  "testedAt": "2026-12-20T14:30:00Z",
  "durationMs": 12,
  "errorCode": "Integrations.Unavailable",
  "message": "The integration could not be reached."
}
```

In a successful response `errorCode` and `message` are `null`. The test runs inside the request (ADR 0026). A disabled integration answers `409` with `Integrations.Disabled`.

The response must not expose credentials or internal network details. An unknown, unreachable or blocked address always gives `Integrations.Unavailable`. `Integrations.Busy` means that OpsPilot had no free request slot: nothing was sent, and the stored status does not change.

### 12.8 Disable and enable integration

```http
POST /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/disable
POST /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/enable
```

Authentication: Required.

Authorization: Owner or Admin (D-34).

Response: `200 OK` with the integration summary. Repeating a request changes nothing.

A disabled integration keeps its credentials, but it cannot be tested or chosen for a new investigation. Enabling returns it to `pending`.

## 13. Investigation Endpoints

Investigations are the primary resource in OpsPilot.

An investigation represents a bounded operational investigation involving telemetry collection and AI-assisted analysis.

### 13.1 List investigations

```http
GET /api/v1/workspaces/{workspaceId}/investigations
```

Authentication: Required.

Authorization: Workspace access required.

Query parameters:

| Parameter | Type | Description |
|---|---|---|
| status | string | Filter by investigation status |
| search | string | Search investigation titles |
| from | datetime | Creation time lower bound |
| to | datetime | Creation time upper bound |
| page | integer | Page number |
| pageSize | integer | Number of results |
| sortBy | string | Supported sorting field |
| sortOrder | string | `asc` or `desc` |

Example:

```http
GET /api/v1/workspaces/workspace-123/investigations?status=completed&page=1&pageSize=20
```

Response: `200 OK`

```json
{
  "items": [
    {
      "id": "investigation-123",
      "title": "High API latency",
      "description": "Investigate increased response times.",
      "status": "completed",
      "createdAt": "2026-12-20T14:30:00Z",
      "startedAt": "2026-12-20T14:30:05Z",
      "completedAt": "2026-12-20T14:31:20Z"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

### 13.2 Create investigation

```http
POST /api/v1/workspaces/{workspaceId}/investigations
```

Authentication: Required.

Authorization: Permission to create investigations required.

Request:

```json
{
  "title": "High API latency",
  "description": "Investigate increased response times in the payment API.",
  "timeRange": {
    "from": "2026-12-20T13:00:00Z",
    "to": "2026-12-20T14:00:00Z"
  },
  "integrationIds": [
    "prometheus-integration-id",
    "loki-integration-id"
  ],
  "context": {
    "serviceName": "payment-api"
  }
}
```

Properties:

| Property | Required | Description |
|---|---|---|
| title | Yes | Human-readable investigation title |
| description | No | Additional context |
| timeRange | Yes | Investigation time range |
| integrationIds | Yes | Selected integrations (D-28): at least one, all from this workspace and not disabled |
| context.serviceName | No | Collect evidence of this service only, up to 200 characters. Without it, all services are queried within the limits (D-60) |

Validation rules:

- Title must not be empty.
- Title length must be bounded.
- Time range must be valid.
- Start time must precede end time and must not be in the future.
- Maximum time range must be enforced.
- All integrations must belong to the requested workspace.
- Selected integrations must support the requested investigation.
- The service name must not contain control characters (`Investigations.InvalidServiceName`).

Response: `202 Accepted`

```json
{
  "id": "investigation-123",
  "title": "High API latency",
  "status": "pending",
  "createdAt": "2026-12-20T14:30:00Z",
  "statusUrl": "/api/v1/workspaces/workspace-123/investigations/investigation-123"
}
```

The investigation is accepted for asynchronous processing.

A successful response does not imply that telemetry has already been collected.

The optional `Idempotency-Key` header makes the request safe to repeat (section 20).

### 13.3 Get investigation

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK`

```json
{
  "id": "investigation-123",
  "workspaceId": "workspace-123",
  "title": "High API latency",
  "description": "Investigate increased response times.",
  "status": "running",
  "timeRange": {
    "from": "2026-12-20T13:00:00Z",
    "to": "2026-12-20T14:00:00Z"
  },
  "context": {
    "serviceName": "payment-api"
  },
  "integrationIds": [
    "prometheus-integration-id",
    "loki-integration-id"
  ],
  "createdAt": "2026-12-20T14:30:00Z",
  "startedAt": "2026-12-20T14:30:05Z",
  "completedAt": null,
  "failure": null
}
```

The `failure` property is populated when the investigation fails. It is added with the Worker in Phase 2, the first phase in which an investigation can fail; adding it is backward-compatible (§22).

It must contain a safe, user-facing error representation rather than an internal exception:

```json
"failure": {
  "code": "Investigations.ProcessingFailed",
  "message": "The investigation could not be processed."
}
```

`failure` is `null` in every other status. `cancellationRequested` is `true` once cancellation was requested, including after the status becomes `cancelled`.

### 13.4 Cancel investigation

```http
POST /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/cancel
```

Authentication: Required.

Authorization: Permission to manage the investigation required.

Response: `202 Accepted`

```json
{
  "id": "investigation-123",
  "status": "running",
  "cancellationRequested": true
}
```

The actual status may remain `running` until cancellation has been processed.

A Member can cancel only an investigation they created; an Owner or Admin can cancel any in the workspace (AUTHENTICATION_DESIGN §11.2). Otherwise the answer is `403` with `Workspaces.AccessDenied`. An investigation that no Worker has started is cancelled at once, and the response says `cancelled`.

If the investigation has already completed, failed or been cancelled, return `409 Conflict` with `Investigations.CannotBeCancelled`. Repeating the request while cancellation is pending succeeds.

Cancelling has its own rate limit per user (`429`, `General.RateLimitExceeded`), separate from creating.

Cancellation must be propagated to background processing.

### 13.4.1 Retry investigation

```http
POST /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/retry
```

Authentication: Required.

Authorization: Permission to create investigations required. The retry runs on behalf of the user who requested it.

Response: `202 Accepted` with the same body as creating an investigation.

Only a failed investigation can be retried; any other status returns `409 Conflict` with `Investigations.InvalidStateTransition`. Of two simultaneous retries, one succeeds and the other gets `409`. The endpoint shares the rate limit of investigation creation.

### 13.5 Delete investigation

```http
DELETE /api/v1/workspaces/{workspaceId}/investigations/{investigationId}
```

Authentication: Required.

Authorization: Permission to delete investigation history required.

Response: `204 No Content`

Deletion must follow the configured retention and data lifecycle policies.

If deletion is not supported in the MVP, omit this endpoint until implemented.

Do not expose a placeholder endpoint that silently does nothing.

## 14. Evidence Endpoints

Evidence represents telemetry and other collected information used during an investigation.

Evidence must be associated with an investigation and workspace.

### 14.1 List evidence

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/evidence
```

Authentication: Required.

Authorization: Workspace access required.

Query parameters:

| Parameter | Type | Description |
|---|---|---|
| type | string | Evidence type |
| source | string | Provider name |
| page | integer | Page number |
| pageSize | integer | Number of results |

Response: `200 OK`

```json
{
  "items": [
    {
      "id": "evidence-123",
      "investigationId": "investigation-123",
      "type": "metric",
      "source": "prometheus",
      "title": "HTTP request duration",
      "description": "Observed request duration increased.",
      "timestamp": "2026-12-20T13:45:00Z",
      "collectedAt": "2026-12-20T14:30:15Z",
      "metadata": {
        "metricName": "http_request_duration_seconds"
      }
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

### 14.2 Get evidence

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/evidence/{evidenceId}
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK`

```json
{
  "id": "evidence-123",
  "investigationId": "investigation-123",
  "type": "metric",
  "source": "prometheus",
  "title": "HTTP request duration",
  "description": "Observed request duration increased.",
  "timestamp": "2026-12-20T13:45:00Z",
  "collectedAt": "2026-12-20T14:30:15Z",
  "content": {
    "metricName": "http_request_duration_seconds",
    "value": 2.45,
    "labels": {
      "service": "payment-api"
    }
  }
}
```

The actual evidence content depends on the evidence type.

All content must be bounded and sanitized according to the security policy.

### 14.3 Evidence access rules

- Evidence cannot be accessed outside its workspace.
- Evidence must belong to the requested investigation.
- AI-generated references must not create evidence records.
- Sensitive values must be redacted where required.
- Large evidence payloads must be bounded.
- Raw provider responses should not be exposed directly.

## 15. Investigation Result Endpoints

Investigation results contain AI-assisted analysis.

They must distinguish between observed facts, hypotheses, and recommendations.

### 15.1 Get investigation result

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/result
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK` with the main result: the one that somebody chose (§15.8), otherwise the first

```json
{
  "investigationId": "0198...",
  "version": 1,
  "model": {
    "provider": "Anthropic",
    "name": "configured-model",
    "promptVersion": "investigation-analysis.v2",
    "providerId": "0198...",
    "providerName": "Claude"
  },
  "usage": { "inputTokens": 5210, "outputTokens": 2140, "durationMs": 41230 },
  "evidence": { "included": 42, "total": 60 },
  "generatedAt": "2026-12-20T14:31:15Z",
  "analysis": {
    "schemaVersion": "1.0",
    "summary": "...",
    "severityAssessment": { "level": "High", "explanation": "..." },
    "impact": [],
    "timeline": [],
    "findings": [],
    "hypotheses": [],
    "correlations": [],
    "recommendedActions": [],
    "missingInformation": [],
    "limitations": [],
    "overallConfidence": { "level": "Medium", "explanation": "..." },
    "confidenceChanges": [
      { "hypothesisId": "hypothesis-1", "from": "High", "to": "Medium", "reason": "Some evidence speaks against it." }
    ],
    "evidenceNames": { "E1": "0198..." }
  },
  "rcaDraft": {
    "notice": "Draft written by an AI model. ...",
    "overview": "...",
    "impact": [],
    "timeline": [],
    "findings": [],
    "likelyCause": null,
    "otherPossibleCauses": [],
    "proposedFixes": [],
    "nextSteps": [],
    "openQuestions": [],
    "limitations": [],
    "confidenceChanges": []
  }
}
```

`analysis` follows the versioned schema `src/OpsPilot.AI.Abstractions/Prompts/investigation-analysis.v2.schema.json`, which owns its fields and enum values. Only the evidence fields differ: the schema has the short names that the model sees, and the API returns evidence IDs. `confidenceChanges` comes from OpsPilot and not from the model: it lists the ratings that were lowered (`AI_DESIGN.md` §7.8). `hypothesisId` is null for the overall confidence. `evidenceNames` maps the short names to evidence IDs, because the model also uses them in its sentences. The values of its enums are PascalCase, as in the schema. `rcaDraft` holds the same content arranged as a root cause analysis (`AI_DESIGN.md` §7.9). `inputTokens` and `outputTokens` are null when the provider does not report them. `evidence` counts the evidence that fitted into the request and all evidence of the investigation. `evidence`, `providerId` and `providerName` are null for results from before Phase 5.4.

All texts are AI output. Render them as text, never as HTML.

### 15.2 Result availability

Without a result the answer is `409 Conflict` with `Analysis.NotAvailable`. The frontend should check the investigation status first.

When the analysis fails, the investigation fails and its `failure.code` names the reason: `Analysis.NotConfigured` (no default provider), `Analysis.NotEnabled`, `Analysis.NotConsented`, `Analysis.ProviderDeleted`, `Analysis.ProviderChanged`, `Analysis.ApiKeyUnavailable`, `Analysis.NoEvidence`, `Analysis.ContextTooSmall`, `Analysis.InvalidOutput`, `Analysis.Truncated`, `Analysis.Refused`, or a provider error such as `Analysis.ProviderRateLimited`, `Analysis.ProviderNoCredit` or `Analysis.ProviderUnauthorized`. The evidence is kept, and a retry uses it again.

### 15.3 Result integrity

A result is stored only when it matches the schema and every evidence identifier in it was sent to the model for this investigation and workspace. A result with one invalid reference is rejected as a whole (`AI_DESIGN.md` §8, D-30).

The API must not present unsupported AI conclusions as verified facts.

### 15.4 What was sent to the AI provider

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/ai-requests
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/ai-requests/{requestId}
```

Authorization: Workspace access required (every role).

The list returns `items` with `id`, `purpose`, `model`, `evidenceCount` and `createdAt`. `purpose` is `analysis` or `evidence-requests`, a call in which the AI only asks for more evidence (§15.9). A single request also has `evidenceIds` and `context`: the exact redacted JSON text that was sent, as a string. The text names the evidence `E1`, `E2` and so on, in the order of `evidenceIds`. There is one record per attempt; it is written before the call, so it exists even when the call failed. The records are deleted together with the evidence. An unknown request answers `404` with `Analysis.RequestNotFound`.

### 15.5 AI settings of a workspace

```http
GET /api/v1/workspaces/{workspaceId}/ai-settings
PUT /api/v1/workspaces/{workspaceId}/ai-settings
```

```json
{ "analysisEnabled": true, "defaultProviderId": "0198...", "evidenceRequestsEnabled": false }
```

Every role may read it; Owners and Admins change it. A new workspace has `false`, `null` and `false`. A change sends one or more fields; a missing field stays as it is. No field gives `400` with `Analysis.SettingsRequired`.

New investigations use the default provider. A change applies to analyses that are queued after it: a queued one keeps its provider. Switching the analysis off stops also the running ones before their next call. `evidenceRequestsEnabled` lets the AI ask for more evidence before it writes the report (§15.9). It has no effect while the analysis is off.

Every change is audited, needs the antiforgery token and is rate-limited.

### 15.6 AI providers of a workspace

```http
GET    /api/v1/workspaces/{workspaceId}/ai-providers
POST   /api/v1/workspaces/{workspaceId}/ai-providers
GET    /api/v1/workspaces/{workspaceId}/ai-providers/{providerId}
PUT    /api/v1/workspaces/{workspaceId}/ai-providers/{providerId}
DELETE /api/v1/workspaces/{workspaceId}/ai-providers/{providerId}
PUT    /api/v1/workspaces/{workspaceId}/ai-providers/{providerId}/consent
POST   /api/v1/workspaces/{workspaceId}/ai-providers/{providerId}/test
```

Authorization: Owner or Admin. Every role may read the list, which has only `id`, `name`, `provider`, `model` and `consented`.

```json
{
  "name": "Claude",
  "provider": "anthropic",
  "model": "MODEL_NAME",
  "baseUrl": "https://api.anthropic.com",
  "apiKey": "...",
  "timeoutSeconds": 240,
  "maximumInputTokens": 32000,
  "maximumOutputTokens": 32000
}
```

- `provider` is `anthropic` or `openai-compatible` (OpenAI, Gemini, Ollama, vLLM and similar). It cannot change later.
- `baseUrl` is optional for `anthropic`. `apiKey` is required for `anthropic`; a model server of your own may not need one.
- The limits are optional. The highest values belong to the operator (`CONFIGURATION.md` §9).

The response never has the key, only `apiKeyConfigured`. It also has `consentedAt`, `lastValidatedAt` and `createdAt`.

`PUT` replaces all settings except `provider`. Without `apiKey` the stored key stays, but a new scheme, host or port needs the key again (`AiProviders.ApiKeyRequiredAgain`). Any new address ends the consent.

`DELETE` wipes the key and the consent. The results of the provider stay. If it was the default, the workspace has none afterwards.

**Consent**

```json
{ "allowed": true, "baseUrl": "https://api.anthropic.com" }
```

A new provider has no consent and gets no evidence. Consent repeats the address that the user has seen; if it is no longer the current one, the answer is `409` with `AiProviders.AddressChanged`. To withdraw it, send `{ "allowed": false }`. It applies before the next call to the model.

**Test**

The test asks the model for a tiny answer. It sends no workspace data, so it needs no consent. The answer has the form of §12.7. It proves the address, the key and the model, and not that the model writes good analyses. A workspace runs one test at a time; another one answers `Analysis.ProviderBusy` and does not change `lastValidatedAt`.

Other errors: `AiProviders.NotFound`, `AiProviders.NameTaken`, `AiProviders.LimitReached`, `AiProviders.EndpointNotAllowed`.

### 15.7 Analyze again with another provider

```http
POST /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/analysis-runs
GET  /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/analysis-runs
```

```json
{ "providerId": "0198..." }
```

Authorization: Owner, Admin or Member starts one; every role may read the list.

Response: `202 Accepted` with the run

```json
{
  "id": "0198...",
  "providerId": "0198...",
  "providerName": "Local model",
  "status": "pending",
  "resultVersion": null,
  "failure": null,
  "requestedByUserId": "0198...",
  "createdAt": "2026-12-28T14:30:00Z",
  "finishedAt": null
}
```

`status` is `pending`, `completed` or `failed`. The run uses the stored evidence, also what an earlier analysis asked for, and collects nothing. The investigation stays `completed`, also when the run fails, and the main result does not change. A model that does not answer in time is not asked again, unlike in a first analysis.

| Status | Code | Reason |
|---|---|---|
| 400 | `Analysis.ProviderRequired` | No `providerId` |
| 404 | `AiProviders.NotFound` | Unknown or deleted provider, or one of another workspace |
| 409 | `Analysis.NotCompleted` | The investigation is not completed. A failed one is retried instead |
| 409 | `Analysis.Disabled`, `Analysis.ConsentMissing` | The workspace does not allow it |
| 409 | `Analysis.EvidenceRemoved` | Retention has deleted the evidence |
| 409 | `Analysis.RunInProgress` | One analysis per investigation at a time |
| 409 | `Analysis.LimitReached` | The maximum of the operator, counting failed runs too |

### 15.8 Compare results and choose the main one

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/results
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/results/{version}
PUT /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/main-result
```

The list returns `mainVersion` and `items`, the oldest first. Each item has `version`, `model`, `likelyCause` (`title` and `confidence`, or null), `overallConfidence`, `usage`, `evidence` and `generatedAt`. A single result has the form of §15.1; an unknown version answers `404` with `Analysis.ResultNotFound`.

`PUT .../main-result` with `{ "version": 2 }` chooses the result that §15.1 returns. Owner, Admin or Member; audited.

`usage` covers all AI calls of a result. The first one can include calls that asked for more evidence, which a further analysis never makes.

### 15.9 What the AI asked for

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/evidence-requests
```

Every role may read it. `items` is empty when the AI asked for nothing or was not allowed to ask, and also when the call failed, its answer was unusable or no time was left. The log of the Worker has a warning for the last three.

```json
{
  "id": "0198...",
  "round": 1,
  "signal": "Logs",
  "serviceName": "inventory-api",
  "from": "2026-12-20T13:50:00Z",
  "to": "2026-12-20T14:05:00Z",
  "reason": "Shows whether a release came before the first error.",
  "outcome": "collected",
  "error": null,
  "itemCount": 12,
  "withheldCount": 0,
  "isTruncated": false,
  "coveredUntil": null,
  "createdAt": "2026-12-28T14:30:00Z"
}
```

`outcome` is `collected`, `no-data`, `failed` or `rejected`. `signal`, `serviceName` and `reason` are the redacted words of the AI and can be null or meaningless in a rejected request. `coveredUntil` is the time of the last line when the answer was cut. A `collected` request can still have an `error`, when one of several sources failed.

Reasons for a rejection: `EvidenceRequests.UnknownSignal`, `.InvalidService`, `.InvalidTimeRange`, `.Duplicate`, `.LimitReached` and `.SwitchedOff`.

## 16. Background Job Endpoints

Background jobs are primarily internal implementation details.

The frontend generally needs investigation status rather than direct access to queue records.

If a job status endpoint is required, expose a safe abstraction.

### 16.1 Get processing status

```http
GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/status
```

Authentication: Required.

Authorization: Workspace access required.

Response: `200 OK`

```json
{
  "investigationId": "investigation-123",
  "status": "running",
  "stage": "collecting_evidence",
  "progress": {
    "completedSteps": 2,
    "totalSteps": 4
  },
  "updatedAt": "2026-12-20T14:30:45Z"
}
```

Progress information is optional.

Do not expose internal worker names, database locking information, or queue implementation details.

### 16.2 Processing stages

Potential stages:

- Pending.
- CollectingEvidence.
- PreparingContext.
- Analyzing.
- PersistingResult.
- Completed.
- Failed.
- Cancelled.

These are informational processing stages, not replacements for the investigation lifecycle status.

## 17. Pagination

List endpoints should use consistent pagination.

Query parameters:

```text
page=1
pageSize=20
```

Rules:

- Page numbering starts at 1.
- Page size has a configurable maximum.
- Invalid values are rejected or normalized consistently.
- Default page size is documented.
- Results use deterministic ordering.

Response:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0
}
```

Do not allow unlimited result retrieval through an unrestricted page size.

## 18. Filtering and Sorting

Filtering should be explicitly supported by each endpoint.

Example:

```http
GET /api/v1/workspaces/workspace-123/investigations?status=running&sortBy=createdAt&sortOrder=desc
```

Rules:

- Only documented filter fields are supported.
- Sorting fields must use an allowlist.
- Unsupported sort fields must be rejected.
- Search terms must be bounded.
- Database queries must remain parameterized.

Never interpolate user-supplied sort expressions directly into SQL.

## 19. Rate Limiting and Resource Limits

The API must protect expensive operations.

Especially:

- Investigation creation.
- Integration testing.
- AI analysis.
- Telemetry queries.
- Authentication.

Example response:

```http
HTTP/1.1 429 Too Many Requests
Retry-After: 30
```

The exact limits are deployment-specific.

The hosted demo should use stricter limits than self-hosted deployments.

Limits should also exist inside the application layer, not only at the HTTP gateway.

## 20. API Idempotency

Certain operations may be retried by clients due to network failures.

Investigation creation should support idempotency where appropriate.

Example:

```http
POST /api/v1/workspaces/workspace-123/investigations
Idempotency-Key: 8d94e7c1-3d47-4a14-9e7f-123456789abc
```

If the same idempotency key is submitted again with the same request, the server should return the original result rather than creating a duplicate investigation.

Rules:

- Keys are scoped to the workspace, the authenticated user and the operation (D-31).
- Keys have 1 to 255 printable ASCII characters and expire after 24 hours.
- A repeated request is authorized again, then returns the original investigation with its current status.
- An invalid or repeated header returns `400 Bad Request` with `Idempotency.InvalidKey`.
- Reusing a key with a different request payload must return `409 Conflict` with `Idempotency.KeyReused`.
- Idempotency records must be persisted atomically with the operation.

If other requests keep changing the same resource at the same moment, create, cancel and retry return `409 Conflict` with `General.ConcurrentUpdate`; the client can try again.

Idempotency should be implemented for operations where duplicate execution would create meaningful side effects.

## 21. Asynchronous Processing

Investigation creation is asynchronous.

The API must:

1. Validate the request.
2. Verify workspace access.
3. Validate selected integrations.
4. Create the investigation.
5. Persist a background job.
6. Return `202 Accepted`.

The API must not wait for the full investigation to finish.

The Worker processes the job independently.

The frontend can retrieve the current status through the investigation endpoint or dedicated status endpoint.

SignalR or server-sent events may be introduced later, but polling is sufficient for the MVP.

## 22. API Versioning

The initial API version is:

```text
v1
```

Breaking changes should introduce a new API version.

Examples of potentially breaking changes:

- Removing a response property.
- Changing a property type.
- Renaming endpoints.
- Changing required request properties.
- Changing authentication behavior.
- Changing resource lifecycle semantics.

Backward-compatible additions may be introduced within the existing version.

API compatibility should be validated through integration tests and contract tests.

## 23. OpenAPI Documentation

The API should expose an OpenAPI specification.

Use ASP.NET Core OpenAPI support or an appropriate Swagger/OpenAPI integration.

The specification should include:

- Endpoint descriptions.
- Request schemas.
- Response schemas.
- Authentication requirements.
- Error responses.
- Query parameters.
- Enum values.
- Examples where useful.

The OpenAPI document should be generated from the actual implementation wherever possible.

Avoid maintaining a separate manually duplicated API specification that silently diverges from the code.

For hosted production deployments, access to interactive API documentation may be restricted.

## 24. API Security Requirements

All endpoints must follow `SECURITY.md`.

Additional API-specific requirements:

- No credentials in response bodies.
- No secrets in URL parameters.
- No unrestricted workspace access.
- No arbitrary query execution.
- No arbitrary HTTP proxy endpoint.
- No arbitrary command execution.
- Bounded request and response sizes.
- Explicit authorization checks.
- Consistent error responses.
- Rate limits for expensive operations.

## 25. MVP Endpoint Priorities

Not every endpoint described in this document must be implemented immediately.

### Priority 1: MVP essentials

- `GET /api/v1/auth/antiforgery`
- `POST /api/v1/auth/login`
- `POST /api/v1/auth/logout`
- `GET /api/v1/auth/me`
- `POST /api/v1/auth/change-password`
- `GET /api/v1/workspaces`
- `POST /api/v1/workspaces`
- `GET /api/v1/workspaces/{workspaceId}`
- `GET /api/v1/workspaces/{workspaceId}/integrations`
- `POST /api/v1/workspaces/{workspaceId}/integrations`
- `GET /api/v1/workspaces/{workspaceId}/integrations/{integrationId}`
- `PUT /api/v1/workspaces/{workspaceId}/integrations/{integrationId}`
- `PUT /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/credentials`
- `POST /api/v1/workspaces/{workspaceId}/integrations/{integrationId}/test`
- `DELETE /api/v1/workspaces/{workspaceId}/integrations/{integrationId}`
- `GET /api/v1/workspaces/{workspaceId}/investigations`
- `POST /api/v1/workspaces/{workspaceId}/investigations`
- `GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}`
- `POST /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/cancel`
- `GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/evidence`
- `GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/evidence/{evidenceId}`
- `GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/result`
- `GET /api/v1/workspaces/{workspaceId}/investigations/{investigationId}/status`
- `GET /health/live`
- `GET /health/ready`

### Priority 2: Later improvements

- Advanced workspace membership management.
- Fine-grained role management.
- Integration discovery.
- Investigation templates.
- Investigation exports.
- Audit event retrieval.
- Additional filtering and sorting.
- External API access.
- Webhooks.
- Real-time updates.

Only expose endpoints that have a working implementation.

## 26. Instructions for AI Coding Agents

AI coding agents implementing API functionality must:

1. Follow this document's conventions.
2. Keep API contracts independent of database entities.
3. Use explicit request and response DTOs.
4. Enforce authorization server-side.
5. Validate all request properties.
6. Use consistent Problem Details responses.
7. Avoid exposing credentials.
8. Avoid leaking infrastructure implementation details.
9. Preserve workspace isolation.
10. Support cancellation tokens for long-running operations.
11. Implement documented status codes.
12. Update OpenAPI documentation.
13. Add API integration tests.
14. Update this document when the API contract changes.
15. Never implement placeholder endpoints that appear functional but do nothing.

Before adding an endpoint, identify:

- The resource being exposed.
- The required authentication.
- The required authorization.
- The request contract.
- The response contract.
- Validation rules.
- Error conditions.
- Resource limits.
- Relevant integration tests.

## 27. Open Questions

The following decisions should be finalized during implementation:

- Exact authentication mechanism for the MVP.
- Whether workspace membership management is included in the first release.
- ~~Whether integration connection tests execute synchronously or through background jobs.~~ Synchronously, in the API (ADR 0026).
- Whether investigation progress includes numeric percentages.
- Whether investigation deletion is supported in the MVP.
- Exact pagination defaults and limits.
- Whether API clients require ETags or optimistic concurrency tokens.
- Whether public API access will ever be supported.

These decisions should be recorded in Architecture Decision Records when they materially affect the architecture.

## 28. Official References

- RFC 9457: Problem Details for HTTP APIs  
  https://www.rfc-editor.org/rfc/rfc9457.html

- RFC 9110: HTTP Semantics  
  https://www.rfc-editor.org/rfc/rfc9110.html

- OpenAPI Specification  
  https://spec.openapis.org/oas/latest.html

- Microsoft ASP.NET Core Web APIs  
  https://learn.microsoft.com/en-us/aspnet/core/web-api/

- Microsoft ASP.NET Core OpenAPI  
  https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/overview

- Microsoft ASP.NET Core Authentication  
  https://learn.microsoft.com/en-us/aspnet/core/security/authentication/

- Microsoft ASP.NET Core Authorization  
  https://learn.microsoft.com/en-us/aspnet/core/security/authorization/introduction

---

## 29. Document Maintenance

This document must be updated whenever:

- An endpoint is added or removed.
- A request or response contract changes.
- Authentication or authorization behavior changes.
- A resource lifecycle changes.
- API versioning rules change.
- New integration capabilities are introduced.

The implementation and generated OpenAPI specification are the final source of truth for the actual API behavior.

This document defines the intended contract and must remain synchronized with the implementation.
