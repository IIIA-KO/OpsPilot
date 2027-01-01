# OpsPilot

**Know why it broke, and see the evidence.** You describe an incident and choose a time range. OpsPilot reads the metrics and logs of that time from your Prometheus and Loki, and an AI of your choice explains the likely cause and cites the evidence for it. Your team turns the result into a root cause document.

> **Beta.** OpsPilot is at an early stage. It has been tested with sample data, but not yet with the systems of real teams, and settings and the API can still change.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="frontend/opspilot-site/src/assets/app-dark.png">
  <img alt="An investigation in OpsPilot: the problem, the likely cause and the evidence" src="frontend/opspilot-site/src/assets/app-light.png">
</picture>

## What it does and what it never does

- **You host it.** It runs with Docker on your own computer or server. There is no OpsPilot account, and it sends no usage data.
- **You choose the AI.** Anthropic, Google Gemini, OpenAI, or a model on your own machines. The models of OpenAI are supported but not tested yet ([tested models](docs/AI_EVALUATION.md)). Nothing is sent to an AI until an owner or admin allows it. Without an AI, OpsPilot still collects the evidence.
- **Every claim can be checked.** OpsPilot rejects an analysis that cites evidence which does not exist.
- **It only reads.** It never changes the systems that it observes, and the AI cannot run commands.
- **It can be wrong.** An analysis is a suggestion with a stated confidence, not a proof.

## Quick start

You need [Docker](https://docs.docker.com/get-started/get-docker/) with Compose 2.24.4 or newer, and a terminal on macOS, Linux or WSL.

```bash
git clone https://github.com/IIIA-KO/OpsPilot.git
cd OpsPilot
./setup.sh
```

The first start builds everything and takes a few minutes. Then:

1. Open <http://localhost:8080>, enter the setup code that the script printed, and create your account.
2. Connect the sample data under **Integrations**, without credentials: Prometheus at `http://prometheus:9090` and Loki at `http://loki:3100`.
3. Break the sample shop: `curl -X POST http://localhost:8090/incidents/database-timeout/start`
4. Wait about three minutes, then open an investigation for that time.

For the analysis, add an AI provider with your own key under **AI settings**. Without one, you still get the evidence. `./setup.sh stop` stops everything and keeps your data.

This setup is for your own computer only.

## Documentation

| I want to | Read |
|---|---|
| Install it, step by step | [Install OpsPilot](frontend/opspilot-site/src/content/docs/docs/install.mdx) |
| Run it for my team | [Run it for your team](frontend/opspilot-site/src/content/docs/docs/production.mdx) |
| Know what is stored and sent | [Security and privacy](frontend/opspilot-site/src/content/docs/docs/security.md) |
| Build and test it from source | [Local development](docs/LOCAL_DEVELOPMENT.md) |
| See the AWS setup of the demo | [Deployment](docs/DEPLOYMENT.md#8-aws-hosted-demo-architecture) |
| Understand how it is built | [Architecture](docs/ARCHITECTURE.md) and [decisions](docs/adr/) |
| See what is planned | [Implementation plan](docs/IMPLEMENTATION_PLAN.md) |

The user guide lives in `frontend/opspilot-site` and is built into a website. The files in `docs/` are the specifications for building OpsPilot.

## How it works

```mermaid
flowchart LR
  Browser["Browser<br>React"] --> API["API<br>ASP.NET Core"]
  API --> DB[("PostgreSQL<br>data and job queue")]
  Worker["Worker<br>.NET"] --> DB
  Worker -- "reads" --> Sources["Your Prometheus<br>and Loki"]
  Worker -- "redacted evidence" --> AI["Your AI provider"]
```

The API stores a new investigation and a job in the database. The Worker takes the job, collects the evidence, masks the secrets that it recognizes, and asks the AI for an analysis. The two are separate processes from one codebase.

Some parts that may interest you as an engineer:

- **A job queue in PostgreSQL**, without a message broker. Workers claim jobs with `FOR UPDATE SKIP LOCKED`, hold them with leases and retry a limited number of times. [Decision 0004](docs/adr/0004-postgresql-job-queue.md)
- **AI output is untrusted input.** It must match a schema, and every evidence reference must belong to the same investigation. The AI can ask for more evidence only from a fixed, read-only list. [Decision 0039](docs/adr/0039-ai-requests-more-evidence.md)
- **Addresses that users enter are checked** after the name is resolved, and OpsPilot connects to exactly the address that it checked. This stops a user from reaching internal systems through the server. [Decision 0023](docs/adr/0023-integration-endpoint-validation.md)
- **Stored passwords and AI keys are encrypted**, and the key is kept outside the database. [Decision 0030](docs/adr/0030-credential-encryption.md)
- **Tests run against a real PostgreSQL** in containers, and separate tests enforce the dependencies between the projects.

Built with C# and .NET 11, EF Core, PostgreSQL, React, TypeScript and Docker Compose.

## Contributing and security

Read [CONTRIBUTING.md](CONTRIBUTING.md) before you open a pull request. Please report security problems privately, as [SECURITY.md](SECURITY.md) explains.

## License

[AGPL-3.0](LICENSE)
