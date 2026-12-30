# 0044. The public demo is a separate installation that refuses changes

- **Status:** Accepted, 2026-12-30. Built in Phase 7 from the owner's decisions D-24 and D-49 to D-51. Changed in Phase 7.1 on the same day: the public demo shows recordings
- **Related:** DEMO_ENVIRONMENT.md; SECURITY.md §6.2, §9.0, §17.1; API_SPECIFICATION.md §5.4, §10.9, §11.7; CONFIGURATION.md §18.3; ADR 0023, 0037

## Context

Strangers should see OpsPilot at work without an account, on invented data. They share one account, every analysis costs the owner money, and the same code runs at customers with real data.

## Decision

- **Demo mode is a setting of the whole installation** (`Demo:Enabled`, off by default) with its own Compose project and database. It is never one workspace beside real ones: `prepare-demo` refuses a database that has another workspace.
- **Demo mode has two forms** (`Demo:Mode`). `Recorded`, the default, shows finished investigations and calls no AI, Prometheus, Loki or sample shop. `Live` plays the incidents and investigates them with the operator's own AI key. A public site uses `Recorded`.
- **A recording is a real investigation, not a written example.** `record-demo` exports a finished investigation of a live demo to a JSON file: the evidence, the analysis and the RCA document as they were stored. The AI's text is never edited. The site names the model and the date and shows what really happened beside it. The files are part of the program, so a recorded demo needs no other source.
- **A recording holds no accounts, credentials, jobs, audit events or AI settings.** The IDs of the workspace, the visitor and the two integrations are replaced by fixed ones, and `prepare-demo` puts in those of the new installation.
- **Loading replaces all recordings** each time `prepare-demo` runs, so a new version shows its own files. It refuses a database that was used by a live demo.
- **Changes are refused unless an endpoint allows them.** In demo mode the API answers 403 to every changing request, whatever the role. A recorded demo allows two: demo sign-in and sign-out. A live demo allows three more: starting an incident, investigating it, and creating its RCA document from the finished analysis. A new endpoint is refused until somebody marks it, and a test lists them.
- **The visitor types nothing.** In a live demo the server builds the investigation from the incident: fixed symptoms, time range and sources. So nobody can use the paid model for their own questions or leave text for other visitors.
- **One incident of a live demo has one investigation.** All visitors of an incident get the same one, so its cost does not depend on the number of visitors. A daily limit, 10 by default, counts from the audit events, which survive the cleanup.
- **One program plays the whole sample shop** and keeps the catalogue of six incidents. The API reaches it at an address from the deployment configuration and can only ask for the state and start an incident by its ID. This is the only system besides the database that the API itself calls outside of connection tests, and only in demo mode.
- **The normal protection stays.** The demo uses the ordinary allowlist with the names of its own Prometheus and Loki. Start-up fails when the allowlist holds more.
- **Every request counts against the address of the client**, also reading, because all visitors are one user. A session of the visitor ends when demo mode is turned off: without the gate it would be an ordinary member.
- **Old investigations of a live demo are deleted after a day**, each when it reaches that age, instead of emptying everything at a fixed hour. An incident can be investigated for the same time, so it is never paid for twice. That does not interrupt a visitor. The cleanup does nothing unless the demo's operator owns the workspace and the database has no other one.
- **The operator of a live demo sets up the AI with a command**, `set-demo-ai`, because the site refuses changes. The key comes from standard input and is stored encrypted, like every other.

## Alternatives considered

- **A read-only role instead of a gate.** Rejected: a Member may cancel, retry, analyze again and change the password. For one account shared by strangers each of these harms the others.
- **A list of refused endpoints.** Rejected: a forgotten endpoint would be open.
- **An account per visitor.** Rejected by the owner (D-49): more to build and clean up, and each visitor would cost an analysis.
- **Only a live demo.** This was the first version. Rejected by the owner: up to 40 investigations a day are too expensive for a public site, and visitors wait three minutes.
- **Written examples instead of recordings.** Rejected: the demo should show what the product really does, including its mistakes.
- **Recordings as database dumps or SQL files.** Rejected: they would need a second way to load data, and they hold the IDs of one installation.
- **Playing a recording step by step as if it ran now.** Rejected: it would pretend that something is being analyzed.

## Consequences

- A recorded demo costs no AI calls and needs only PostgreSQL, the API and the Worker. Recording six incidents costs six analyses once, and again when the owner wants newer ones.
- The rows of a recording must fit the database schema. A test loads every file, so a migration that breaks one fails the build. Then the file is recorded again or converted.
- A visitor of a recorded demo cannot try to start an investigation. The page says so and names the live demo.
- In a live demo, visitors can create, read and download the RCA document, because it is built from the stored analysis without text from the visitor and without another AI call. They cannot edit, replace or approve it.
- Creating an investigation by hand, editing an RCA document and adding integrations can be read about in the demo, but not tried.
- Visitors of a live demo wait: an incident needs about three minutes until there is enough data, and after it ends the shop needs a quiet time before the next one.
- Visitors see each other's incidents. SECURITY §6.2 asked for separation between visitors. It now asks that a visitor cannot enter data at all, so there is nothing to separate.
- One person can use up the daily number of investigations of a live demo, or keep its shop busy. The cost stays capped, but others find the demo used up until the next day. This is accepted, because a public site uses recordings.
- In a live demo the state of the incident lives in the memory of the sample shop. A restart ends the incident; stored investigations stay.
- Prometheus and Loki of the demo are reached over plain HTTP inside its network. SECURITY §9.0 asks for HTTPS in the hosted demo. A recorded demo has neither, so this matters only if a live demo is ever hosted.
