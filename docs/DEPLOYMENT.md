
# DEPLOYMENT.md

## 1. Purpose

This document defines the deployment architecture and operational procedures for OpsPilot.

It covers:

- Local development deployment.
- Docker Compose deployment.
- Self-hosted installation.
- Hosted public demo deployment on AWS.
- Container build and release strategy.
- Configuration and secret management.
- Database persistence, backup, and recovery.
- CI/CD workflows.
- Monitoring, security, and operational procedures.

This document describes the intended deployment design. It does not provide production-ready infrastructure manifests or guarantee that every listed infrastructure component is required for the initial MVP.

---

## 2. Deployment Principles

OpsPilot deployment must follow these principles.

### 2.1 Customer-controlled deployment

Self-hosted installations must operate independently of OpsPilot-operated infrastructure.

The customer controls:

- Application deployment.
- Database infrastructure.
- Telemetry integrations.
- Integration credentials.
- AI provider configuration.
- Network access.
- Data retention.
- Backup and recovery.

A self-hosted installation must not require an OpsPilot Cloud account or connection to an external control plane.

### 2.2 Environment consistency

Local, CI, and hosted demo environments should use consistent application containers and configuration conventions.

Environment-specific differences should be expressed through configuration rather than separate application builds.

### 2.3 Infrastructure simplicity

The MVP should use the smallest practical infrastructure that supports the product requirements.

Initial deployment choices:

- Docker Compose for local development and self-hosted installations.
- AWS ECS Fargate for the hosted public demo.
- PostgreSQL for application persistence and background jobs.
- Application API and Worker as separate processes.
- Terraform for AWS infrastructure provisioning.

Kubernetes, service meshes, and multi-region infrastructure are explicitly excluded from the MVP.

### 2.4 Secure by default

Deployment configurations must:

- Avoid exposing internal services unnecessarily.
- Avoid storing secrets in source control or container images.
- Use non-root containers.
- Restrict network access.
- Use TLS for externally accessible endpoints.
- Keep databases and internal services private.
- Apply resource limits where supported.

### 2.5 Reproducible deployments

Infrastructure and application deployment procedures should be documented and reproducible.

Manual configuration should be minimized.

---

## 3. Deployment Modes

OpsPilot supports two primary deployment modes.

### 3.1 Local Development

Purpose:

- Development and debugging.
- Running automated tests.
- Testing integrations against local observability services.
- Testing investigation workflows.

Characteristics:

- Docker Compose.
- Local PostgreSQL.
- Local Prometheus and Loki.
- Synthetic telemetry.
- Local application containers or processes.
- Development-only configuration.

### 3.2 Self-hosted Deployment

Purpose:

- Customer-managed production or internal deployment.
- Access to customer-owned observability systems.
- Customer-controlled AI provider configuration.

Characteristics:

- Docker Compose as the initial installation method.
- Customer-managed infrastructure.
- Persistent PostgreSQL storage.
- Customer-managed secrets.
- Customer-controlled network connectivity.
- No dependency on OpsPilot Cloud.

The initial self-hosted release targets single-instance deployments.

High availability, horizontal scaling, and advanced orchestration are future capabilities.

### 3.3 Hosted Public Demo

Purpose:

- Demonstrate OpsPilot functionality.
- Provide recruiters and visitors with an accessible product experience.
- Showcase investigation workflows using synthetic telemetry.

Characteristics:

- Hosted on AWS.
- Uses synthetic telemetry only.
- Does not connect to customer observability systems.
- Does not accept customer integration credentials.
- Uses isolated demo data.
- Applies strict resource and request limits.

The hosted demo is not the production hosting infrastructure for customer telemetry.

---

## 4. Deployment Architecture

### 4.1 Logical Architecture

```mermaid
flowchart TB
    User[Browser]

    subgraph AWS["AWS Hosted Demo"]
        ALB["CloudFront and a private load balancer"]

        subgraph ECS["ECS Fargate"]
            API[OpsPilot API]
            Worker[OpsPilot Worker]
        end

        DB[(RDS PostgreSQL)]
        Secrets[Secrets Manager]
        Logs[CloudWatch]
        Registry[ECR]
    end

    User --> ALB
    ALB --> API
    API --> DB
    Worker --> DB
    API --> Secrets
    Worker --> Secrets
    API --> Logs
    Worker --> Logs
    Registry --> ECS
```

This diagram represents the hosted demo deployment.

The self-hosted deployment uses the same application components but runs inside customer-managed infrastructure.

### 4.2 Application Processes

OpsPilot consists of two independently deployable processes.

**API**

Responsibilities:

- HTTP API.
- Authentication and authorization.
- Workspace management.
- Investigation creation.
- Integration configuration.
- Investigation status and result retrieval.

**Worker**

Responsibilities:

- Background job processing.
- Telemetry collection.
- Evidence normalization.
- AI investigation execution.
- Result persistence.

Both processes use the same application codebase and shared application libraries.

They must be independently configurable and deployable.

### 4.3 Database

PostgreSQL is the primary application database.

It stores:

- Users and workspaces.
- Integration configurations.
- Investigations.
- Evidence metadata and bounded telemetry snapshots.
- Investigation results.
- Background jobs.
- Audit events.
- Idempotency records.

The database-backed job queue is sufficient for the MVP.

RabbitMQ, Amazon SQS, and other external message brokers are not required.

---

## 5. Local Development Deployment

### 5.1 Required Services

The local development environment should provide:

| Service | Purpose | Compose profile |
|---|---|---|
| OpsPilot API | HTTP application interface | base |
| OpsPilot Worker | Background processing | base |
| PostgreSQL | Application persistence (added in Phase 2) | base |
| Prometheus | Metrics source | `demo` |
| Loki | Log source | `demo` |
| Sample shop | Synthetic telemetry with six incidents | `demo` |
| Grafana | Optional visualization of local telemetry | `demo` |

