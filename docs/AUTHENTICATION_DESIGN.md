
# Authentication Design

## 1. Purpose

This document defines the authentication and authorization design for OpsPilot.

It describes how users authenticate, how application sessions are managed, and how access to workspaces and their resources is controlled.

The design must support:

- Secure user authentication.
- Workspace-based authorization.
- Multiple users collaborating within a workspace.
- Secure session management.
- Self-hosted deployment.
- Hosted public demo.
- Future support for external identity providers.

The implementation must remain practical for an MVP while avoiding authentication decisions that would make future deployment models unnecessarily difficult.

This document complements:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `DATA_MODEL.md`
- `API_SPECIFICATION.md`
- `SECURITY.md`
- `CONFIGURATION.md`

## 2. Design Principles

### 2.1 Secure by default

Authentication and authorization must be enforced by the backend.

Frontend checks are for user experience only and must never be treated as security controls.

### 2.2 Workspace isolation

Users may access only workspaces and resources for which they have explicit permissions.

Every workspace-owned resource must be protected against cross-workspace access.

### 2.3 Minimal authentication surface

The MVP should use a straightforward authentication mechanism rather than introducing a complex identity platform.

### 2.4 Deployment independence

Self-hosted OpsPilot installations must be able to authenticate users without depending on OpsPilot Cloud.

### 2.5 Extensibility

The authentication design should allow future integration with external identity providers without coupling business logic to a specific authentication implementation.

### 2.6 No implicit trust

A valid authenticated session does not automatically grant access to every workspace or resource.

Authentication and authorization are separate responsibilities.

## 3. Authentication Scope

### 3.1 MVP capabilities

The MVP should support:

- User registration, where enabled by deployment configuration.
- User login.
- User logout.
- Session expiration.
- Authenticated API requests.
- Current user information.
- Password change.
- Password reset through an explicitly configured mechanism, if enabled.
- Workspace membership checks.
- Workspace role-based authorization.

### 3.2 Out of scope for the initial MVP

The following capabilities are not required initially:

- Social login.
- Enterprise Single Sign-On.
- SAML.
- SCIM provisioning.
- Multi-factor authentication.
- Passkeys.
- Advanced identity federation.
- Complex organization-wide identity policies.

The architecture should not prevent adding these capabilities later.

## 4. Authentication Architecture

### 4.1 Recommended MVP approach

Use ASP.NET Core Identity for user account management and cookie-based authentication for the browser application.

The frontend and API should be deployed under the same origin whenever practical.

This approach provides:

- Built-in password hashing and account management.
- Secure authentication cookies.
- Session expiration and renewal support.
- Integration with ASP.NET Core authorization.
- Less custom authentication code.
- A straightforward browser authentication model.

Do not implement password hashing, credential verification, or session cryptography manually.

### 4.2 Logical architecture

```mermaid
flowchart TD
    Browser["React Frontend"]
    API["ASP.NET Core API"]
    Identity["ASP.NET Core Identity"]
    Database["PostgreSQL"]
    Authorization["Authorization Services"]
    Workspace["Workspace Resources"]

    Browser -->|"Login / Logout / API Requests"| API
    API --> Identity
    Identity --> Database
    API --> Authorization
    Authorization --> Workspace
    Authorization --> Database
```

### 4.3 Authentication boundaries

The API is responsible for:

- Validating authentication requests.
- Establishing and terminating sessions.
- Validating authentication cookies.
- Enforcing authorization policies.
- Returning safe user information.

The frontend is responsible for:

- Displaying authentication forms.
- Sending authentication requests.
- Handling authenticated application states.
- Displaying authorization failures.
- Avoiding storage of authentication credentials.

The frontend must never independently determine whether a user is authorized to access a resource.

## 5. User Identity Model

### 5.1 User entity

Use ASP.NET Core Identity's user model as the authentication foundation.

An application-specific user type may extend `IdentityUser` when additional profile information is needed.

Suggested conceptual properties:

| Property | Description |
|---|---|
| `Id` | Unique user identifier |
| `Email` | User email address |
| `EmailConfirmed` | Whether the email has been verified |
| `PasswordHash` | Password hash managed by Identity |
| `LockoutEnd` | Account lockout expiration |
| `AccessFailedCount` | Failed authentication attempts |
| `CreatedAt` | Account creation timestamp |
| `UpdatedAt` | Last profile update timestamp |

