# 0041. The API serves the site, and a setup code makes the first owner

- **Status:** Accepted, 2026-12-29. Implemented in Phase 6A
- **Related:** API_SPECIFICATION.md §10.7; AUTHENTICATION_DESIGN.md §6.2; DEPLOYMENT.md §7.9; D-48, D-76; ADR 0037

## Context

The site needs a place to live, and the sign-in cookie works best when the site and the API have one address. A new installation also needs its first owner. Whoever opens the site first must not become that owner, because the server may already be reachable by others.

## Decision

- **One container, one address.** The API image contains the built site and serves it. There is no CORS setting to get wrong and no further container to run. Where the hosted demo keeps the site is decided in Phase 8.
- **The API's own paths win.** The page is returned only for a `GET` or `HEAD` of a path without a file extension that no endpoint handles. A wrong address below `/api`, `/health`, `/openapi` or `/scalar` stays a `404`.
- **A strict content policy.** Scripts, styles, fonts and requests may come only from the same address, and no other site may show OpsPilot in a frame. Fonts are part of the site, so a browser contacts nobody else.
- **A one-time setup code.** The operator runs `create-setup-code` on the server and types the code into the setup page. It is random, valid for 24 hours and stored only as a hash. A new code replaces the old one.
- **Only while there is no workspace.** After the first workspace exists, no code works, and creating an owner by command deletes any code.
- **The API cannot make a code.** Only the Worker's commands can, so a flaw in the API cannot produce one.

## Alternatives considered

- **A separate web server container.** Rejected: one more part to run, update and connect, without a benefit for one server.
- **The first visitor becomes the owner.** Rejected: on a reachable server that may be a stranger.
- **Print the code in the log at every start.** Rejected: logs are copied to other systems and kept.

## Consequences

- A change of the site needs a new API image.
- `GET /api/v1/auth/setup` tells anyone whether the installation still waits for its owner. The code protects it, and attempts are limited per address.
- `create-owner` stays for installations without a browser.