`docker compose up` starts the base services only; `docker compose --profile demo up` adds the telemetry stack (`DEMO_ENVIRONMENT.md` §13; decided 2026-12-20, `OPEN_DECISIONS.md` D-05). A self-hosted deployment runs the base services and points OpsPilot at the customer's own Prometheus and Loki.

`docker-compose.demo.yml` starts the recorded demo on one computer and `docker-compose.demo-live.yml` the live one. Each is a separate Compose project with its own database (`DEMO_ENVIRONMENT.md` §13, ADR 0044). Only the API publishes a port.

Grafana is useful for inspecting generated metrics and logs but is not a mandatory application dependency.

### 5.2 Docker Compose Structure

Recommended repository structure:

```text
deploy/
└── docker/
    ├── api.Dockerfile
    ├── worker.Dockerfile
    └── compose/
        ├── docker-compose.yml
        ├── docker-compose.dev.yml
        └── prometheus/
            └── prometheus.yml
```

The root `docker-compose.yml` may delegate to files under `deploy/docker/compose/`.

The exact arrangement can be simplified during implementation.

### 5.3 Example Compose Architecture

The following example illustrates the intended service relationships. It is not a complete production configuration. The working file is `docker-compose.yml`; it also hardens the containers and contains only the services that exist so far (API, Worker, PostgreSQL and `migrate`).

Decided 2026-12-20 (`OPEN_DECISIONS.md` D-52): observability services publish no host ports by default, and every image is pinned to an exact version tag (never `latest` or a bare name). To open Grafana or Prometheus locally, use a `compose.override.yaml` that binds them to `127.0.0.1` only.

```yaml
services:
  api:
    build:
      context: .
      dockerfile: deploy/docker/api.Dockerfile
    ports:
      - "8080:8080"
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ConnectionStrings__DefaultConnection: >
        Host=postgres;Port=5432;Database=opspilot;
        Username=opspilot_app;Password=${POSTGRES_APP_PASSWORD}
    depends_on:
      postgres:
        condition: service_healthy
      migrate:
        condition: service_completed_successfully

  # One-shot: applies the migrations and exits. API and Worker migrate at startup in Development only.
  migrate:
    image: opspilot-worker:dev
    command: ["migrate"]
    restart: "no"
    environment:
      ConnectionStrings__DefaultConnection: >
        Host=postgres;Port=5432;Database=opspilot;
        Username=opspilot;Password=${POSTGRES_PASSWORD}
    depends_on:
      postgres:
        condition: service_healthy

  worker:
    build:
      context: .
      dockerfile: deploy/docker/worker.Dockerfile
    environment:
      DOTNET_ENVIRONMENT: Development
      ConnectionStrings__DefaultConnection: >
        Host=postgres;Port=5432;Database=opspilot;
        Username=opspilot_app;Password=${POSTGRES_APP_PASSWORD}
    depends_on:
      postgres:
        condition: service_healthy
      migrate:
        condition: service_completed_successfully

  postgres:
    image: postgres:17.12
    environment:
      POSTGRES_DB: opspilot
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}
      POSTGRES_APP_PASSWORD: ${POSTGRES_APP_PASSWORD}
    volumes:
      # Creates the two roles: the owner, and the one of the API and the Worker (ADR 0046).
      - ./deploy/docker/postgres:/docker-entrypoint-initdb.d:ro
      - postgres_data:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U opspilot -d opspilot"]
      interval: 10s
      timeout: 5s
      retries: 5

  prometheus:
    image: prom/prometheus:<exact-version>   # pin an exact tested tag (D-52)
    volumes:
      - ./deploy/docker/compose/prometheus/prometheus.yml:/etc/prometheus/prometheus.yml
    # no published ports: reachable only on the Compose network (D-52)

  loki:
    image: grafana/loki:<exact-version>

  grafana:
    image: grafana/grafana:<exact-version>
    depends_on:
      - prometheus
      - loki

volumes:
  postgres_data:
```

Important implementation notes:

- Pin container image versions or digests before release.
- Do not use default credentials in real deployments.
- Do not expose PostgreSQL or observability services publicly. `docker-compose.dev.yml` publishes PostgreSQL on `127.0.0.1` for local development only.
- Add a synthetic telemetry generator as a separate development service.
- Configure persistent storage for services that require it.
- Use dedicated configuration files for development and production.
- Verify health-check support for every selected container image.
- Keep internal service communication on a private Docker network.

The example deliberately omits application-specific configuration details that must be finalized during implementation.

### 5.4 Local Startup

A typical local workflow:

```bash
docker compose up -d --build
```

Check service status:

```bash
docker compose ps
```

Inspect application logs:

```bash
docker compose logs -f api worker
```

Stop the environment:

```bash
docker compose down
```

Remove persistent development data only when explicitly required:

```bash
docker compose down -v
```

The last command deletes named volumes and can destroy local database data.

### 5.5 Local Configuration

Local configuration should be provided through:

- Environment variables.
- `.env` files excluded from source control.
- ASP.NET Core development configuration.
- Optional local secret storage.

A committed `.env.example` should document required variables without containing real credentials.

---

## 6. Container Build Strategy

### 6.1 Dockerfile Requirements

API and Worker should have separate Dockerfiles or separate build targets.

Both should use multi-stage builds.

Expected stages:

1. Restore dependencies.
2. Build application.
3. Publish application.
4. Create minimal runtime image.

Build images should not contain:

- Source control credentials.
- Development certificates.
- Local environment files.
- Unnecessary SDK components.
- Build artifacts not required at runtime.