The actual schema must follow the ASP.NET Core Identity implementation and the project's database conventions.

Do not create a second independent password storage mechanism.

### 5.2 User identity

Use the application's stable internal user ID as the primary identity reference.

Do not use email addresses as foreign keys or permanent identity references.

Email addresses may change.

### 5.3 Account status

The application may need to distinguish between:

- Active users.
- Disabled users.
- Pending email verification.
- Locked accounts.

Account status must be enforced by the backend.

The exact account state representation should remain consistent with the implemented Identity configuration and `DATA_MODEL.md`.

## 6. Registration

### 6.1 Registration behavior

If public registration is enabled:

1. The user submits an email address and password.
2. The API validates the request.
3. The application checks whether the account already exists.
4. ASP.NET Core Identity creates the user.
5. The application applies the configured email verification policy.
6. The user receives an appropriate response.

Do not automatically grant access to an existing workspace.

Workspace creation and membership assignment must follow explicit application rules.

### 6.2 Registration configuration

Registration is off by default and enabled with `Authentication:RegistrationEnabled`. A registered account has no workspace.

The first owner comes from `create-owner` or from the setup page. The setup page needs a one-time code that the operator creates with `create-setup-code` (ADR 0041, `API_SPECIFICATION.md` §10.7).

An Owner or Admin invites people with a link for one email address (ADR 0043). It creates the account or adds an existing one, works once and for 7 days, and also works while registration is off.

An operator creates accounts with Worker commands, which need access to the server (`DEPLOYMENT.md` §7.9): `create-owner` creates an account with a new workspace, `add-user` an account in an existing one, `add-member` adds an existing account to another workspace, `change-role` and `remove-member` change that access, `disable-user` disables an account and deletes its sessions, `enable-user` lets it sign in again, and `reset-password` replaces a forgotten password.

### 6.3 Duplicate accounts

Do not expose unnecessary information about whether a particular email address is registered.

Use consistent responses where account enumeration could become a security risk.

Apply appropriate rate limiting.

### 6.4 Hosted demo

The public demo may use a different registration policy from self-hosted installations.

Decided (D-49, ADR 0044): a visitor signs in with one button as one shared account with the role Member. `prepare-demo` creates it with a random password that nobody knows. Signing in with a password, registration, invitations and changing the password are refused in demo mode. `POST /api/v1/auth/demo` exists only when `Demo:Enabled` is on, and checks each time that the account is an active Member of the demo workspace and of no other. Its sessions are valid only while demo mode is on, and signing in remembers no device.

Demo authentication must not provide access to production infrastructure or real customer data.

## 7. Password Management

### 7.1 Password hashing

Use ASP.NET Core Identity password hashing.

Requirements:

- Never store plaintext passwords.
- Never log passwords.
- Never return password hashes through application APIs.
- Use framework-supported password hashing and verification.
- Keep password policy configurable where appropriate.

Do not implement custom password hashing algorithms.

### 7.2 Password policy

The password policy should balance security and usability.

The initial implementation should:

- Enforce a minimum password length.
- Avoid unnecessarily restrictive composition rules.
- Reject passwords that violate the configured policy.
- Support password changes.
- Avoid exposing whether a password is valid through detailed error messages to unauthorized parties.

Exact policy values should be selected during implementation and documented in `CONFIGURATION.md`.

### 7.3 Password change

An authenticated user may change their password.

The operation should:

1. Require an authenticated session.
2. Validate the current password.
3. Validate the new password.
4. Apply the password change through Identity.
5. Delete the user's other sessions and give the current one a new key, so an earlier copy of its cookie stops working.

Too many wrong current passwords end the session. The sign-in lock does not block a password change, because anyone who knows the email can cause that lock.

### 7.4 Password reset

Password reset should be implemented only when a reliable delivery mechanism exists.

Requirements:

- Use Identity password reset tokens.
- Set an appropriate token expiration.
- Never expose reset tokens in application logs.
- Avoid revealing whether an email address belongs to an existing account.
- Do not provide a fake successful reset workflow without actual token delivery.

