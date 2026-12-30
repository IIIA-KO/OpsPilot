# OpsPilot

AI-assisted incident investigation for engineering teams. An engineer opens an investigation; the Worker collects bounded, read-only evidence from the team's own Prometheus and Loki; an AI provider produces a structured, evidence-cited analysis. OpsPilot never changes the systems it observes.

**Status:** Phase 7.2 (the website and the user documentation). Users sign in, connect a Prometheus and a Loki, and open an investigation. The Worker collects redacted, read-only evidence. If the workspace has switched it on, an AI provider of your choice then drafts a root cause analysis that cites this evidence. You can let several providers analyze the same evidence and compare the results. Your team turns the result into an RCA document, approves it and downloads it. See `docs/IMPLEMENTATION_PLAN.md`.

## Repository layout

```text
src/        OpsPilot.Domain, .Application, .Infrastructure, .Api, .Worker,
            .Integrations.Abstractions, .Integrations.Prometheus, .Integrations.Loki,
            .AI.Abstractions, .AI.OpenAICompatible, .AI.Anthropic
tests/      OpsPilot.Domain.Tests, .Application.Tests, .Infrastructure.Tests, .Api.Tests,
            .Worker.Tests, .Integrations.Tests, .AI.Tests, .Architecture.Tests, .Testing (shared helpers)
frontend/   opspilot-web (React, TypeScript, Vite), opspilot-site (website and user documentation, Astro)
deploy/     docker/api.Dockerfile, docker/worker.Dockerfile, demo/ (synthetic telemetry)
docs/       specifications, OPEN_DECISIONS.md, adr/
```

## Prerequisites

- .NET SDK 11.0.101 (pinned in `global.json`)
- Node 26 and pnpm (pinned in the `.nvmrc` and `package.json` of each folder in `frontend/`)
- Docker with Compose v2

## Backend

```bash
dotnet build OpsPilot.slnx
dotnet test OpsPilot.slnx
```

Tests run on Microsoft.Testing.Platform (opt-in in `global.json`). Database tests start PostgreSQL with Testcontainers, so Docker must be running.

### Run locally

PostgreSQL runs in Docker, the API and Worker on the host. The database password has no default; use one without `;` or quotes, and keep it for as long as you keep the database volume.

```bash
export POSTGRES_PASSWORD="$(openssl rand -hex 24)"   # first time only; reuse the same value later
export POSTGRES_PORT=5432                             # change it if 5432 is taken
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d --wait postgres

export ConnectionStrings__DefaultConnection="Host=127.0.0.1;Port=$POSTGRES_PORT;Database=opspilot;Username=opspilot;Password=$POSTGRES_PASSWORD"
dotnet run --project src/OpsPilot.Worker -- migrate

# Each in its own terminal, with the same ConnectionStrings__DefaultConnection
DOTNET_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:8081 dotnet run --project src/OpsPilot.Worker
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:8080 dotnet run --project src/OpsPilot.Api
```

In Development, the API and Worker apply pending migrations when they start, so `migrate` is only needed here if you create an account before the first start. In any other environment they never migrate: run `migrate` as its own step. Instead of the environment variable, the Worker's connection string can live in user-secrets (read in Development only):

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<connection string>" --project src/OpsPilot.Worker
```

Job processing is tuned in the `BackgroundJobs` configuration section (for example `BackgroundJobs__MaximumConcurrentJobs`).

### Accounts and signing in

Registration is off by default. The first owner comes from the setup page (see [Containers](#containers)) or from a command. It asks for the password; the password is never an argument. Run it with the same `ConnectionStrings__DefaultConnection` as `migrate`:

```bash
dotnet run --project src/OpsPilot.Worker -- create-owner --email you@example.com --name "Your Name" --workspace "My team"
dotnet run --project src/OpsPilot.Worker -- add-user --email new@example.com --name "New Person" --workspace my-team --role Member
dotnet run --project src/OpsPilot.Worker -- add-member --email you@example.com --workspace other-team --role Admin
dotnet run --project src/OpsPilot.Worker -- change-role --email new@example.com --workspace my-team --role Viewer
dotnet run --project src/OpsPilot.Worker -- remove-member --email new@example.com --workspace my-team
dotnet run --project src/OpsPilot.Worker -- disable-user --email old@example.com
dotnet run --project src/OpsPilot.Worker -- enable-user --email old@example.com
dotnet run --project src/OpsPilot.Worker -- reset-password --email you@example.com
```

Signing in from a script (Development, plain HTTP):

```bash
API=http://localhost:8080/api/v1
token() { curl -s -b cookies.txt -c cookies.txt $API/auth/antiforgery | sed 's/.*"token":"\([^"]*\)".*/\1/'; }