### 6.2 Container Security

Application containers should:

- Run as a non-root user.
- Use a supported .NET runtime image.
- Expose only required ports.
- Avoid privileged mode.
- Avoid unnecessary Linux capabilities.
- Use read-only filesystems where practical.
- Receive secrets through runtime configuration.
- Support graceful shutdown.

The application should correctly handle termination signals and allow in-progress work to stop safely.

### 6.3 Image Versioning

Recommended image tags:

```text
opspilot-api:<version>
opspilot-worker:<version>
```

Development images may use commit-based tags.

Production and demo deployments should use immutable image references.

Do not rely exclusively on the `latest` tag.

### 6.4 Image Registry

For AWS, use Amazon Elastic Container Registry (ECR).

Separate repositories may be maintained for:

- API.
- Worker.

Image lifecycle policies should remove obsolete development images while retaining the releases needed for rollback.

---

## 7. Self-hosted Deployment

### 7.1 Deployment Goals

The self-hosted installation should be straightforward for an engineer familiar with Docker.

The customer should be able to:

1. Download the deployment configuration.
2. Configure required environment variables.
3. Start the application.
4. Configure telemetry integrations through the application.
5. Add AI providers and their keys through the application.
6. Access the web interface.
7. Upgrade the installation without losing data.

The application must remain operational without contacting OpsPilot-operated services.

### 7.2 Installation Requirements

Minimum requirements:

- Docker Engine.
- Docker Compose plugin.
- Persistent storage.
- Network access to configured telemetry providers.
- Network access to the selected AI provider, if using a hosted model.
- A supported PostgreSQL configuration.

Exact CPU, memory, and storage requirements must be established through performance testing.

### 7.3 Persistent Storage

PostgreSQL data must be stored in a persistent volume or external PostgreSQL instance.

Container recreation must not delete application data.

The following data must survive restarts:

- User accounts.
- Workspace configuration.
- Integration configurations.
- Investigations.
- Evidence snapshots.
- Investigation results.
- Background jobs.
- Audit records.
- Data Protection keys (the `api_keys` volume). Losing them signs every user out.

Telemetry providers remain external systems and are not replicated into OpsPilot.

### 7.4 Secrets Management

Self-hosted deployments must support secure configuration of:

- Database credentials.
- Authentication signing keys.
- Encryption keys.

Integration credentials and AI provider keys are entered in the application and stored encrypted.

Preferred mechanisms:

- Docker secrets where supported by the deployment environment.
- External secret managers.
- Securely provisioned environment variables.
- Mounted secret files with restricted permissions.

Plaintext secrets must never be committed to source control.

### 7.5 Encryption Key Management

Encrypted integration credentials and AI provider keys require an encryption key that is not stored alongside the encrypted database values.

The key must:

- Be provided through secure deployment configuration.
- Remain stable across application restarts.
- Be backed up securely.
- Be accessible to the processes that require decryption.
- Support a documented rotation procedure.

Losing the encryption key may make previously stored credentials unrecoverable.

Key rotation must account for existing encrypted records.

The application must not silently generate a new encryption key every time a container starts.

### 7.6 Network Configuration

Recommended network model:

```mermaid
flowchart TB
    User[Authorized User]
    Proxy[Reverse Proxy / TLS]
    API[OpsPilot API]
    Worker[OpsPilot Worker]
    DB[(PostgreSQL)]
    Prometheus[Prometheus]
    Loki[Loki]
    AI[AI Provider]

    User --> Proxy
    Proxy --> API
    API --> DB
    Worker --> DB
    Worker --> Prometheus
    Worker --> Loki
    Worker --> AI
```

Only the reverse proxy or designated application entry point should be publicly accessible.

PostgreSQL, Worker, Prometheus, and Loki should not be exposed publicly unless a customer has a specific and secured requirement.

### 7.7 Reverse Proxy and TLS

A self-hosted installation should support deployment behind a reverse proxy.

Examples:

- Nginx.
- Caddy.
- Traefik.
- Customer-managed ingress infrastructure.

TLS termination should happen at the reverse proxy or another trusted network boundary.

The application must correctly handle forwarded headers only from trusted proxies.

Untrusted forwarded headers must not be used to determine client identity, scheme, or host.

Outside Development the API refuses plain HTTP, so a self-hosted installation needs HTTPS in front of it. The API accepts the proxy's word only when `ReverseProxy:TrustedProxies` or `ReverseProxy:TrustedNetworks` lists the proxy (`CONFIGURATION.md` §7.3).

Example with Caddy, as `docker-compose.override.yml` next to `docker-compose.yml`:

```yaml
services:
  api:
    environment:
      ReverseProxy__TrustedProxies__0: 172.30.0.10
    networks: [default, proxy]

  caddy:
    image: caddy:2.11.4
    restart: unless-stopped
    cap_drop: [ALL]
    cap_add: [NET_BIND_SERVICE]
    security_opt: ["no-new-privileges:true"]
    read_only: true
    tmpfs: ["/config", "/tmp"]
    ports: ["80:80", "443:443"]
    volumes: ["caddy_data:/data", "./Caddyfile:/etc/caddy/Caddyfile:ro"]
    deploy:
      resources:
        limits: { cpus: "1.0", memory: 256M, pids: 256 }
    networks:
      proxy:
        ipv4_address: 172.30.0.10

networks:
  proxy:
    ipam:
      config: [{ subnet: 172.30.0.0/24 }]

volumes:
  caddy_data:
```

The `Caddyfile` next to it:

```text
opspilot.example.com {
	@health path /health /health/*
	respond @health 404
	reverse_proxy api:8080
}
```

The health endpoints need no sign-in, and `/health/ready` queries the database on every call. Whatever proxy you use, keep `/health` unreachable from outside. Container health checks call the API directly and are not affected.

