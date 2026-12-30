# 0044. The public demo is a separate installation that refuses changes

- **Status:** Proposed, 2026-12-30. Built in Phase 7 from the owner's decisions D-24 and D-49 to D-51
- **Related:** DEMO_ENVIRONMENT.md; SECURITY.md §6.2, §9.0, §17.1; API_SPECIFICATION.md §5.4, §10.9, §11.7; CONFIGURATION.md §18.3; ADR 0023, 0037

## Context

Strangers should see OpsPilot at work without an account, on invented data. They share one account, every analysis costs money, and the same code runs at customers with real data.

## Decision

- **Demo mode is a setting of the whole installation** (`Demo:Enabled`, off by default) with its own Compose project and database. It is never one workspace beside real ones: `prepare-demo` refuses a database that has another workspace.
- **Changes are refused unless an endpoint allows them.** In demo mode the API answers 403 to every changing request, whatever the role. Five are allowed: demo sign-in, sign-out, starting an incident, investigating it, and creating its RCA document from the finished analysis. A new endpoint is refused until somebody marks it, and a test lists the five.
- **The visitor types nothing.** The server builds the investigation from the incident: fixed symptoms, time range and sources. So nobody can use the paid model for their own questions or leave text for other visitors.
- **One incident has one investigation.** All visitors of an incident get the same one, so its cost does not depend on the number of visitors. A daily limit counts from the audit events, which survive the cleanup.
- **One program plays the whole sample shop** and keeps the catalogue of six incidents. The API reaches it at an address from the deployment configuration and can only ask for the state and start an incident by its ID. This is the only system besides the database that the API itself calls outside of connection tests, and only in demo mode.
- **The normal protection stays.** The demo uses the ordinary allowlist with the names of its own Prometheus and Loki. Start-up fails when the allowlist holds more.
- **Every request counts against the address of the client**, also reading, because all visitors are one user. A session of the visitor ends when demo mode is turned off: without the gate it would be an ordinary member.
- **Old investigations are deleted after a day**, each when it reaches that age, instead of emptying everything at a fixed hour. An incident can be investigated for the same time, so it is never paid for twice. That does not interrupt a visitor. The cleanup does nothing unless the demo's operator owns the workspace and the database has no other one.
- **The operator sets up the AI with a command**, `set-demo-ai`, because the site refuses changes. The key comes from standard input and is stored encrypted, like every other.

## Alternatives considered

- **A read-only role instead of a gate.** Rejected: a Member may cancel, retry, analyze again and change the password. For one account shared by strangers each of these harms the others.
- **A list of refused endpoints.** Rejected: a forgotten endpoint would be open.
- **An account per visitor.** Rejected by the owner (D-49): more to build and clean up, and each visitor would cost an analysis.
- **Prepared answers without a model.** Rejected: the demo should show the real product.

## Consequences

- Visitors can create, read and download the RCA document, because it is built from the stored analysis without text from the visitor and without another AI call. They cannot edit, replace or approve it.
- Creating an investigation by hand, editing an RCA document and adding integrations can be read about in the demo, but not tried.
- Visitors wait: an incident needs about three minutes until there is enough data, and after it ends the shop needs a quiet time before the next one.
- Visitors see each other's incidents. SECURITY §6.2 asked for separation between visitors. It now asks that a visitor cannot enter data at all, so there is nothing to separate.
- One person can use up the daily number of investigations, or keep the shop busy, in about nine hours without reaching a limit. The cost stays capped, but others find the demo used up until the next day. Proposed: accept this for now. The alternative is a daily share per address.
- The state of the incident lives in the memory of the sample shop. A restart ends the incident; stored investigations stay.
- Prometheus and Loki of the demo are reached over plain HTTP inside its network. SECURITY §9.0 asks for HTTPS in the hosted demo. Phase 8 must decide this.
