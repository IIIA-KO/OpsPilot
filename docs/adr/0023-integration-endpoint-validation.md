# 0023. Checking the addresses users enter

- **Status:** Accepted, 2026-12-25. Implemented in Phase 3
- **Related:** SECURITY.md §9; OPEN_DECISIONS.md D-23, D-24; CONFIGURATION.md §14.4

## Context

An Owner or Admin types the address of their Prometheus, and the server connects to it. Without a check, they could make the server connect to its own database, to a cloud metadata service that hands out credentials, or to other machines on the network (SSRF).

## Decision

The check runs twice.

1. **When the address is saved:** only `http` and `https`, no user name or password in it, and no blocked IP address.
2. **When a connection opens:** the host name is looked up, every address found is checked, and the connection goes to a checked address, not to the name. A name that later points somewhere else is caught here.

- Loopback, link-local and cloud metadata addresses are always blocked.
- Private networks are blocked until the operator lists them in `Security:IntegrationEndpoints`, by network or by host name. No user can change this list.
- Redirects are never followed, and a system proxy is never used: both would connect to an address that was not checked.
- "Does not exist", "refused" and "blocked" give the same answer, so a test does not name internal hosts. The time a test takes can still differ, so this makes mapping a network harder, not impossible. Only an Owner or Admin can run a test, and tests are rate-limited.
- Changing the scheme, host or port of an integration that has credentials needs new credentials in the same request. Otherwise an Admin could point the address at their own server and receive the stored secret.

## Alternatives considered

- **Check only when saving.** Rejected: a DNS name can change afterwards.
- **Allow private networks in self-hosted mode.** Rejected: the database is on that network too.

## Consequences

- Most self-hosted installations must set the allowlist, because their Prometheus has a private address.
- Everything on an allowed network can be reached. A host name is narrower than a network.
- `localhost` never works. An API that runs outside Docker cannot use a Prometheus on the same machine through loopback.
