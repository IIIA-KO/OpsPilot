
# CI/CD Design

## 1. Purpose

This document defines the Continuous Integration and Continuous Deployment (CI/CD) strategy for OpsPilot.

It describes how code changes are validated, built, packaged, and deployed across development, testing, staging, and production-like environments.

The CI/CD pipeline must provide:

- Automated code quality checks.
- Automated backend and frontend testing.
- Reproducible application builds.
- Docker image creation and validation.
- Dependency and container security scanning.
- Controlled deployment to AWS.
- Reliable deployment and rollback procedures.
- Minimal exposure of deployment credentials.

The pipeline should be practical for a solo developer while following engineering practices expected in a production-oriented software project.

This document complements:

- `PROJECT_SPEC.md`
- `ARCHITECTURE.md`
- `IMPLEMENTATION_PLAN.md`
- `DEPLOYMENT.md`
- `SECURITY.md`
- `TESTING.md`
- `DEVELOPMENT_GUIDE.md`
- `CONFIGURATION.md`

## 2. CI/CD Principles

### 2.1 Automation first

Every change merged into the main branch must pass automated validation.

Manual testing remains useful but must not replace repeatable automated checks.

### 2.2 Fail fast

Cheap validation steps should execute before expensive operations.

Examples:

- Formatting checks before integration tests.
- Compilation before container builds.
- Unit tests before end-to-end tests.
- Security checks before deployment.

### 2.3 Reproducible builds

The same source revision should produce identifiable build artifacts.

Builds should use:

- Locked or centrally managed dependency versions.
- Pinned major toolchain versions.
- Deterministic build settings where practical.
- Versioned Docker images.
- Immutable image tags for deployment.

### 2.4 Environment separation

Development, CI, staging, and production-like environments must remain logically separated.

CI must not require production credentials to build and test the application.

### 2.5 Least privilege

GitHub Actions workflows should receive only the permissions required for their specific tasks.

Avoid long-lived cloud credentials whenever short-lived identity federation is available.

### 2.6 Deployment safety

Deployment must be explicit, observable, and recoverable.

A successful build does not automatically mean that the application is safe to deploy.

### 2.7 Cost awareness

The pipeline should avoid unnecessary cloud resources and expensive external service calls.

Use local containers, test doubles, and synthetic data for routine testing.

## 3. CI/CD Technology Stack

Recommended technologies:

| Area | Technology |
|---|---|
| Source control | GitHub |
| CI/CD automation | GitHub Actions |
| Backend build | .NET SDK |
| Backend tests | xUnit |
| Frontend build | Node.js and Vite |
| Frontend tests | Vitest |
| E2E tests | Playwright |
| Database integration tests | Testcontainers |
| Containerization | Docker |
| Container registry | Amazon ECR |
| Cloud deployment | Amazon ECS Fargate |
| Infrastructure as Code | Terraform |
| AWS authentication | GitHub Actions OIDC |
| Application monitoring | CloudWatch |
| Dependency scanning | Dependabot |
| Code scanning | GitHub CodeQL |
| Container scanning | Trivy or an AWS-native scanning solution |

The exact tool versions must be selected and pinned during implementation.

Do not introduce multiple tools that solve the same problem without a concrete reason.

## 4. Environments

OpsPilot should use a small number of clearly separated environments.

### 4.1 Local development

Purpose:

- Feature development.
- Debugging.
- Manual verification.
- Local integration testing.

Characteristics:

- Runs through Docker Compose and local development tools.
- Uses a local PostgreSQL instance.
- Uses synthetic telemetry.
- Uses local Prometheus and Loki instances.
- Does not require AWS credentials.
- May use a development AI provider configuration.

### 4.2 CI environment

Purpose:

- Automated validation of pull requests.
- Build verification.
- Automated tests.
- Security checks.

Characteristics:

- Ephemeral GitHub-hosted runners.
- Isolated databases and containers.
- Synthetic data.
- No production credentials.
- No persistent application state.
- No customer telemetry.

### 4.3 Staging environment

Purpose:

- Validate release candidates.
- Test deployment behavior.
- Verify AWS infrastructure.
- Perform smoke and end-to-end tests.

Characteristics:

- Runs in AWS.
- Uses isolated resources.
- Uses synthetic telemetry only.
- Uses non-production credentials.
- Mirrors the production-like deployment topology where practical.

For a solo developer, staging may initially be a temporary deployment rather than an always-running environment.

### 4.4 Hosted demo environment

Purpose:

- Provide a publicly accessible demonstration of OpsPilot.
- Demonstrate application functionality to recruiters and technical reviewers.
- Validate the production deployment workflow.

Characteristics:

