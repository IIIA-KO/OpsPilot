# OpsPilot

AI-assisted incident investigation for engineering teams. An engineer opens an investigation; the Worker collects bounded, read-only evidence from the team's own Prometheus and Loki; an AI provider produces a structured, evidence-cited analysis. OpsPilot never changes the systems it observes.

**Status:** Phase 2 (persistence and jobs): investigations are stored in PostgreSQL and processed by the Worker through a PostgreSQL-backed job queue. Evidence collection and AI analysis arrive in Phases 4 and 5, so a job currently walks an investigation to `Completed` without doing either. See `docs/IMPLEMENTATION_PLAN.md`.

## Repository layout

```text
src/        OpsPilot.Domain, .Application, .Infrastructure, .Api, .Worker
tests/      OpsPilot.Domain.Tests, .Application.Tests, .Infrastructure.Tests, .Api.Tests,
            .Worker.Tests, .Architecture.Tests, .Testing (shared helpers)
frontend/   opspilot-web (React, TypeScript, Vite)
deploy/     docker/api.Dockerfile, docker/worker.Dockerfile
docs/       specifications, OPEN_DECISIONS.md, adr/
```

## Prerequisites

- .NET SDK 11.0.101 (pinned in `global.json`)
- Node 26 and pnpm (pinned in `frontend/opspilot-web/.nvmrc` and `package.json`)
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

Neither host migrates at startup: run `migrate` again after pulling new migrations. Instead of the environment variable, the Worker's connection string can live in user-secrets (read in Development only):

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<connection string>" --project src/OpsPilot.Worker
```

Job processing is tuned in the `BackgroundJobs` configuration section (for example `BackgroundJobs__MaximumConcurrentJobs`).

### Local authentication (Development only)

Real sign-in arrives with ASP.NET Core Identity in Phase 2.5. Until then, the Development environment can authenticate a configured user from the `X-OpsPilot-Dev-User` header. Configure users in `src/OpsPilot.Api/appsettings.Development.json` (git-ignored):

```json
{
  "Authentication": {
    "Development": {
      "Enabled": true,
      "Users": [
        { "Id": "<user guid>", "Workspaces": [ { "WorkspaceId": "<workspace guid>", "Role": "Owner" } ] }
      ]
    }
  }
}
```

Then call, for example, `GET /api/v1/workspaces/<workspace guid>/investigations` with that header. The OpenAPI document (`/openapi/v1.json`) and the Scalar UI (`/scalar`) are served in Development only. Enabling development authentication in any other environment stops the API at startup.

## Frontend

```bash
cd frontend/opspilot-web
pnpm install --frozen-lockfile
pnpm dev          # proxies /api and /health to http://localhost:8080
pnpm lint && pnpm typecheck && pnpm test && pnpm build
```

## Containers

```bash
export POSTGRES_PASSWORD=...              # required by every docker compose command in this project
docker compose up -d --build
docker compose ps -a                      # migrate "Exited (0)"; postgres, api and worker "healthy"
curl http://127.0.0.1:8080/health/live    # {"status":"Healthy","entries":{...}}
curl http://127.0.0.1:8080/health/ready   # 503 while the database is unreachable
docker compose down                       # add -v to also delete the database
```

The one-shot `migrate` service applies migrations; the API and Worker start only after it succeeds. The API is published on `127.0.0.1:8080`; PostgreSQL and the Worker's health endpoint are internal to the Compose network (`docker-compose.dev.yml` adds the PostgreSQL port). The application signs in as `opspilot`, which owns the database but is not a superuser. Containers run as Production, so `/api/v1` returns 401 there until real authentication exists. Never commit a `.env` file.

## Contributing

- Branches: short-lived `feature/…`, `fix/…`, `chore/…`, `docs/…` off `main` (`docs/DEVELOPMENT_GUIDE.md` §18, `docs/CI_CD.md` §5).
- Architecture rules: `docs/ARCHITECTURE.md` §6, enforced by `OpsPilot.Architecture.Tests`.
- Decisions: `docs/OPEN_DECISIONS.md` and `docs/adr/`.

## License

AGPL-3.0. See `LICENSE`.