There is no email delivery yet, so users cannot reset a password themselves. An operator does it with `reset-password` (`DEPLOYMENT.md` §7.9), which needs no token: it sets the password, removes a sign-in lock, deletes all sessions and writes `Account.PasswordReset`. The requirements above apply to a future self-service reset.

An administrator-managed recovery procedure may be documented for self-hosted installations, provided it does not bypass the application's security controls.

## 8. Session Management

### 8.1 Authentication cookies

Use secure HTTP-only cookies for browser authentication.

Recommended properties:

| Property | Requirement |
|---|---|
| `HttpOnly` | Enabled |
| `Secure` | Always enabled outside local development |
| `SameSite` | `Lax` by default, adjusted only when required |
| `Path` | Restricted to the application where practical |
| `Domain` | Avoid broad domain scope |
| Expiration | Configurable |
| Sliding expiration | Configurable |

The cookies are named `__Host-OpsPilot.Auth`, `__Host-OpsPilot.Csrf` and `__Host-OpsPilot.Device` (a browser that has signed in before, §15.2), which makes the browser insist on `Secure`, `Path=/` and no `Domain`. Local development uses plain HTTP, so there the prefix is dropped (D-36). The environment decides this; no setting can weaken it.

The cookie must not be accessible through JavaScript.

Do not store authentication cookies or session credentials in:

- `localStorage`
- `sessionStorage`
- Frontend application state persisted to disk

### 8.2 Session expiration

Sessions must expire after a configured period.

Support:

- Authentication expiration.
- Sliding expiration, if enabled.
- Explicit logout.
- Session invalidation after important security events.

Do not use indefinitely valid authentication sessions. A session ends after a period without use, and in any case at a fixed maximum age that activity does not extend (`CONFIGURATION.md` §7).

### 8.3 Logout

Logout must invalidate the server-recognized authentication session and clear the authentication cookie.

The frontend should clear authenticated application state after logout.

### 8.4 Session revocation

The design should support revoking sessions when:

- A password changes.
- An account is disabled.
- A security incident requires invalidation.
- An administrator disables an account.

Sessions are stored in PostgreSQL and the cookie holds only a protected reference, so deleting a session revokes it (ADR 0028). Logout deletes the current session, a password change deletes the user's other sessions and replaces the current one's key, and disabling an account deletes all of them.

Do not assume that deleting a browser cookie automatically revokes a copied cookie.

### 8.5 CSRF protection

Cookie-based authentication requires CSRF protection.

Use ASP.NET Core antiforgery mechanisms for state-changing requests.

Requirements:

- Protect unsafe HTTP methods.
- Validate antiforgery tokens on protected requests.
- Do not rely exclusively on `SameSite` cookie behavior.
- Keep frontend token handling separate from authentication cookie handling.
- The frontend gets the token from `GET /api/v1/auth/antiforgery`, sends it in `X-CSRF-TOKEN`, and fetches a new one after signing in or out (D-36).

The login and logout flows must follow the selected antiforgery configuration.

## 9. API Authentication

### 9.1 Authenticated endpoints

All protected API endpoints must require an authenticated principal.

Anonymous access should be explicitly declared for endpoints that genuinely need it.

Examples of potentially anonymous endpoints:

- Login.
- Registration, if enabled.
- Public health checks.
- Password reset initiation, if enabled.

### 9.2 Current user endpoint

Provide an endpoint that returns the currently authenticated user.

Suggested endpoint:

```http
GET /api/v1/auth/me
```

The response is defined in `API_SPECIFICATION.md` §10.4.

The response must not include:

- Password hashes.
- Security stamps.
- Authentication cookies.
- Reset tokens.
- Internal security metadata.

Additional profile fields may be introduced when required by the frontend.

### 9.3 Login endpoint

Suggested endpoint:

```http
POST /api/v1/auth/login
```

Example request:

```json
{
  "email": "user@example.com",
  "password": "example-password"
}
```

On successful authentication:

- Validate credentials.
- Apply account status and lockout rules.
- Establish the authentication cookie.
- Return a safe response.

Do not return the password or authentication cookie as JSON.

### 9.4 Logout endpoint

Suggested endpoint:

```http
POST /api/v1/auth/logout
```

The endpoint must:

- Require an authenticated session.
- Perform antiforgery validation.
- Sign out the user.
- Clear the authentication cookie.

