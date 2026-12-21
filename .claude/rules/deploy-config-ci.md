---
paths:
  - "deploy/**"
  - ".github/**"
  - "**/Dockerfile*"
  - "**/*.Dockerfile"
  - "**/docker-compose*.yml"
  - "**/compose*.yml"
  - "**/appsettings*.json"
  - "**/.env*"
  - "global.json"
  - ".nvmrc"
---

# Deployment, configuration and CI

Sources: `docs/DEPLOYMENT.md`, `CONFIGURATION.md`, `CI_CD.md`, `DEMO_ENVIRONMENT.md`. YAML, Compose and Terraform samples in these documents are templates, not contracts.

Configuration
- Strongly typed options per section (CONFIGURATION §5), validated at startup; a missing security-critical setting fails closed with a message that names the setting, never its value.
- Environment variables use `Section__Key`. Development, demo and self-hosted differ by configuration only, not by code paths.
- Secrets: User Secrets in development, Docker secrets/files for self-hosted, AWS Secrets Manager for the demo. Never in Git, images, `appsettings*.json` or Compose files. `.env.example` holds placeholders only.

Containers and Compose
- API and Worker are separate images and services from one codebase. Dockerfiles live in `deploy/docker/` (api, worker) and `deploy/demo/<service>/` (D-06 decided). Pin base images; run as non-root; include health checks (Worker: internal `/health/live` and `/health/ready`, port not published; D-07 decided).
- Compose: do not publish Prometheus, Loki or Grafana ports by default; Prometheus, Loki, Grafana and the synthetic generator go behind the `demo` profile (D-05 decided; ports: D-52 decided). Pin every image to an exact tag, never `latest` (D-52). Migrations are an explicit step, never raced at startup.

AWS and Terraform (hosted demo)
- ECS Fargate, private RDS, Secrets Manager, CloudWatch; no long-lived access keys. Synthetic telemetry only; the demo accepts no customer endpoints or credentials.
- Never run `terraform apply` or `destroy`, create AWS resources or deploy without explicit approval. Topology and monthly cost are open (D-47): give a cost estimate before proposing always-on resources.

CI (GitHub Actions)
- Least-privilege `permissions` (`contents: read`; `id-token: write` only on jobs that assume an AWS role via OIDC). Pin actions by full commit SHA with a version comment (D-56 decided). Never use `pull_request_target` on untrusted code.
- PR gate: format check, Release build, unit, architecture and integration tests, migration apply on a fresh database, frontend lint/typecheck/test/build.
- No paid AI calls in CI by default.