Trust the proxy's own address, not a whole Docker network: every container in a trusted network could claim that its requests used HTTPS, and could fake client addresses. When the proxy's address changes, as with a cloud load balancer, trust only its own subnets and let a firewall admit nothing else to the API (ADR 0037).

When requests pass through more than one proxy, such as a CDN and a load balancer, set `ReverseProxy:ForwardLimit` to their number and list every one of them.

### 7.8 Database Migrations

Database migrations must be version-controlled through EF Core migrations.

Deployment requirements:

- Apply migrations in a controlled manner.
- Avoid running migrations independently from every API and Worker replica.
- Prefer a dedicated migration step.
- Verify migration success before starting application traffic.
- Back up important data before potentially destructive migrations.

For the initial single-instance deployment, migrations may be executed as an explicit deployment command.

A separate migration container or job can be introduced when deployment complexity increases.

### 7.9 Accounts

The first owner can be created in the browser. Create a one-time code on the server, open the site and enter it on the setup page:

```bash
docker compose run --rm migrate create-setup-code
```

The code works for 24 hours and only while there is no workspace. Running the command again replaces it (ADR 0041).

All other accounts, and the first one if you prefer, are created on the server. The commands ask for the password, or read one line from standard input; it is never an argument.

```bash
docker compose run --rm migrate create-owner --email you@example.com --name "Your Name" --workspace "My team"
docker compose run --rm migrate add-user --email new@example.com --name "New Person" --workspace my-team --role Member
docker compose run --rm migrate add-member --email you@example.com --workspace other-team --role Admin
docker compose run --rm migrate change-role --email new@example.com --workspace my-team --role Viewer
docker compose run --rm migrate remove-member --email new@example.com --workspace my-team
docker compose run --rm migrate disable-user --email old@example.com
docker compose run --rm migrate enable-user --email old@example.com
docker compose run --rm migrate reset-password --email you@example.com
```

`add-user` creates an account; `add-member` gives an existing account access to one more workspace. `change-role` and `remove-member` take effect on the next request, and refuse to take away a workspace's last active Owner. A removed member's unfinished investigations are cancelled when the Worker next picks them up.

`disable-user` ends the account's sessions at once. It refuses to disable a workspace's last Owner unless `--allow-ownerless` is given.

`enable-user` lets a disabled account sign in again with its old password. If that password may be known to someone else, run `reset-password` first.

`reset-password` sets a new password, removes a sign-in lock and ends the account's sessions. A disabled account stays disabled.

### 7.10 Backup and Restore

The customer is responsible for backing up self-hosted data unless a future managed backup feature is introduced.

Backup scope:

- PostgreSQL database.
- Required encryption keys.
- Deployment configuration.
- Relevant persistent application files.

Example PostgreSQL backup:

```bash
pg_dump \
  -h localhost \
  -U opspilot \
  -d opspilot \
  -Fc \
  -f opspilot-backup.dump
```

Example restore:

```bash
pg_restore \
  -h localhost \
  -U opspilot \
  -d opspilot \
  --clean \
  opspilot-backup.dump
```

These commands are illustrative. Restore procedures must be tested against the actual deployment configuration.

A backup without the corresponding encryption key may be insufficient to recover encrypted integration credentials.

Document:

- Backup frequency.
- Retention period.
- Storage location.
- Encryption requirements.
- Recovery procedure.
- Expected recovery time.

### 7.11 Upgrade Procedure

A typical upgrade:

1. Review release notes.
2. Back up PostgreSQL.
3. Back up required encryption keys and deployment configuration.
4. Pull the new application images.
5. Execute database migrations.
6. Restart API and Worker.
7. Verify application health.
8. Verify background processing.
9. Verify integration connectivity.

Database changes should follow an expand-and-contract approach when compatibility between application versions is required.

Avoid migrations that make rollback impossible unless explicitly documented.

An installation from before 2026-12-30 has no second database role (ADR 0046). Add `POSTGRES_APP_PASSWORD` to `.env` and run `deploy/docker/postgres/init-app-role.sh` once before the new version starts. `./setup.sh` does both on a single computer. The guide has the steps for a server.

When you update from a version without AI analysis, stop every old Worker before you start a new one. An old Worker takes an analysis job, does nothing and marks the investigation as completed.

### 7.12 Rollback

Application rollback should use a previously deployed immutable image.

Database rollback must be handled separately.

Rolling back application containers does not automatically reverse database migrations.

For incompatible database changes, restoring a database backup may be necessary.

---

## 8. AWS Hosted Demo Architecture

### 8.1 Objectives

The AWS environment hosts the public OpsPilot demonstration.

It must be:

- Publicly accessible.
- Secure.
- Cost-conscious.
- Easy to redeploy.
- Easy to monitor.
- Isolated from customer infrastructure.
- Restricted to synthetic telemetry.

### 8.2 Selected AWS Services

The reasons are in ADR 0047, the files in `deploy/terraform`. Region: Stockholm (`eu-north-1`).

| Service | Responsibility |
|---|---|
| Amazon CloudFront | Public HTTPS address (`*.cloudfront.net`) |
| Network Load Balancer | Private entry point to the API |
| Amazon ECS Fargate | Run the API and the Worker, one container each (0.25 vCPU, 512 MB, ARM) |
| Amazon RDS PostgreSQL | Application database (`db.t4g.micro`, 20 GB) |
| Amazon ECR | Container image registry with a scan of each image |
| AWS Secrets Manager | Database passwords and the encryption key |
| Amazon CloudWatch | Logs, kept for 7 days |
| Amazon S3 | State of Terraform |
| AWS Budgets | Emails when the costs approach the limit |

