# OpsPilot

AI-assisted incident investigation for engineering teams. An engineer opens an investigation; the Worker collects bounded, read-only evidence from the team's own Prometheus and Loki; an AI provider produces a structured, evidence-cited analysis. OpsPilot never changes the systems it observes.

**Status:** Phase 0 (project foundation). No business functionality yet. See `docs/IMPLEMENTATION_PLAN.md`.

## Repository layout

```text
src/        OpsPilot.Domain, .Application, .Infrastructure, .Api, .Worker
tests/      OpsPilot.Architecture.Tests, OpsPilot.Api.Tests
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

Tests run on Microsoft.Testing.Platform (opt-in in `global.json`).

## Frontend

```bash
cd frontend/opspilot-web
pnpm install --frozen-lockfile
pnpm dev          # proxies /api and /health to http://localhost:8080
pnpm lint && pnpm typecheck && pnpm test && pnpm build
```

## Containers

```bash
docker compose up -d --build
docker compose ps                         # api and worker should be "healthy"
curl http://127.0.0.1:8080/health/live    # {"status":"Healthy"}
docker compose down
```

The API is published on `127.0.0.1:8080` only. The Worker's health endpoint is internal to the Compose network. Phase 0 needs no environment variables (see `.env.example`). Never commit a `.env` file.

## Contributing

- Branches: short-lived `feature/…`, `fix/…`, `chore/…`, `docs/…` off `main` (`docs/DEVELOPMENT_GUIDE.md` §18, `docs/CI_CD.md` §5).
- Architecture rules: `docs/ARCHITECTURE.md` §6, enforced by `OpsPilot.Architecture.Tests`.
- Decisions: `docs/OPEN_DECISIONS.md` and `docs/adr/`.

## License

AGPL-3.0. See `LICENSE`.