### 9.5 Registration endpoint

Suggested endpoint:

```http
POST /api/v1/auth/register
```

The endpoint answers `403` with `Accounts.RegistrationDisabled` unless registration is enabled.

### 9.6 Password change endpoint

Suggested endpoint:

```http
POST /api/v1/auth/change-password
```

The endpoint must require an authenticated session and validate the current password.

### 9.7 API error behavior

Use the error response contract defined in `API_SPECIFICATION.md`.

Authentication and authorization failures should use appropriate HTTP status codes.

Typical behavior:

| Situation | HTTP status |
|---|---|
| Missing authentication | 401 |
| Invalid credentials | 401 |
| Authenticated, not a member of the workspace | 404, indistinguishable from a missing workspace (D-35) |
| Authenticated member without the permission | 403 |
| Invalid request | 400 |
| Account temporarily locked | 401 or an explicitly documented authentication error response |
| Registration disabled | 403 or an appropriate documented application error |

Avoid exposing internal Identity implementation details.

## 10. Authorization Architecture

Authentication identifies the user.

Authorization determines what the user may do.

OpsPilot must enforce authorization at the application and resource access boundaries.

### 10.1 Authorization layers

Use multiple complementary controls:

1. Endpoint-level authentication requirements.
2. Application-level authorization checks.
3. Workspace membership validation.
4. Resource ownership validation.
5. Database constraints and scoped queries.

A frontend route guard is not an authorization boundary.

### 10.2 Workspace isolation

Every workspace-owned operation must verify that the authenticated user has access to the relevant workspace.

For example:

```text
Authenticated User
        |
        v
Workspace Membership Check
        |
        v
Resource Ownership Check
        |
        v
Application Operation
```

A valid resource ID is not proof of authorization.

### 10.3 Authorization in application use cases

Authorization should be implemented in a reusable application-level mechanism.

Possible abstractions:

- `ICurrentUser`
- `IWorkspaceAuthorizationService`
- `IResourceAuthorizationService`

The exact interfaces should follow `ARCHITECTURE.md` and `DEVELOPMENT_GUIDE.md`.

Avoid duplicating complex membership checks in every API endpoint.

API endpoints may enforce coarse access policies, while application use cases enforce resource-specific authorization.

### 10.4 Avoid insecure direct object references

Every operation involving a resource ID must verify that the resource belongs to an accessible workspace.

This applies to:

- Investigations.
- Evidence.
- Investigation results.
- Integrations.
- Background jobs.
- Audit events.
- Workspace settings.

Do not load an unrestricted resource by ID and rely on the frontend to prevent unauthorized access.

### 10.5 Background jobs

Background jobs must execute under an explicitly defined authorization context.

Persist the minimum required information, such as:

- Initiating user ID.
- Workspace ID.
- Job type.
- Relevant resource ID.

Before processing, validate that the job references valid resources within the intended workspace.

Do not assume that a job remains authorized merely because it was created by an authenticated request.

A job stores its initiating user. The Worker rechecks that user's access, including account and workspace deactivation, every time it claims the job. If access is gone, the job and its investigation are cancelled (D-37).

## 11. Workspace Roles

The MVP should use simple workspace-level roles.

Suggested roles:

| Role | Description |
|---|---|
| `Owner` | Full workspace control, including ownership-level operations |
| `Admin` | Manages workspace settings, members, and integrations |
| `Member` | Uses workspace functionality and manages permitted resources |
| `Viewer` | Read-only access to permitted workspace resources |

These roles are conceptual application roles.

They should not be confused with ASP.NET Core Identity's global user roles.

### 11.1 Role responsibilities

**Owner**
- Manage workspace settings.
- Manage members.
- Manage integrations.
- Manage investigations.
- Transfer ownership, if supported.
- Delete the workspace, subject to explicit safeguards.

**Admin**
- Manage workspace settings.
- Manage members, subject to owner restrictions.
- Manage integrations.
- Access workspace investigations.

**Member**
- Create and manage investigations.
- Access permitted integrations.
- View workspace resources.

**Viewer**
- Read permitted workspace information.
- View investigations and results.
- Cannot modify integrations or workspace settings.

The exact permissions must be finalized alongside the workspace membership implementation.

### 11.2 Permission model

Avoid scattering role-name checks throughout the application.