### 8.3 Network Architecture

```mermaid
flowchart TB
    Visitor[Visitor] -->|HTTPS| CF[CloudFront]

    subgraph VPC["AWS network"]
        NLB["Load balancer, private<br>own networks"]
        subgraph Tasks["Container networks"]
            API[API]
            Worker[Worker]
            Setup["Database setup<br>once per deployment"]
        end
        RDS[("PostgreSQL<br>own networks, no way to the internet")]
    end

    CF -->|private origin| NLB
    NLB --> API
    API -->|TLS| RDS
    Worker -->|TLS| RDS
    Setup -->|TLS| RDS
```

- The load balancer accepts connections only from CloudFront and has no public address.
- The API accepts connections only from the load balancer. The Worker accepts none.
- The database accepts connections only from the application and has no public address.
- The containers have public addresses for outgoing traffic to AWS, on port 443 only. There is no NAT gateway.
- The API trusts forwarded headers only from the two networks of the load balancer, where nothing else runs. CloudFront appends the address of the visitor as the last entry of `X-Forwarded-For`. It removes `X-Forwarded-Proto`, so the API reads `CloudFront-Forwarded-Proto` (`ReverseProxy:ProtocolHeader`).
- CloudFront answers 404 for `/health`.

### 8.4 ECS Services

The API and the Worker are separate services with the same version. Their containers have a read-only file system, no Linux capabilities and no access to AWS. ECS checks `/health/live` inside the container, and the load balancer checks `/health/ready` of the API. After a failed start ECS goes back to the old version. The first deployment has none.

### 8.5 Database Deployment

- Encrypted storage. The clients check the certificate of the server (`VerifyFull`) with the certificate file in the image.
- AWS creates and keeps the password of the administrator. Only the task that prepares the database gets it (ADR 0046).
- One backup day, no final snapshot and no protection against deletion: the demo holds nothing that a deployment does not write again. Do not copy these settings for real data.

### 8.6 Secrets Manager

Terraform creates the passwords of the two roles and the encryption key with write-only arguments, so they are neither in its state nor in a plan. ECS reads them when a container starts. The API and the Worker cannot read the password of the owner or of the administrator.

### 8.7 Synthetic Demo Data

The hosted demo must use synthetic data. It shows recorded investigations (ADR 0044), so it runs no telemetry generator, Prometheus or Loki and needs no AI provider. The rest of this section applies only to a live demo.

Possible scenarios:

- Elevated HTTP error rate.
- Increased request latency.
- Database connection saturation.
- Background job processing delays.
- Authentication failures.
- Dependency timeouts.
- Memory pressure.
- Unexpected traffic spikes.

A synthetic telemetry generator should produce realistic but fictional metrics and logs.

The generator may run as a separate container or scheduled process.

It must not require access to real customer systems.

### 8.8 Demo Isolation and Limits

The public demo must enforce:

- Request rate limits.
- Maximum investigation duration.
- Maximum telemetry query range.
- Maximum evidence volume.
- Maximum AI token budget.
- Maximum concurrent investigations.
- Per-session or per-user usage limits.
- Appropriate data retention.

The demo must not expose internal AWS infrastructure or integration credentials.

The demo is an installation of its own with one workspace that all visitors share (ADR 0044). It is a recorded demo: visitors change nothing, and no AI is called. The limits for investigations and AI above matter only for a live demo, which also deletes investigations after a day.

### 8.9 Procedure

Creating the demo costs about 2 US dollars a day before tax until it is removed. Only the owner starts these steps.

**Once for the AWS account.** Use an account that holds nothing else, and an administrator sign-in on your own computer, never a stored access key in GitHub:

1. In GitHub create the environments `demo-infrastructure` and `demo`. For both, add yourself as the required reviewer and allow only the branch `main`. Do this first: AWS trusts these names, and GitHub creates a missing environment without protection.
2. The first apply has no bucket for its state yet, so it starts with a local one:

   ```bash
   cd deploy/terraform/base
   printf 'terraform {\n  backend "local" {}\n}\n' > first_override.tf
   terraform init -lockfile=readonly
   terraform apply -var budget_email=YOU@EXAMPLE.COM
   bucket=$(terraform output -raw state_bucket)
   rm first_override.tf
   terraform init -lockfile=readonly -migrate-state -backend-config="bucket=$bucket"
   ```

   The last command asks whether to copy the state. Answer `yes`, and then delete the local `terraform.tfstate` files. Git ignores them.
3. Add the repository variable `AWS_ACCOUNT_ID`. It is no secret.
4. Start one of the two workflows from another branch: GitHub must refuse it. Start it from `main`: it must stop and wait for your approval. If it does not, do not continue. Approvals need a public repository or a paid GitHub plan.

**Create, deploy, remove.**

1. Start the workflow **AWS setup of the demo** with `create or change`. Approve the first job, read its plan, and approve the second.
2. Start **Deploy the demo**. It takes the newest commit of `main` and stops if its checks have not passed. It ends with `deploy/demo/check-public.sh` against the public address.
3. Check two visitors: run `bash deploy/demo/check-public.sh https://ADDRESS` on your computer, and sign in from a phone without Wi-Fi within the same minute. The phone must not be limited.
4. Look at the scans of the first deployment. A warning that an image cannot be scanned means that the check does not protect it.
5. Start **AWS setup of the demo** with `remove`, and look in the billing console a day later. The storage, the images and the alert of `base` stay and cost a few cents a month. The run must end green. If it stops at the network, CloudFront may not have released it yet: run `remove` again. If that fails too, delete the security group that CloudFront left in the network, and repeat.

**Go back.** Start **Deploy the demo** with the 40 characters of an older commit. Its images exist for the last five versions, otherwise they are built again. The database is not changed back. If the old version does not fit it, remove the demo and create it again.