- Runs on AWS.
- Uses synthetic telemetry.
- Does not accept customer observability credentials.
- Does not connect to customer infrastructure.
- Has resource and request limits.
- Has monitoring and cost controls.

The hosted demo must not become a backdoor into the self-hosted customer deployment model.

### 4.5 Environment promotion

The intended flow is:

```text
Feature Branch
      |
      v
Pull Request
      |
      v
CI Validation
      |
      v
Main Branch
      |
      v
Build Immutable Artifacts
      |
      v
Staging Deployment
      |
      v
Smoke Tests
      |
      v
Manual Approval
      |
      v
Hosted Demo Deployment
```

For the initial MVP, staging and hosted demo may share infrastructure only if their application data, configuration, and access controls remain appropriately separated.

## 5. Repository and Branch Strategy

Use a lightweight Git workflow.

### 5.1 Main branch

`main` represents the latest validated application state.

Rules:

- Protect the branch.
- Require successful CI checks.
- Require pull request review where practical.
- Prevent force pushes.
- Prevent accidental deletion.
- Do not commit credentials or environment-specific secrets.

For a solo-maintained repository, formal review requirements may be relaxed while retaining automated checks.

### 5.2 Feature branches

Use short-lived branches for individual changes.

Suggested naming:

```text
feature/investigation-creation
feature/prometheus-integration
feature/authentication
fix/workspace-authorization
fix/job-lease-expiration
refactor/integration-contracts
docs/deployment-guide
```

### 5.3 Pull requests

Every non-trivial change should be submitted through a pull request.

A pull request should describe:

- What changed.
- Why it changed.
- Which application areas are affected.
- How it was tested.
- Whether configuration or database migrations are required.
- Whether security implications were introduced.

### 5.4 Commit conventions

Use clear commit messages.

Suggested format:

```text
type(scope): description
```

Examples:

```text
feat(investigations): add investigation creation
fix(auth): enforce workspace membership checks
test(integrations): add Loki contract tests
refactor(jobs): improve lease recovery
docs(deployment): document AWS configuration
```

Conventional Commits may be adopted if automated release versioning becomes useful.

Do not introduce complex release automation solely to enforce commit formatting.

## 6. CI Pipeline Architecture

The CI pipeline should be divided into logical jobs.

Suggested workflow structure:

```text
.github/workflows/
├── ci.yml
├── codeql.yml
├── dependency-review.yml
├── docker.yml
├── deploy-staging.yml
├── deploy-demo.yml
└── scheduled-maintenance.yml
```

Not every workflow needs to exist from the first commit.

Start with a single CI workflow and split it when the pipeline becomes difficult to maintain.

### 6.1 Pull request pipeline

The pull request pipeline should validate:

1. Repository and workflow configuration.
2. Backend formatting.
3. Backend compilation.
4. Backend unit tests.
5. Frontend dependency installation.
6. Frontend linting and type checking.
7. Frontend unit tests.
8. Frontend production build.
9. Architecture tests.
10. Relevant integration tests.
11. Security and dependency checks.

### 6.2 Main branch pipeline

After changes are merged into `main`:

- Run required validation.
- Build application artifacts.
- Build Docker images.
- Scan images.
- Publish immutable images when appropriate.
- Make the revision eligible for deployment.

Avoid rebuilding different application binaries for each environment.

Promote the same tested artifact through environments whenever practical.

## 7. Backend CI

### 7.1 SDK setup

Use the repository's `global.json` to determine the .NET SDK version.

The workflow should install the required SDK and use the repository's centralized package management configuration.

Example:

```yaml
- name: Setup .NET
  uses: actions/setup-dotnet@v4
  with:
    global-json-file: global.json
```

Real workflow files pin every GitHub Action to a full-length commit SHA, with the version in a trailing comment (for example `uses: actions/checkout@<sha> # v4.x.y`). The `@v4`-style tags in this document are illustrative only (decided 2026-12-20, `OPEN_DECISIONS.md` D-56).

### 7.2 Restore

Restore dependencies using the solution or repository-level build configuration.

Example:

```bash
dotnet restore
```

Use package lock files and locked restore where supported and appropriate.

### 7.3 Formatting

Verify code formatting:

```bash
dotnet format --verify-no-changes
```

Formatting checks should use the same conventions as local development.

### 7.4 Build

Build the backend in Release configuration:

```bash
dotnet build \
  --configuration Release \
  --no-restore
```

The build must fail on compilation errors and configured warnings treated as errors.

### 7.5 Unit tests

Run unit tests:

Tests are grouped by project, not by traits (decided 2026-12-20, `OPEN_DECISIONS.md` D-13). Fast tests with no Docker dependency run first:

```bash
dotnet test tests/OpsPilot.Domain.Tests --configuration Release --no-build
dotnet test tests/OpsPilot.Application.Tests --configuration Release --no-build
dotnet test tests/OpsPilot.Architecture.Tests --configuration Release --no-build
dotnet test tests/OpsPilot.Demo.Tests --configuration Release --no-build
```

Run only the projects that exist. A project that needs Docker or Testcontainers belongs to the integration group below, never to this one.

### 7.6 Integration tests

Integration tests may require:

- PostgreSQL.
- Prometheus.
- Loki.
- WireMock.Net.
- Testcontainers.

Use isolated resources.

Do not connect CI tests to staging or production databases.

Example:

```bash
dotnet test tests/OpsPilot.Infrastructure.Tests --configuration Release --no-build
dotnet test tests/OpsPilot.Api.Tests --configuration Release --no-build
```

Tests requiring Docker must run only on runners that support Docker.

### 7.7 Architecture tests

Run architecture tests to verify:

- Domain layer independence.
- Application layer dependency boundaries.
- Infrastructure implementation boundaries.
- API and Worker composition responsibilities.

Architecture tests should be part of the regular CI pipeline.

### 7.8 Test results

Publish test results and useful diagnostics.

The workflow should preserve:

- Failed test information.
- Test summaries.
- Coverage reports.
- Relevant logs.

Do not publish secrets or sensitive test data in artifacts.

## 8. Frontend CI

### 8.1 Node.js setup

Use Node.js 26 and pnpm (decided 2026-12-20, `OPEN_DECISIONS.md` D-10). The Node version is pinned in `frontend/opspilot-web/.nvmrc`; the pnpm version is pinned by the `packageManager` field in `frontend/opspilot-web/package.json`.

Example:

```yaml
- name: Setup pnpm
  uses: pnpm/action-setup@v4
  with:
    package_json_file: frontend/opspilot-web/package.json

- name: Setup Node.js
  uses: actions/setup-node@v4
  with:
    node-version-file: frontend/opspilot-web/.nvmrc
    cache: pnpm
    cache-dependency-path: frontend/opspilot-web/pnpm-lock.yaml
```

The `.nvmrc` file and `pnpm-lock.yaml` must be committed.

### 8.2 Dependency installation

Use reproducible dependency installation:

```bash
pnpm install --frozen-lockfile
```

Never let CI change the lock file.

### 8.3 Linting

Run the configured lint command:

```bash
pnpm run lint
```

### 8.4 Type checking

Run TypeScript checks:

```bash
pnpm run typecheck
```

### 8.5 Unit tests

Run frontend tests:

```bash
pnpm run test --run
```

### 8.6 Production build

Build the frontend:

```bash
pnpm run build
```

The build must fail on TypeScript or bundling errors.

### 8.7 E2E tests

Run Playwright tests for critical user workflows.

E2E tests should execute against an isolated test deployment or a local application stack.

Do not make the CI pipeline dependent on the public demo being available.

E2E tests may run in a separate workflow or after the core CI jobs, depending on execution cost.

## 9. Database Migrations in CI

Database migrations must be validated before deployment.

### 9.1 Migration checks

CI should verify that:

- Migrations compile.
- Migration history is consistent.
- A clean database can be created.
- All migrations apply successfully.
- The resulting schema supports application integration tests.

### 9.2 Fresh database validation

At least one CI job should create a fresh PostgreSQL database and apply all migrations.

This detects problems that may not appear when using an existing local database.

### 9.3 Migration review

Database migrations must be reviewed as part of the pull request.

Pay particular attention to:

- Data deletion.
- Column type changes.
- Non-nullable column additions.
- Index creation.
- Foreign key changes.
- Large table operations.
- Workspace isolation constraints.

Do not automatically deploy destructive schema changes.

### 9.4 Migration execution

For production-like environments, migrations should be executed through a controlled deployment step.

The API and Worker should not independently race to apply migrations during startup.

Prefer a dedicated migration job or an explicit deployment migration step.

The migration process must have appropriate database permissions and logging.

## 10. Docker Image Pipeline

OpsPilot should produce separate container images for:

- API.
- Worker.
- Frontend, if deployed as a separate container.

PostgreSQL, Prometheus, and Loki are external infrastructure dependencies and should not be bundled into application images.

### 10.1 Image build

Build images using multi-stage Dockerfiles.

Requirements:

- Use official, trusted base images.
- Pin base image versions.
- Build from a clean source revision.
- Exclude development-only dependencies from runtime images where practical.
- Run as a non-root user.
- Avoid including secrets.
- Keep image layers reasonably small.
- Include health checks where appropriate.

### 10.2 Image tags

Use immutable image identifiers.

Recommended tags:

```text
opspilot-api:<git-sha>
opspilot-worker:<git-sha>
opspilot-web:<git-sha>
```