read -rs PASSWORD
printf '{"email":"you@example.com","password":"%s"}' "$PASSWORD" |
  curl -s -b cookies.txt -c cookies.txt -H "X-CSRF-TOKEN: $(token)" -H 'Content-Type: application/json' -d @- $API/auth/login
curl -s -b cookies.txt $API/auth/me
```

Every `POST` needs an `X-CSRF-TOKEN` header. Fetch a new token after signing in or out. Delete `cookies.txt` when you are done: it signs in as you. The OpenAPI document (`/openapi/v1.json`) and the Scalar UI (`/scalar`) are served in Development only.

## Frontend

```bash
cd frontend/opspilot-web
pnpm install --frozen-lockfile
pnpm dev          # proxies /api and /health to http://localhost:8080
pnpm lint && pnpm typecheck && pnpm test && pnpm build
./e2e/run.sh      # browser tests with Chrome and Docker, in a separate copy that is removed afterwards
./e2e/run.sh demo      # the same for the recorded demo
./e2e/run.sh demo-live # the same for the live demo
```

The API image contains the built site. `pnpm dev` is only for working on it.

### Website and user documentation

The landing page and the guide for people who install OpsPilot are a static site of their own (`docs/adr/0045-website-and-user-documentation.md`). Change the guide whenever a command, a setting or a label in the application changes.

```bash
cd frontend/opspilot-site
pnpm install --frozen-lockfile
pnpm --dir ../opspilot-web install --frozen-lockfile  # the demo is the application itself
pnpm dev                                           # http://localhost:4321
pnpm typecheck && pnpm format:check && pnpm build  # writes dist/
pnpm e2e                                           # checks the built pages in Chrome
```

`/demo/` is OpsPilot itself, answering from recorded investigations without a server. The build reads two optional settings: `SITE_URL` (the address of the website) and `SOURCE_URL` (the public repository). While one is empty, the pages show no link to it.

## Containers

`./setup.sh` starts everything on your computer with the sample shop and prints the setup code for the first account. `./setup.sh help` lists its other commands. The same by hand:

```bash
cp .env.example .env                      # first time only; then set POSTGRES_PASSWORD in .env
mkdir -p secrets && chmod 700 secrets && openssl rand -base64 32 > secrets/credential_encryption_key   # first time only
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d --build
docker compose ps -a                      # migrate "Exited (0)"; postgres, api and worker "healthy"
curl http://127.0.0.1:8080/health/live    # {"status":"Healthy","entries":{...}}
curl http://127.0.0.1:8080/health/ready   # 503 while the database is unreachable or not migrated
docker compose run --rm migrate create-setup-code
docker compose down                       # add -v to also delete the database and the cookie keys
```

Open <http://localhost:8080>, enter the setup code and create your account. The page then shows what is left to do: connect Prometheus or Loki, and an AI provider if you want one. `create-owner` creates the first account without a browser.

The one-shot `migrate` service applies migrations; the API and Worker start only after it succeeds. The API is published on `127.0.0.1:8080`; PostgreSQL and the Worker's health endpoint are internal to the Compose network (`docker-compose.dev.yml` adds the PostgreSQL port). The application signs in as `opspilot`, which owns the database but is not a superuser. `docker-compose.dev.yml` runs the API as Development, which allows sign-in over plain HTTP. Without that file the API runs as Production and refuses plain HTTP: put an HTTPS reverse proxy in front of it (`docs/DEPLOYMENT.md` §7.7). Never commit a `.env` file or the `secrets` folder. The key in `secrets` encrypts integration credentials and AI keys: back it up, because without it they cannot be read.

### Prometheus and Loki with sample data

```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml --profile demo up -d --build
```

The `demo` profile adds Prometheus, Loki and a sample shop that produces invented traffic for six services. Add two integrations with the base URLs `http://prometheus:9090` and `http://loki:3100` and no credentials. To look at the data yourself, open <http://localhost:9090>; Loki answers on `http://localhost:3100`.