---

## 9. Environment Strategy

OpsPilot should use a small number of clearly defined environments.

| Environment | Purpose | Infrastructure |
|---|---|---|
| Local | Development | Docker Compose |
| Test / CI | Automated tests | Ephemeral containers and test services |
| Demo | Trial of the deployment and public demo | AWS |

There is no staging (D-55). The demo has an AWS account that holds nothing else.

### 9.1 Environment Configuration

Each environment must define:

- Application environment.
- Database connection.
- Authentication configuration.
- Encryption key.
- AI provider settings.
- Integration settings.
- Logging configuration.
- Resource limits.
- Allowed origins.
- External URL configuration.

Environment-specific configuration must not be hardcoded into application code.

### 9.2 Configuration Precedence

A recommended configuration order:

1. Application defaults.
2. Environment-specific configuration files.
3. Environment variables.
4. Secure secret providers.

The application should follow standard ASP.NET Core configuration conventions.

Sensitive values must not be included in committed configuration files.

---

## 10. CI/CD Pipeline

### 10.1 Goals

The CI/CD pipeline should:

- Validate changes.
- Execute automated tests.
- Build application images.
- Scan dependencies and images.
- Publish immutable images.
- Deploy to AWS.
- Verify deployment health.

### 10.2 Continuous Integration

Suggested pipeline:

```mermaid
flowchart TD
    Commit[Push / Pull Request]
    Restore[Restore Dependencies]
    Build[Build Application]
    Unit[Unit Tests]
    Integration[Integration Tests]
    Frontend[Frontend Checks]
    Security[Security Scanning]
    Images[Build Docker Images]

    Commit --> Restore
    Restore --> Build
    Build --> Unit
    Build --> Integration
    Build --> Frontend
    Unit --> Security
    Integration --> Security
    Frontend --> Security
    Security --> Images
```

Recommended checks:

**Backend**

- `dotnet restore`
- `dotnet build`
- `dotnet test`

**Frontend**

- Dependency installation.
- Type checking.
- Linting.
- Unit tests.
- Production build.

**Infrastructure**

- Terraform formatting.
- Terraform validation.
- Static analysis where practical.

**Security**

- Dependency vulnerability scanning.
- Container image scanning.
- Secret scanning.
- Static application security testing where practical.

### 10.3 Continuous Deployment

Suggested deployment flow:

```mermaid
flowchart TD
    CI[Successful CI]
    Build[Build Release Images]
    Push[Push Images to ECR]
    Infra[Apply Infrastructure Changes]
    Migration[Run Database Migrations]
    Deploy[Update ECS Services]
    Health[Verify Health]
    Complete[Deployment Complete]
    Rollback[Rollback Application Release]

    CI --> Build
    Build --> Push
    Push --> Infra
    Infra --> Migration
    Migration --> Deploy
    Deploy --> Health
    Health --> Complete
    Health --> Rollback
```

Infrastructure changes should be reviewed before applying them to shared environments.

Database migrations must be executed in a controlled deployment step.

### 10.4 GitHub Actions

GitHub Actions is the preferred initial CI/CD platform.

The pipeline should use:

- GitHub-hosted runners where practical.
- AWS IAM OIDC federation instead of long-lived AWS access keys.
- Restricted repository permissions.
- Environment-specific deployment approvals where necessary.
- Immutable image tags.
- Deployment concurrency controls.

GitHub Actions should not receive unrestricted AWS administrator permissions.

### 10.5 Deployment Verification

After deployment, verify:

- API health endpoint.
- Database connectivity.
- Worker availability.
- Background job processing.
- Frontend availability.
- Synthetic telemetry availability.
- AI provider connectivity, where applicable.
- Application logs for startup errors.

A successful ECS deployment does not necessarily mean the application is functioning correctly.

---

## 11. Application Health and Monitoring

### 11.1 Health Endpoints

The API should expose separate health endpoints.

Suggested endpoints:

```text
GET /health/live
GET /health/ready
```

**Liveness**

Indicates whether the application process is alive.

It should not depend on every external service being available.

**Readiness**

Indicates whether the application can accept requests.

It fails while PostgreSQL is unreachable or lacks migrations that this version needs.

The Worker exposes the same `/health/live` and `/health/ready` endpoints through a minimal ASP.NET Core health-check host on an internal port that is not published outside the container network. Liveness fails when the job-polling loop has not advanced for two minutes plus the polling interval (`OPEN_DECISIONS.md` D-07). Long jobs and an unreachable database do not fail it. Compose only marks the container `unhealthy`; it does not restart it.

### 11.2 Application Logging

Use structured logging.

Logs should include:

- Timestamp.
- Log level.
- Application component.
- Environment.
- Correlation ID.
- Investigation ID where applicable.
- Job ID where applicable.
- Error category.

Logs must not include:

- API keys.
- Passwords.
- Authentication tokens.
- Raw credentials.
- Unredacted sensitive telemetry.

### 11.3 Operational Metrics

Monitor at least:

**API**

- Request count.
- Request latency.
- Error rate.
- Active requests.

**Worker**

- Pending jobs.
- Job processing duration.
- Failed jobs.
- Retry count.
- Lease expiration count.
- Worker availability.

**Database**

- Connection count.
- CPU utilization.
- Storage usage.
- Query latency.
- Connection failures.

**AI**

- Provider request count.
- Provider latency.
- Provider failures.
- Token consumption.
- Estimated request cost.
- Structured output validation failures.

### 11.4 Alerting

The hosted demo should have alerts for:

- API availability failures.
- Repeated Worker failures.
- Database connectivity problems.
- High database utilization.
- Excessive AI provider failures.
- Unexpected resource consumption.