Additional tags may include:

```text
opspilot-api:latest
opspilot-api:v0.1.0
```

Mutable tags such as `latest` must not be used as the sole deployment reference.

Deployment configuration should reference a specific image digest or immutable revision tag.

### 10.3 Image scanning

Scan images for:

- Known vulnerabilities.
- Outdated operating system packages.
- Vulnerable application dependencies.
- Misconfigured image metadata where supported.

Critical findings must block release unless an explicit, documented exception is approved.

### 10.4 Image publishing

Push images to Amazon ECR only from trusted workflows.

Do not publish images from untrusted pull request code using privileged credentials.

The publishing workflow should run after the required CI checks succeed.

## 11. AWS Authentication from GitHub Actions

### 11.1 OIDC

Use GitHub Actions OpenID Connect federation with AWS IAM.

Avoid long-lived AWS access keys stored as GitHub secrets whenever possible.

The intended flow:

```text
GitHub Actions Workflow
        |
        v
GitHub OIDC Token
        |
        v
AWS IAM Role Trust Policy
        |
        v
Temporary AWS Credentials
        |
        v
ECR / ECS / Terraform Operations
```

### 11.2 IAM permissions

Use separate IAM roles for different responsibilities where practical.

Examples:

- Infrastructure provisioning.
- Image publishing.
- Application deployment.

Permissions should be restricted to the required:

- AWS account.
- Regions.
- ECR repositories.
- ECS clusters and services.
- Terraform state resources.
- Secrets required by the deployment process.

### 11.3 Trust policy

Restrict OIDC trust conditions.

At minimum, validate:

- GitHub organization or repository identity.
- Expected repository.
- Expected branch or deployment environment.
- Expected audience.

Do not allow arbitrary branches or pull request workflows to assume production deployment roles.

### 11.4 GitHub Environments

Use GitHub Environments for deployment protection.

Suggested environments:

- `staging`
- `demo`

Environment protection may include:

- Required approvals.
- Branch restrictions.
- Deployment-specific secrets.
- Environment-specific variables.

The hosted demo should use a deployment environment with explicitly scoped permissions.

## 12. Infrastructure as Code Pipeline

Terraform is the selected Infrastructure as Code tool.

Infrastructure changes should be reviewed separately from ordinary application changes when appropriate.

### 12.1 Terraform validation

Run:

```bash
terraform fmt -check -recursive
terraform init -backend=false
terraform validate
```

Use the actual Terraform directory structure defined in the repository.

### 12.2 Terraform plan

Generate a plan for the target environment.

The plan should be reviewed before applying changes to shared or production-like infrastructure.

### 12.3 Terraform apply

Apply infrastructure changes only through an authorized workflow.

For the hosted demo:

- Use the dedicated AWS role.
- Restrict deployment to approved branches or environments.
- Require approval for sensitive infrastructure changes.
- Preserve Terraform state.
- Avoid concurrent state modifications.

### 12.4 State management

Terraform state must be stored securely.

For AWS, an encrypted S3 backend with appropriate access controls and state locking should be used.

Do not commit Terraform state files to Git.

Do not expose sensitive state contents in workflow logs or artifacts.

### 12.5 Infrastructure drift

Infrastructure drift should be detected through periodic plans or scheduled checks.

Do not automatically apply unexpected drift corrections without review.

## 13. Deployment Pipeline

### 13.1 Deployment prerequisites

Before deployment:

- Required CI checks must pass.
- Docker images must exist.
- Image scans must satisfy release policy.
- Infrastructure must be available.
- Deployment configuration must be valid.
- Required secrets must be accessible through approved AWS mechanisms.

### 13.2 Deployment sequence

The recommended sequence:

```text
1. Select approved application revision
2. Retrieve immutable image references
3. Validate deployment configuration
4. Apply approved infrastructure changes if required
5. Execute database migrations
6. Update ECS task definitions
7. Deploy API and Worker
8. Deploy frontend
9. Wait for service stability
10. Execute smoke tests
11. Verify application health
12. Record deployment result
```

The exact order of API, Worker, and frontend deployment must account for API compatibility.

### 13.3 API and Worker deployment

API and Worker are separate processes built from the shared codebase.

They may use separate Docker images or a shared image with different entry points.

They should be deployed as separate ECS services when using ECS Fargate.

The deployment must ensure:

- Correct task definitions.
- Correct environment configuration.
- Appropriate resource limits.
- Access to required secrets.
- Database connectivity.
- Health and readiness checks.

### 13.4 Frontend deployment

The frontend may be deployed as:

- A separate container behind the ALB.
- Static assets served through an AWS hosting solution.