Prefer explicit permissions or authorization policies.

Conceptual permissions may include:

| Permission | Owner | Admin | Member | Viewer |
|---|---:|---:|---:|---:|
| View workspace | Yes | Yes | Yes | Yes |
| Manage workspace settings | Yes | Yes | No | No |
| Manage members and invitations (Owners: only an Owner) | Yes | Yes | No | No |
| View the audit events of the workspace | Yes | Yes | No | No |
| View the integration list (no addresses) | Yes | Yes | Yes | Yes |
| Manage and test integrations | Yes | Yes | No | No |
| View the AI provider list (no addresses) | Yes | Yes | Yes | Yes |
| Manage and test AI providers, give consent, choose the default | Yes | Yes | No | No |
| Switch AI analysis on or off | Yes | Yes | No | No |
| Let the AI ask for more evidence, or stop it | Yes | Yes | No | No |
| Analyze an investigation again, choose the main result | Yes | Yes | Yes | No |
| View AI results and what was sent | Yes | Yes | Yes | Yes |
| Create investigations | Yes | Yes | Yes | No |
| View investigations | Yes | Yes | Yes | Yes |
| Create and edit the RCA document of own investigations | Yes | Yes | Yes | No |
| Edit any RCA document, approve one | Yes | Yes | No | No |
| Cancel own investigation | Yes | Yes | Yes | No |
| Cancel any investigation | Yes | Yes | No | No |
| Delete workspace | Yes | No | No | No |

This matrix is decided (D-34).

Some permissions may need additional ownership or resource-level checks.

### 11.3 Role changes

Role changes must be authorized and validated.

Prevent:

- Unauthorized role escalation.
- Giving the role Owner by anyone who is not an Owner, or by an invitation.
- Removing the final workspace owner.
- Unauthorized ownership transfer.
- Modifying another workspace's membership.

A workspace can have several Owners. Membership changes in the site (API_SPECIFICATION §11.4) or with operator commands (§6.2). Losing the right to invite also deletes the invitations that the person sent. Changes that could remove an Owner take turns on the workspace row, so two at once cannot remove the last one.

## 12. ASP.NET Core Implementation Guidance

### 12.1 Identity integration

Use ASP.NET Core Identity with the existing PostgreSQL and EF Core infrastructure.

Keep Identity-specific implementation details within the appropriate infrastructure boundary.

The Application layer should not depend directly on Identity framework types.

### 12.2 Dependency injection

Register authentication and authorization through the API composition root.

Use shared abstractions where the Application layer needs information about the current user.

Do not create separate authentication implementations in API and Worker processes.

### 12.3 Middleware order

Configure middleware in the correct order.

Conceptually:

```csharp
app.UseRouting();

app.UseCors();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();
```

Antiforgery validation must be integrated into the relevant endpoint or filter pipeline.

The exact order should follow the ASP.NET Core version and selected application configuration.

### 12.4 Identity database tables

ASP.NET Core Identity introduces its own persistence requirements.

The implementation must account for:

- Users.
- Roles, if global roles are used.
- User claims.
- Role claims.
- User logins, if external login is added later.
- User tokens, where required.

Do not duplicate these tables with custom authentication tables without a clear reason.

Workspace membership remains a separate application concern.

## 13. Configuration

Authentication configuration should be centralized and validated at startup.

The settings and defaults are listed in `CONFIGURATION.md` §7.

### 13.1 Environment-specific behavior

**Development**
- Registration may be enabled.
- Local HTTP may be permitted through a development-only cookie configuration.
- There is no separate development sign-in: accounts are created with the operator commands and sign in like any other.

**Self-hosted**
- Registration must be configurable.
- HTTPS is required (ADR 0028). TLS may end at a trusted reverse proxy.
- Cookie security settings must reflect the actual deployment topology.
- Administrators must be able to provision users through a documented secure process.

**Hosted demo**
- Registration may be restricted.
- The shared demo account belongs to the demo workspace only.
- Demo access must not expose internal infrastructure.

Never run a reachable deployment as the Development environment: it allows sign-in over plain HTTP.

## 14. Frontend Authentication Flow

### 14.1 Application initialization

On application startup:

1. Request the current user endpoint.
2. If the session is valid, initialize authenticated application state.
3. If the session is invalid or absent, initialize anonymous state.
4. Handle unexpected API failures separately from authentication failures.

Do not treat every network error as an expired session.

### 14.2 Login flow

```mermaid
sequenceDiagram
    participant User
    participant Frontend
    participant API
    participant Identity

    User->>Frontend: Submit credentials
    Frontend->>API: POST /auth/login
    API->>Identity: Validate credentials
    Identity-->>API: Authentication result
    API-->>Frontend: Set authentication cookie
    Frontend->>API: GET /auth/me
    API-->>Frontend: Current user
    Frontend-->>User: Authenticated application
```

The browser must send cookies with authenticated API requests.

For same-origin deployments, use the standard browser credential behavior.

If cross-origin deployment is introduced, configure CORS and credential handling explicitly. Do not combine wildcard origins with credentialed requests.

### 14.3 Frontend state

Maintain a small authentication state model.

Suggested states:

- `initializing`
- `authenticated`
- `anonymous`
- `error`

Do not persist authentication state as proof of a valid session.

The backend remains authoritative.

### 14.4 Protected routes

Protected frontend routes should redirect anonymous users to the login page.

However, API endpoints must independently enforce authentication and authorization.

## 15. Security Requirements

The following requirements are mandatory.

### 15.1 Credential security

- Never store plaintext passwords.
- Never expose password hashes.
- Never log credentials.
- Never store authentication tokens in browser local storage.
- Use framework-managed password hashing.
- Protect authentication cookies.

### 15.2 Brute-force protection

Apply:

- Rate limiting to login endpoints.
- Account lockout or equivalent protection.
- Consistent authentication error responses.
- Monitoring of repeated failures.

Avoid permanent account lockout behavior that could allow attackers to deny service to legitimate users.

The lock is temporary (`CONFIGURATION.md` §7.1) and does not affect sessions that already exist. Someone who keeps guessing can still keep an account locked for browsers it has not used before.

A browser that has signed in to the account before is exempt: it holds a device cookie with a random key, valid for 90 days by default and for that account only. It has its own limit of wrong passwords, after which the account lock applies to it too. The device cookie never replaces the password. Reasons and limits: ADR 0038.

### 15.3 Session security

- Use secure cookies.
- Apply CSRF protection.
- Enforce session expiration.
- Support logout.
- Define session invalidation behavior after password changes and account disabling.

### 15.4 Authorization security

- Enforce workspace isolation server-side.
- Validate resource ownership.
- Prevent role escalation.
- Protect background jobs.
- Do not rely on client-side authorization.

### 15.5 Secret protection

Authentication-related secrets, including cookie protection keys, must be managed securely.

In multi-instance deployments, data protection keys must be persisted and shared appropriately so authentication cookies remain valid across instances.

Do not store production data protection keys in an ephemeral container filesystem.

For self-hosted deployments, document how operators persist and protect these keys. The key ring is persisted on a mounted volume and never in PostgreSQL; Data Protection is used for cookies only, not for integration credentials (`OPEN_DECISIONS.md` D-25).

### 15.6 Security headers

The API sends these headers with every answer, the site included (ADR 0041):

- `Content-Security-Policy`: only files and requests of the same address, no inline scripts or styles, no frames. `/scalar`, which exists in Development only, is excluded.
- `X-Content-Type-Options: nosniff`.
- `Referrer-Policy: no-referrer`.
- `Cache-Control: no-store` for everything below `/api`, so that no workspace data stays on the disk of a shared computer.
- `Strict-Transport-Security` when HTTPS is enforced.

## 16. Testing Strategy

Authentication and authorization require dedicated tests.

Follow `TESTING.md`.

### 16.1 Authentication tests

Test:

- Successful login.
- Invalid credentials.
- Disabled account.
- Locked account.
- Registration enabled.
- Registration disabled.
- Password change.
- Logout.
- Expired session.
- Invalid authentication cookie.
- Current user endpoint.
- Cookie security configuration.

### 16.2 Authorization tests

Test:

- Anonymous access to protected endpoints.
- Authenticated access to permitted resources.
- Access to another workspace's resources.
- Viewer restrictions.
- Member restrictions.
- Admin permissions.
- Owner-only operations.
- Unauthorized role changes.
- Final owner protection.