Alerting should focus on issues that require action.

Avoid building an elaborate monitoring platform for a small demo environment.

---

## 12. Resource and Cost Management

### 12.1 Hosted Demo Constraints

The public demo is a portfolio environment, not an unrestricted public service.

Apply limits to:

- ECS task count.
- CPU and memory.
- Database size.
- Database connections.
- Request rates.
- Investigation concurrency.
- AI token usage.
- Telemetry query volume.
- Log retention.

### 12.2 AWS Cost Control

Use:

- Small initial ECS task sizes.
- Small RDS instance sizes.
- Appropriate log retention.
- ECR lifecycle policies.
- AWS Budgets.
- CloudWatch billing and resource alarms.
- Automated cleanup of temporary resources.

Avoid unnecessary always-on services.

Do not enable expensive infrastructure features without a clear requirement.

### 12.3 Demo Availability

Decided 2026-12-30 (D-47): the hosted demo runs only for a trial. The demo on the website is always available.

If cost becomes a concern, infrastructure automation may support controlled shutdown and startup.

Before stopping resources, ensure that the public demo communicates its availability state clearly.

Database persistence and backup requirements must be considered before scheduling shutdown.

---

## 13. Deployment Security Checklist

### 13.1 General

- [ ] No secrets committed to source control.
- [ ] Containers run as non-root users.
- [ ] Images use pinned versions.
- [ ] Runtime secrets are injected securely.
- [ ] TLS is enabled for public endpoints.
- [ ] Internal services are not publicly exposed.
- [ ] Application logs are sanitized.
- [ ] Resource limits are configured.
- [ ] Health checks are implemented.

### 13.2 Self-hosted

- [ ] PostgreSQL uses persistent storage.
- [ ] Encryption key is stored outside the database.
- [ ] Credentials are encrypted at rest where applicable.
- [ ] Reverse proxy trusts only configured proxy headers.
- [ ] Reverse proxy does not pass on `/health`.
- [ ] Database backups are configured.
- [ ] Restore procedure has been tested.
- [ ] Upgrade procedure is documented.
- [ ] Network access is restricted.
- [ ] No external OpsPilot dependency exists.

### 13.3 AWS

- [ ] RDS is not publicly accessible.
- [ ] ECS tasks use restricted IAM roles.
- [ ] Secrets Manager permissions follow least privilege.
- [ ] ECR repositories have lifecycle policies.
- [ ] AWS resources use appropriate encryption.
- [ ] The load balancer is private and accepts only CloudFront.
- [ ] Database security group accepts only application traffic.
- [ ] GitHub Actions uses OIDC federation.
- [ ] Terraform state is protected.
- [ ] CloudWatch retention is configured.
- [ ] AWS Budget alerts are configured.

### 13.4 Hosted Demo

- [ ] Only synthetic telemetry is used.
- [ ] No customer credentials are accepted.
- [ ] Demo data is isolated.
- [ ] Request limits are enabled.
- [ ] `Demo:Mode` is `Recorded`, and no AI provider exists.
- [ ] Sensitive information is not exposed.
- [ ] All six recordings can be opened.

---

## 14. Operational Recovery

### 14.1 API Failure

Procedure:

1. Check container or ECS task status.
2. Inspect application logs.
3. Verify database connectivity.
4. Check configuration and secret availability.
5. Restart or redeploy the API if necessary.
6. Verify readiness and API functionality.

### 14.2 Worker Failure

Procedure:

1. Check Worker process status.
2. Inspect Worker logs.
3. Inspect pending and leased jobs.
4. Verify PostgreSQL availability.
5. Check lease expiration and retry behavior.
6. Restart the Worker.
7. Verify that pending jobs resume processing.

The database-backed job queue must support recovery from Worker termination without permanently losing jobs.

### 14.3 Database Failure

Procedure:

1. Verify database service availability.
2. Check storage and connection limits.
3. Inspect database logs and monitoring.
4. Restore service connectivity.
5. Verify application health.
6. Restore from backup only when necessary.

Database restoration must follow a documented procedure.

### 14.4 AI Provider Failure

Procedure:

1. Verify provider availability.
2. Check authentication and quota.
3. Inspect provider error responses.
4. Verify request limits and timeouts. A model on your own hardware can need more than the default 240 seconds per call (the timeout of the provider in the workspace, below `AiLimits:MaximumTimeoutSeconds`; `CONFIGURATION.md` §9).
5. Retry only when the error is considered transient.
6. Preserve investigation evidence.
7. Report the failure clearly to the user.

For `Analysis.InvalidOutput`, the Worker log names the places and rules that the answer broke, and evidence names that do not exist, but never its text. If it happens often, choose a stronger model (`AI_EVALUATION.md`).

AI provider failure must not corrupt already collected evidence.

### 14.5 Telemetry Provider Failure

Procedure:

1. Verify integration connectivity.
2. Check credentials and permissions.
3. Check endpoint availability.
4. Inspect query errors and timeouts.
5. Verify query limits.
6. Preserve successfully collected evidence.
7. Mark unavailable evidence sources clearly.

An unavailable integration must not be interpreted as evidence that the underlying system is healthy.

---

## 15. Deployment Documentation Requirements

The repository should include:

```text
docs/
└── deployment/
    ├── LOCAL_DEVELOPMENT.md
    ├── SELF_HOSTED_INSTALLATION.md
    ├── AWS_DEPLOYMENT.md
    ├── UPGRADE_AND_ROLLBACK.md
    └── BACKUP_AND_RESTORE.md
```

These documents may initially contain references to this deployment specification.

Detailed installation instructions should be added when the corresponding deployment workflows are implemented and tested.

Documentation must describe actual supported behavior rather than planned capabilities.