The initial implementation should select the simplest deployment approach compatible with same-origin API communication and cookie-based authentication.

Avoid introducing unnecessary infrastructure before the frontend deployment requirements are clear.

### 13.5 Service stability

After deployment, wait for ECS services to reach their expected stable state.

A successful task update alone is not sufficient proof that the application is healthy.

Verify:

- Desired task count.
- Running task count.
- Container health.
- API readiness.
- Worker readiness.
- Database connectivity.

## 14. Database Migration Safety

Database migrations are a critical deployment boundary.

### 14.1 Expand-and-contract strategy

Prefer backward-compatible schema changes.

When a schema change affects existing application versions:

1. Add compatible schema elements.
2. Deploy code that supports both old and new representations.
3. Migrate data where required.
4. Verify application behavior.
5. Remove obsolete schema elements in a later release.

Avoid deploying an application version that requires a destructive migration before the previous version can continue operating safely.

### 14.2 Migration failure

If migration execution fails:

- Stop the deployment.
- Preserve diagnostic information.
- Do not continue with application deployment.
- Determine whether the migration partially changed the database.
- Follow the documented recovery procedure.

Do not assume that rolling back the application automatically rolls back the database schema.

### 14.3 Migration permissions

Use a database identity with only the permissions required for migration execution.

The normal application database identity should not receive unrestricted schema administration privileges unless explicitly required by the selected architecture.

## 15. Smoke Tests

Smoke tests verify that the deployed application is operational.

They should be short, deterministic, and safe to repeat.

### 15.1 API checks

Verify:

- API process is reachable.
- Liveness endpoint responds.
- Readiness endpoint responds.
- Database connectivity is healthy.
- Required application dependencies are initialized.

### 15.2 Frontend checks

Verify:

- Frontend responds successfully.
- Main application assets are available.
- The application shell loads.
- No obvious deployment configuration error exists.

### 15.3 Authentication checks

Where appropriate, verify that:

- Anonymous access to protected endpoints is rejected.
- Public endpoints remain available.
- Login infrastructure is functioning.

Do not use production administrator credentials in generic smoke tests.

### 15.4 Integration checks

The hosted demo may run a limited synthetic investigation after deployment.

This should be optional and bounded to avoid unnecessary AI provider costs.

### 15.5 Smoke test failure

If smoke tests fail:

- Mark the deployment as unsuccessful.
- Collect diagnostics.
- Prevent further promotion.
- Trigger the defined rollback or recovery procedure.

## 16. Rollback Strategy

### 16.1 Application rollback

ECS deployments should use immutable task definition revisions and image references.

A rollback should restore the previously validated application revision.

Rollback must not rely on rebuilding old source code.

### 16.2 Database rollback

Database rollback is more complicated.

Prefer forward-compatible migrations.

Do not automatically execute destructive down migrations during deployment rollback.

If the schema is backward-compatible, restore the previous application version.

If the schema is incompatible, follow a documented database recovery procedure.

### 16.3 Infrastructure rollback

Terraform changes may affect persistent resources.

Do not assume every infrastructure change can be safely reversed.

Review destructive plans and maintain backups for stateful resources.

### 16.4 Rollback acceptance

A rollback procedure should be tested before relying on it during an incident.

Document:

- Previous image revision.
- Previous ECS task definition.
- Database compatibility.
- Required configuration.
- Expected recovery behavior.

## 17. Security Controls

CI/CD is part of the application's security boundary.

### 17.1 Workflow permissions

Set restrictive workflow permissions.

Example:

```yaml
permissions:
  contents: read
```

Grant additional permissions only to the jobs that require them.

For OIDC authentication, grant:

```yaml
permissions:
  id-token: write
  contents: read
```

Do not grant write access to every workflow by default.

### 17.2 Pull request security

Treat pull request code as untrusted.

Do not expose deployment secrets to untrusted pull request workflows.

Avoid privileged workflows that execute untrusted code with access to repository write permissions or cloud credentials.

Be especially careful with `pull_request_target`.

### 17.3 Secret handling

Never:

- Print secrets.
- Commit secrets.
- Include secrets in Docker build arguments unnecessarily.
- Store production credentials in ordinary repository variables.
- Upload secret-containing files as artifacts.
- Expose credentials in test failure output.

Use GitHub Secrets or environment-scoped secrets only when necessary.

Prefer retrieving runtime secrets from AWS Secrets Manager.

### 17.4 Dependency security

Use Dependabot or an equivalent dependency update mechanism.

Review:

- .NET package updates.
- pnpm package updates.
- Docker base image updates.
- GitHub Actions updates.
- Terraform provider updates.

Automated updates must still pass CI.

### 17.5 Static analysis

Use CodeQL or equivalent static analysis where supported.

Run relevant security checks for:

- C#.
- JavaScript and TypeScript.
- Workflow configuration.
- Infrastructure configuration.

### 17.6 Supply-chain security

For released images, consider:

- Software Bill of Materials generation.
- Image provenance.
- Build attestations.
- Dependency vulnerability reporting.
- Artifact signing.

These capabilities may be introduced incrementally.

Do not delay the MVP for advanced supply-chain features, but preserve the ability to add them.

## 18. Workflow Design and Examples

The following examples illustrate the intended workflow structure.

They are templates, not complete production-ready workflows.

Actual project paths, SDK versions, package commands, and test filters must be adjusted to the repository.

### 18.1 Basic CI workflow

Example `.github/workflows/ci.yml`:

```yaml
name: CI

on:
  pull_request:
    branches:
      - main

  push:
    branches:
      - main

permissions:
  contents: read

concurrency:
  group: ci-${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true

jobs:
  backend:
    name: Backend Validation
    runs-on: ubuntu-latest

    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json

      - name: Restore
        run: dotnet restore

      - name: Format
        run: dotnet format --verify-no-changes

      - name: Build
        run: dotnet build --configuration Release --no-restore

      - name: Test
        run: dotnet test --configuration Release --no-build

  frontend:
    name: Frontend Validation
    runs-on: ubuntu-latest

    defaults:
      run:
        working-directory: frontend/opspilot-web

    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Setup pnpm
        uses: pnpm/action-setup@v4
        with:
          package_json_file: frontend/opspilot-web/package.json

      - name: Setup Node.js
        uses: actions/setup-node@v4
        with:
          node-version-file: frontend/opspilot-web/.nvmrc
          cache: pnpm
          cache-dependency-path: frontend/opspilot-web/pnpm-lock.yaml

      - name: Install dependencies
        run: pnpm install --frozen-lockfile

      - name: Lint
        run: pnpm run lint

      - name: Type check
        run: pnpm run typecheck

      - name: Test
        run: pnpm run test --run

      - name: Build
        run: pnpm run build
```

The workflow should be expanded with integration tests, architecture tests, and security checks as those capabilities are implemented.

Pin third-party actions to reviewed immutable commit SHAs before treating this example as a hardened production workflow.

### 18.2 Docker build workflow

Example structure:

```yaml
name: Build Images

on:
  push:
    branches:
      - main

permissions:
  contents: read

jobs:
  build:
    runs-on: ubuntu-latest

    steps:
      - name: Checkout
        uses: actions/checkout@v4

      - name: Set up Docker Buildx
        uses: docker/setup-buildx-action@v3

      - name: Build API
        uses: docker/build-push-action@v6
        with:
          context: .
          file: deploy/docker/api.Dockerfile
          push: false
          tags: opspilot-api:${{ github.sha }}

      - name: Build Worker
        uses: docker/build-push-action@v6
        with:
          context: .
          file: deploy/docker/worker.Dockerfile
          push: false
          tags: opspilot-worker:${{ github.sha }}
```

The final workflow should publish images only after all required validation steps pass.

### 18.3 AWS deployment workflow

The deployment workflow should:

1. Check out the approved revision.
2. Authenticate through GitHub OIDC.
3. Log in to Amazon ECR.
4. Retrieve the immutable image references.
5. Execute approved database migrations.
6. Update ECS task definitions.
7. Deploy API and Worker services.
8. Wait for ECS stability.
9. Run smoke tests.
10. Report deployment status.

Example AWS authentication configuration:

```yaml
permissions:
  id-token: write
  contents: read

steps:
  - name: Configure AWS credentials
    uses: aws-actions/configure-aws-credentials@v4
    with:
      role-to-assume: ${{ vars.AWS_DEPLOY_ROLE_ARN }}
      aws-region: ${{ vars.AWS_REGION }}
```

The role ARN and region may be stored as non-secret environment variables.

The trust policy must restrict which GitHub workflows can assume the role.

The example does not include the full deployment implementation.

## 19. Workflow Reliability

### 19.1 Concurrency

Use workflow concurrency groups to prevent unnecessary duplicate executions.

For pull request validation, cancel outdated runs when a newer commit is pushed.

For deployment workflows, avoid cancelling a deployment halfway through a critical migration or service update.

### 19.2 Timeouts

Set explicit timeouts for:

- Build jobs.
- Unit tests.
- Integration tests.
- E2E tests.
- Image builds.
- Infrastructure operations.
- Deployment operations.

A hung workflow should not consume runner time indefinitely.

### 19.3 Caching

Use caching for:

- NuGet packages.
- pnpm dependencies.
- Docker build layers.
- Terraform providers where appropriate.

Caches must be treated as performance optimizations, not as trusted build artifacts.