### 16.3 CSRF and session tests

Test:

- Missing antiforgery token.
- Invalid antiforgery token.
- Valid antiforgery token.
- Logout behavior.
- Session invalidation.
- Cookie configuration.

### 16.4 Integration tests

Use an isolated test database.

Verify that Identity and application workspace membership work together correctly.

Tests must not depend on external email infrastructure.

### 16.5 Security regression tests

Include regression tests for:

- User enumeration.
- Brute-force protection.
- Cross-workspace resource access.
- Privilege escalation.
- Credential leakage.
- Session handling errors.

## 17. Implementation Plan

Implement authentication incrementally.

### Phase 1: Identity foundation

- Add ASP.NET Core Identity.
- Integrate Identity persistence with PostgreSQL.
- Configure password hashing and password policy.
- Configure authentication cookies.
- Add authentication middleware.
- Add basic authentication tests.

### Phase 2: Authentication API

- Implement registration according to configuration.
- Implement login.
- Implement logout.
- Implement current user endpoint.
- Implement password change.
- Add antiforgery protection.
- Add rate limiting.

### Phase 3: Workspace authorization

- Implement current user abstraction.
- Implement workspace authorization service.
- Integrate membership checks.
- Add role and permission policies.
- Protect workspace-owned resources.
- Add cross-workspace isolation tests.

### Phase 4: Frontend authentication

- Implement login and registration pages.
- Implement application authentication initialization.
- Implement protected routes.
- Implement logout.
- Handle expired sessions.
- Add frontend tests.

### Phase 5: Deployment hardening

- Configure production cookie settings.
- Configure persistent data protection keys.
- Document user provisioning.
- Verify HTTPS behavior.
- Verify self-hosted authentication.
- Verify hosted demo isolation.

## 18. MVP Acceptance Criteria

Authentication is considered implemented when:

- [ ] Users can authenticate using the configured mechanism.
- [ ] Passwords are securely managed through ASP.NET Core Identity.
- [ ] Authentication cookies are configured securely.
- [ ] Logout invalidates the active session.
- [ ] Protected endpoints reject anonymous requests.
- [ ] The frontend can retrieve the current user.
- [ ] Registration follows deployment configuration.
- [ ] Workspace authorization is enforced server-side.
- [ ] Cross-workspace access is prevented.
- [ ] Workspace roles are enforced.
- [ ] CSRF protection is applied to relevant cookie-authenticated operations.
- [ ] Login rate limiting is configured.
- [ ] Authentication secrets are not exposed.
- [ ] Tests cover authentication and authorization behavior.
- [ ] Self-hosted deployments do not depend on OpsPilot Cloud.

## 19. Open Questions

Decided in Phase 2.5: registration is off by default and creates no workspace; a user can belong to several workspaces; roles are an enum stored as text; the session lifetime is configurable and capped; a password change ends the user's other sessions.

Still open:

1. Should email confirmation be mandatory? There is no email delivery yet.
2. Should self-service password reset be postponed until email delivery is implemented? Until then an operator resets it (§7.4).
3. Decided (D-49): the demo uses one shared account created in advance.
4. Should the API and frontend always be hosted under the same origin?

Do not introduce unnecessary complexity while these questions remain open.

## 20. Official References

### ASP.NET Core Identity

- Overview: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity
- Identity configuration: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration
- Identity API authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/introduction

### Authentication and Security

- ASP.NET Core authentication: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/
- ASP.NET Core authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/
- ASP.NET Core antiforgery: https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery
- ASP.NET Core rate limiting: https://learn.microsoft.com/en-us/aspnet/core/performance/rate-limit

### Data Protection

- ASP.NET Core Data Protection: https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/introduction
- Data Protection configuration: https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview

### Security Standards

- OWASP Authentication Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html
- OWASP Session Management Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html
- OWASP Authorization Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html
- OWASP CSRF Prevention Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html

---

## 21. Document Maintenance

Update this document when:

- Authentication mechanisms change.
- New identity providers are introduced.
- Workspace roles or permissions change.
- Session management behavior changes.
- Registration or account recovery workflows change.
- Security requirements change.

Keep this document consistent with `SECURITY.md`, `DATA_MODEL.md`, `API_SPECIFICATION.md`, and `CONFIGURATION.md`.