---

## 16. Out of Scope for MVP

The following deployment capabilities are not required initially:

- Kubernetes.
- Helm charts.
- Service mesh.
- Multi-region deployment.
- Cross-region database replication.
- Advanced autoscaling.
- Complex blue-green deployment orchestration.
- Enterprise multi-cluster management.
- Managed OpsPilot control plane.
- Customer infrastructure provisioning.
- Automated customer environment discovery.
- Advanced enterprise backup orchestration.

These capabilities may be reconsidered when actual deployment requirements justify them.

---

## 17. Implementation Order

Recommended implementation sequence:

1. Create API and Worker Dockerfiles.
2. Build a minimal local Docker Compose environment.
3. Add PostgreSQL persistence.
4. Add Prometheus and Loki development services.
5. Add synthetic telemetry generation.
6. Verify API and Worker startup and shutdown behavior.
7. Add persistent volume configuration.
8. Document local configuration and secret handling.
9. Add database migration execution.
10. Add self-hosted installation documentation.
11. Create AWS Terraform foundation.
12. Provision VPC, security groups, ECR, and RDS.
13. Deploy API and Worker to ECS Fargate.
14. Configure CloudFront, the load balancer and TLS.
15. Configure Secrets Manager and IAM roles.
16. Add CloudWatch logging and alarms.
17. Implement GitHub Actions deployment workflow.
18. Add deployment verification and rollback procedures.
19. Apply demo usage and resource limits.
20. Validate the public demo end to end.

The local and self-hosted deployment path should be established before investing heavily in AWS infrastructure.

---

## 18. Guidance for AI Coding Agents

When implementing deployment functionality:

- Follow this document and `ARCHITECTURE.md`.
- Keep API and Worker as separate processes.
- Reuse the same application codebase.
- Keep PostgreSQL as the MVP persistence and job queue infrastructure.
- Do not introduce RabbitMQ or SQS without an explicit architectural decision.
- Keep self-hosted installations independent of OpsPilot Cloud.
- Use Docker Compose for the initial self-hosted deployment.
- Use ECS Fargate for the hosted AWS demo.
- Never put secrets in source control or container images.
- Do not expose internal services publicly by default.
- Use non-root containers.
- Keep AWS infrastructure reproducible through Terraform.
- Avoid introducing Kubernetes or unnecessary infrastructure complexity.
- Do not claim a deployment is production-ready unless its security, recovery, and operational requirements have been tested.
- Keep deployment configuration consistent across environments.
- Update documentation whenever actual deployment behavior changes.

If a deployment requirement conflicts with security or customer data ownership principles, prioritize security and customer control.

---

## 19. Open Questions

The following decisions should be finalized during implementation:

1. Should the initial self-hosted release include Grafana, or only Prometheus and Loki?
2. Should PostgreSQL be bundled in the default Compose deployment or support an external database from the beginning?
3. Decided (ADR 0047): yes, one service each.
4. Decided (D-49): the hosted demo uses no AI provider.
5. Decided (ADR 0047): 0.25 vCPU and 512 MB for each container.
6. Decided (D-47): neither. The demo on AWS is a trial that is created and removed.
7. Which reverse proxy should be recommended for self-hosted installations?
8. Decided (ADR 0047): one day, because the demo holds nothing that must survive.
9. Should the first self-hosted release support HTTPS configuration directly, or require an external reverse proxy?

These decisions should be documented as ADRs when they materially affect the architecture.

---

## 20. Official References

### Docker

- Docker documentation: https://docs.docker.com/
- Docker Compose: https://docs.docker.com/compose/
- Docker build best practices: https://docs.docker.com/build/building/best-practices/
- Docker security: https://docs.docker.com/engine/security/

### .NET

- .NET container images: https://learn.microsoft.com/en-us/dotnet/core/docker/
- ASP.NET Core configuration: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/
- ASP.NET Core health checks: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks

### AWS

- Amazon ECS: https://docs.aws.amazon.com/AmazonECS/latest/developerguide/Welcome.html
- AWS Fargate: https://docs.aws.amazon.com/AmazonECS/latest/developerguide/AWS_Fargate.html
- Network Load Balancer: https://docs.aws.amazon.com/elasticloadbalancing/latest/network/introduction.html
- CloudFront with a private origin: https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/private-content-vpc-origins.html
- Amazon RDS for PostgreSQL: https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/CHAP_PostgreSQL.html
- Amazon ECR: https://docs.aws.amazon.com/AmazonECR/latest/userguide/what-is-ecr.html
- AWS Secrets Manager: https://docs.aws.amazon.com/secretsmanager/latest/userguide/intro.html
- AWS IAM: https://docs.aws.amazon.com/IAM/latest/UserGuide/introduction.html
- AWS Well-Architected Framework: https://docs.aws.amazon.com/wellarchitected/latest/framework/welcome.html

### Terraform

- Terraform documentation: https://developer.hashicorp.com/terraform/docs
- Terraform AWS provider: https://registry.terraform.io/providers/hashicorp/aws/latest/docs

### GitHub Actions

- GitHub Actions: https://docs.github.com/en/actions
- OpenID Connect in AWS: https://docs.github.com/en/actions/security-for-github-actions/security-hardening-your-deployments/configuring-openid-connect-in-amazon-web-services

---

## 21. Document Maintenance

Update this document when:

- Deployment architecture changes.
- New deployment modes are introduced.
- AWS services are added or removed.
- Container build requirements change.
- Secret management changes.
- Database migration procedures change.
- Backup or recovery procedures change.
- CI/CD workflows change.
- Self-hosted installation requirements change.

This document describes the intended deployment architecture for the OpsPilot MVP and should remain consistent with the implemented system.