The shop works normally until you start one of its six incidents. Wait about three minutes, then investigate that time range:

```bash
curl -s http://localhost:8090/incidents            # the incidents and what is happening now
curl -X POST http://localhost:8090/incidents/database-timeout/start
curl -X POST http://localhost:8090/incidents/stop
```

These are the names inside the Compose network. `localhost` never works as a base URL, so an API started with `dotnet run` cannot use them (`docs/adr/0023-integration-endpoint-validation.md`).

For your own Prometheus on a private address, list its host name or network in `Security__IntegrationEndpoints__AllowedHosts__0` or `Security__IntegrationEndpoints__AllowedNetworks__0`. These settings, and `Security__CredentialEncryption__Key`, must be the same for the API and the Worker: the API tests the connection, the Worker collects the evidence. Set them yourself when you start the two with `dotnet run`.

### The demo on your computer

```bash
docker compose -f docker-compose.yml -f docker-compose.demo.yml up -d --build
```

Open <http://localhost:8081> and choose "Try the demo". You see investigations of a sample shop that OpsPilot made earlier with a real AI model. It needs no AI key, and nothing calls an AI.

To break the shop yourself and have it investigated with your own AI key, start the live demo and open <http://localhost:8082>:

```bash
docker compose -f docker-compose.yml -f docker-compose.demo-live.yml up -d --build
docker compose -f docker-compose.yml -f docker-compose.demo-live.yml run --rm prepare-demo set-demo-ai --type Anthropic --model MODEL_NAME
```

You can start one of six incidents and have it investigated, and change nothing else (`docs/DEMO_ENVIRONMENT.md`). The second command asks for an AI key; without it there is evidence but no analysis. Both demos are separate installations with their own database, so they do not touch yours.

Browsers share cookies between ports of `localhost`, so signing in to the demo signs you out of your own installation on port 8080. Use a private window for one of them.

### AI analysis

Without an AI provider OpsPilot collects evidence and stops there. An Owner or Admin sets one up under "AI settings", because the redacted evidence is sent to it. The same through the API, where all paths start with `/api/v1/workspaces/{workspaceId}`:

```http
POST /ai-providers
{ "name": "Claude", "provider": "anthropic", "model": "MODEL_NAME", "apiKey": "YOUR_KEY" }

POST /ai-providers/{providerId}/test

PUT /ai-providers/{providerId}/consent
{ "allowed": true, "baseUrl": "https://api.anthropic.com" }

PUT /ai-settings
{ "analysisEnabled": true, "defaultProviderId": "PROVIDER_ID" }
```

OpenAI, Gemini, Ollama and similar servers use `"provider": "openai-compatible"` and need a `baseUrl`. `.env.example` explains how to allow a model on your own machine.

To compare, `POST .../investigations/{id}/analysis-runs` with another `providerId` analyzes the stored evidence of a completed investigation again, and `GET .../investigations/{id}/results` lists the results side by side.

The AI can also follow a lead: with `{ "evidenceRequestsEnabled": true }` in `PUT /ai-settings` it may ask for a few more metrics or logs before it writes the report. OpsPilot checks every request, collects read-only and stores what was asked (`GET .../investigations/{id}/evidence-requests`). This also sends redacted log lines that are not errors to the provider, and costs up to two more calls.

`GET .../investigations/{id}/result` returns the analysis and the RCA draft, `GET .../investigations/{id}/ai-requests` what was sent. `docs/AI_EVALUATION.md` lists the tested models.

## Contributing

- Branches: short-lived `feature/…`, `fix/…`, `chore/…`, `docs/…` off `main` (`docs/DEVELOPMENT_GUIDE.md` §18, `docs/CI_CD.md` §5).
- Architecture rules: `docs/ARCHITECTURE.md` §6, enforced by `OpsPilot.Architecture.Tests`.
- Decisions: `docs/OPEN_DECISIONS.md` and `docs/adr/`.

## License

AGPL-3.0. See `LICENSE`.