A clean build must still work without a cache.

### 19.4 Retries

Retry only operations that are reasonably transient.

Do not blindly retry:

- Compilation failures.
- Test assertion failures.
- Invalid Terraform configuration.
- Failed authorization.
- Database migration errors.

Retries must not hide unstable tests or broken deployment behavior.

### 19.5 Workflow artifacts

Store only artifacts that provide value.

Potential artifacts:

- Test results.
- Coverage reports.
- Build diagnostics.
- Deployment metadata.
- SBOM files.
- Security scan results.

Set retention periods appropriate to their purpose.

Avoid uploading entire build directories unnecessarily.

## 20. Release and Versioning Strategy

The MVP does not require a complex release management system.

### 20.1 Initial versioning

Use a simple versioning approach.

Examples:

```text
0.1.0
0.2.0
0.3.0
```

A Git tag may identify a release.

Docker images should still be associated with an immutable Git revision or digest.

### 20.2 Release artifacts

A release should identify:

- Git commit.
- Application version.
- API image.
- Worker image.
- Frontend image or asset revision.
- Database migration revision.
- Build timestamp.
- Relevant dependency metadata.

### 20.3 Release notes

Release notes should summarize:

- New functionality.
- Important fixes.
- Security updates.
- Configuration changes.
- Migration requirements.
- Known limitations.

### 20.4 Self-hosted releases

Self-hosted releases should provide:

- Versioned Docker images.
- Compatible Docker Compose configuration.
- Configuration change documentation.
- Migration instructions.
- Upgrade and recovery guidance.

The hosted demo and self-hosted deployment should use the same validated application artifacts where practical.

## 21. Monitoring CI/CD

CI/CD failures must be observable.

Track:

- Workflow success rate.
- Workflow duration.
- Test failure rate.
- Build failure rate.
- Deployment success rate.
- Deployment duration.
- Rollback frequency.
- Security scan findings.

For a solo developer, GitHub Actions workflow history and notifications may be sufficient initially.

Avoid building a separate CI monitoring platform for this project.

### 21.1 Deployment records

Record basic deployment metadata:

- Environment.
- Application revision.
- Image identifiers.
- Deployment timestamp.
- Deployment outcome.
- Relevant migration revision.

Do not include secrets or sensitive application data.

### 21.2 Failure notifications

Configure GitHub notifications for failed main branch workflows and deployment failures.

Additional notification integrations may be introduced later.

## 22. Cost Management

CI/CD should not create unnecessary AWS costs.

Recommended practices:

- Use GitHub-hosted runners for ordinary CI.
- Use local containers for integration tests.
- Avoid always-running staging infrastructure when unnecessary.
- Deploy staging on demand where practical.
- Keep demo resource limits explicit.
- Avoid running paid AI evaluations on every pull request.
- Use synthetic telemetry.
- Set retention policies for container images and workflow artifacts.
- Review unused AWS resources periodically.

The pipeline must not automatically create expensive infrastructure for every pull request.

## 23. Implementation Priorities

Implement CI/CD incrementally.

### Phase 1: Basic CI

- Add `ci.yml`.
- Configure .NET SDK.
- Configure Node.js.
- Run backend restore and build.
- Run backend tests.
- Run frontend lint and type checks.
- Run frontend tests.
- Build the frontend.
- Require successful checks before merging.

### Phase 2: Integration and architecture validation

- Add PostgreSQL integration tests.
- Add Testcontainers support.
- Add architecture tests.
- Add migration validation.
- Add relevant API integration tests.

### Phase 3: Security automation

- Configure Dependabot.
- Configure CodeQL.
- Add dependency review.
- Add container scanning.
- Review GitHub Actions permissions.
- Add workflow timeouts and concurrency controls.

### Phase 4: Container pipeline

- Add API Dockerfile.
- Add Worker Dockerfile.
- Add frontend container if required.
- Build images in CI.
- Verify container health behavior.
- Publish immutable images.

### Phase 5: AWS deployment

- Configure Terraform state.
- Configure GitHub OIDC.
- Create restricted IAM roles.
- Configure ECR repositories.
- Configure ECS deployment.
- Add migration execution.
- Add smoke tests.
- Add deployment protection.

### Phase 6: Release hardening

- Add rollback procedures.
- Add release tagging.
- Add deployment metadata.
- Add SBOM generation where useful.
- Validate self-hosted release artifacts.
- Test recovery procedures.

## 24. MVP Acceptance Criteria

The CI/CD implementation is considered complete when:

- [ ] Pull requests trigger automated CI.
- [ ] Backend formatting checks pass.
- [ ] Backend builds successfully.
- [ ] Backend unit tests execute automatically.
- [ ] Relevant integration tests execute automatically.
- [ ] Frontend linting and type checks execute automatically.
- [ ] Frontend tests execute automatically.
- [ ] Frontend production build succeeds.
- [ ] Database migrations are validated in CI.
- [ ] Architecture tests execute automatically.
- [ ] CI does not require production credentials.
- [ ] Docker images build successfully.
- [ ] Images use immutable identifiers for deployment.
- [ ] Images are scanned before release.
- [ ] AWS authentication uses OIDC where supported.
- [ ] Deployment roles follow least privilege.
- [ ] Terraform changes are reviewed before applying.
- [ ] Database migrations execute through a controlled process.
- [ ] ECS deployments verify service stability.
- [ ] Smoke tests run after deployment.
- [ ] Deployment failures are reported.
- [ ] A documented application rollback procedure exists.
- [ ] Self-hosted releases can be produced independently of the hosted demo.

## 25. Open Questions

The following decisions should be finalized during implementation:

1. Should staging be permanently deployed or created on demand?
2. **Decided 2026-12-29 for self-hosting:** neither; the API image contains the site (ADR 0041). Open for the hosted demo (D-48).
3. Should E2E tests run on every pull request or only on main branch and release workflows?
4. Which container scanning solution should be used?
5. Should GitHub Environments require manual approval for every demo deployment?
6. Should Terraform deployment and application deployment use separate workflows?
7. Should Docker images be published on every merge or only for tagged releases?
8. Should the repository use Conventional Commits?
9. Should release notes be generated automatically?
10. Which deployment rollback operations can safely be automated?

Do not introduce additional deployment infrastructure before the application requires it.

## 26. AI Coding Agent Instructions

When modifying CI/CD configuration:

- Inspect existing workflows before creating new ones.
- Reuse existing conventions.
- Do not assume example paths match the actual repository.
- Validate YAML syntax.
- Use restrictive workflow permissions.
- Avoid exposing secrets to pull request code.
- Do not introduce long-lived AWS credentials when OIDC is available.
- Do not deploy infrastructure without explicit authorization.
- Do not run destructive Terraform operations.
- Do not silently change deployment environments.
- Keep workflows understandable and maintainable.
- Prefer small workflow changes over complete rewrites.
- Document new required GitHub variables, secrets, IAM roles, and AWS resources.
- Verify workflow behavior before claiming that it works.

## 27. Official References

### GitHub Actions

- GitHub Actions documentation: https://docs.github.com/en/actions
- Workflow syntax: https://docs.github.com/en/actions/writing-workflows/workflow-syntax-for-github-actions
- Workflow security: https://docs.github.com/en/actions/security-for-github-actions
- OIDC in GitHub Actions: https://docs.github.com/en/actions/concepts/security/openid-connect

### .NET

- .NET CLI: https://learn.microsoft.com/en-us/dotnet/core/tools/
- .NET testing: https://learn.microsoft.com/en-us/dotnet/core/testing/
- .NET application publishing: https://learn.microsoft.com/en-us/dotnet/core/deploying/

### Docker

- Docker Build: https://docs.docker.com/build/
- Docker Buildx: https://docs.docker.com/build/buildx/
- Docker security: https://docs.docker.com/engine/security/

### AWS

- Amazon ECR: https://docs.aws.amazon.com/ecr/
- Amazon ECS: https://docs.aws.amazon.com/ecs/
- ECS deployment strategies: https://docs.aws.amazon.com/AmazonECS/latest/developerguide/deployment-types.html
- IAM OIDC federation: https://docs.aws.amazon.com/IAM/latest/UserGuide/id_roles_providers_create_oidc.html
- AWS Secrets Manager: https://docs.aws.amazon.com/secretsmanager/
- CloudWatch: https://docs.aws.amazon.com/cloudwatch/

### Terraform

- Terraform documentation: https://developer.hashicorp.com/terraform/docs
- Terraform AWS provider: https://registry.terraform.io/providers/hashicorp/aws/latest/docs
- Terraform state: https://developer.hashicorp.com/terraform/language/state

### Security and Supply Chain

- Dependabot: https://docs.github.com/en/code-security/dependabot
- CodeQL: https://codeql.github.com/docs/
- Trivy: https://trivy.dev/latest/docs/
- SLSA: https://slsa.dev/

---

## 28. Document Maintenance

Update this document when:

- CI workflows change.
- New deployment environments are introduced.
- AWS infrastructure changes.
- Build or test tooling changes.
- Container publishing changes.
- Security scanning requirements change.
- Release and rollback procedures change.

Keep it consistent with `DEPLOYMENT.md`, `SECURITY.md`, `TESTING.md`, `CONFIGURATION.md`, and `IMPLEMENTATION_PLAN.md`.
