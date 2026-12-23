# 0028. Cookie authentication with server-side sessions

- **Status:** Accepted, 2026-12-22. Implemented in Phase 2.5
- **Related:** PROJECT_SPEC.md §3.1, §4; AUTHENTICATION_DESIGN.md §4.1, §8, §13.1; SECURITY.md §6.3; DEPLOYMENT.md §3.2; OPEN_DECISIONS.md D-25, D-36, D-40

## Context

D-40 chose ASP.NET Core Identity with cookies but did not record why, or why not JWT. The facts that decide it:

- The only client is a browser application, served from the same origin as the API.
- Customers host OpsPilot themselves. The first release is single-instance: one API and one PostgreSQL database.
- A signed-in user can read production telemetry, so a stolen or outdated login exposes sensitive data.
- Workspace membership is checked on the server for every request.

## Decision

- The browser signs in with an `HttpOnly`, `Secure`, `SameSite=Lax` cookie issued by the ASP.NET Core cookie handler. ASP.NET Core Identity stores the users and hashes the passwords.
- Sessions are stored in PostgreSQL. The cookie holds only a protected reference to the session, so deleting the session ends access even for a copied cookie.
- Logout deletes the current session. A password change deletes the user's other sessions and gives the current one a new key. Disabling an account deletes all of them.
- The cookie carries only a random session key, encrypted. The table stores its hash. Each request looks the session up, together with the user's active flag.
- The cookie handler's `ITicketStore` is not used: it keeps the old session key when a user signs in over a valid cookie, and it cannot report a refused session.
- A session ends after a period without use and at a fixed maximum age.
- Development uses the same sign-in. The earlier development-only header is removed, so there is no second way in to protect.
- Workspace roles are not stored in the session. They are read from the database on each request.
- HTTPS is required outside local development. TLS may end at a trusted reverse proxy.

## Alternatives considered

- **JWT in browser storage.** Rejected: injected script can copy the token and use it elsewhere.
- **JWT in an `HttpOnly` cookie.** Rejected: needs the same CSRF protection, and revoking a token before it expires needs server-side state anyway.
- **Self-contained Identity cookie (the default).** Less work and no session table. Rejected: a copied cookie can keep working after logout. Security-stamp checks run at an interval and act on all of a user's sessions, not one.

## Consequences

- State-changing requests need antiforgery tokens (D-36).
- Authenticated requests read the session from PostgreSQL, and expired sessions need cleanup.
- The Data Protection key ring must survive restarts (D-25), or every user is signed out.
- Self-hosting customers must set up HTTPS.
- Company SSO can be added later: OpenID Connect signs the user in, then OpsPilot issues the same cookie.
- Scripts and webhooks are not covered. If external API access is added, revocable API keys are the expected direction, as a separate scheme with its own decision.
- Reconsider this if several services must verify users independently, or if OpsPilot gains a central cloud API.
