# 0014. Conceal workspaces the caller cannot access

- **Status:** Accepted, 2026-12-21 (Phase 1)
- **Related:** API_SPECIFICATION.md §8.2; AUTHENTICATION_DESIGN.md §9.7, §10, §11.2; SECURITY.md; OPEN_DECISIONS.md D-34, D-35

## Context

AUTHENTICATION_DESIGN said 403 for unauthorized access; API_SPECIFICATION said 404 when concealing. Every workspace-scoped endpoint needs one answer.

## Decision

- A workspace the caller is not a member of returns `404 Workspaces.NotFound`, identical to a workspace that does not exist.
- A member without the permission for the operation gets `403 Workspaces.AccessDenied`. Permissions come from a role matrix (AUTH §11.2), not role-name checks.
- A resource ID from another workspace, requested under a workspace the caller can access, returns the resource's own `404` (for example `Investigations.NotFound`), because every repository query is scoped by workspace.
- One application helper, `WorkspaceAuthorization`, makes the choice, so changing the policy touches one place.

## Alternatives considered

- **403 everywhere.** Rejected: confirms that a workspace ID exists to anyone who guesses it.

## Consequences

- Each new workspace-scoped endpoint ships with an unauthenticated, a non-member and a foreign-resource test (D-18).
- The permission matrix is still an assumption until D-34 is decided with real authentication.
