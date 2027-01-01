---
title: Change settings
description: The settings of the server, their defaults, and where to put them.
---

Owners and admins change most things in OpsPilot itself: data sources, AI providers and people. This page is about the settings of the server.

## Where a setting goes

There are two places, and it matters which one you use:

- **`.env`** works only for the settings in the first table below.
- **`docker-compose.override.yml`** works for everything else. Create it next to `docker-compose.yml`:

  ```yaml
  services:
    api:
      environment:
        Authentication__Cookie__AbsoluteExpirationHours: 8
    worker:
      environment:
        Retention__EvidenceDays: 30
  ```

The service `migrate` runs the account commands. It can have settings of its own in the same way.

Then run the command that you start OpsPilot with again. `./setup.sh` reads both files too.

Two underscores separate the parts of a name. OpsPilot checks the settings when it starts and stops with an explanation if a value is not allowed. You find it with `docker compose logs api worker`.

## Settings for `.env`

| Setting                                     | Default        | Meaning                                                                 |
| ------------------------------------------- | -------------- | ----------------------------------------------------------------------- |
| `POSTGRES_PASSWORD`                         | none, required | Password of the account that owns the database. Letters and digits only |
| `POSTGRES_APP_PASSWORD`                     | none, required | Password of the account that OpsPilot works with. Letters and digits    |
| `Security__AiEndpoints__AllowedHosts__0`    | none           | A private host that may be used as an AI provider                       |
| `Security__AiEndpoints__AllowedNetworks__0` | none           | The same for a network, such as `10.20.0.0/16`                          |
| `AiLimits__MaximumTimeoutSeconds`           | 300            | Longest time that a provider may get for one answer                     |
| `AiLimits__MaximumInputTokens`              | 200000         | Highest input limit that a provider may have                            |
| `AiLimits__MaximumOutputTokens`             | 32000          | Highest output limit that a provider may have                           |
| `AiLimits__MaximumConcurrentRequests`       | 3              | AI requests at the same time                                            |
| `AiLimits__MaximumProvidersPerWorkspace`    | 10             | AI providers in one workspace                                           |
| `AiLimits__MaximumAnalysesPerInvestigation` | 10             | Analyses of one investigation                                           |
| `BackgroundJobs__AnalysisTimeLimitSeconds`  | 720            | Longest time for a whole analysis, with corrections and waiting         |
| `EvidenceRequests__MaximumRounds`           | 2              | How often the AI may ask for more evidence. Each round is one more call |
| `EvidenceRequests__MaximumRequests`         | 6              | How many requests in total                                              |
| `EvidenceRequests__MaximumRequestsPerRound` | 3              | How many requests in one round                                          |
| `EvidenceRequests__MaximumLookbackMinutes`  | 60             | How far before the time range the AI may look                           |

## Settings for the API

| Setting                                                                         | Default | Meaning                                                                                                                   |
| ------------------------------------------------------------------------------- | ------- | ------------------------------------------------------------------------------------------------------------------------- |
| `Authentication__Cookie__ExpireMinutes`                                         | 60      | Minutes without activity until a person is signed out                                                                     |
| `Authentication__Cookie__AbsoluteExpirationHours`                               | 12      | Hours after which everybody has to sign in again                                                                          |
| `Authentication__Password__RequiredLength`                                      | 12      | Shortest password. Set it for `migrate` too, because the account commands run there                                       |
| `Authentication__Lockout__MaxFailedAccessAttempts`                              | 5       | Wrong passwords until an account is locked                                                                                |
| `Authentication__Lockout__LockoutMinutes`                                       | 15      | How long it stays locked                                                                                                  |
| `Investigations__MaximumTimeRangeHours`                                         | 24      | Longest time range of an investigation                                                                                    |
| `RateLimiting__InvestigationCreation__PermitLimit`                              | 10      | New investigations per minute                                                                                             |
| `DataProtection__Certificate__Path` and `DataProtection__Certificate__Password` | none    | A PKCS#12 file with an RSA certificate. OpsPilot encrypts new cookie keys with it. Without it they are stored unencrypted |
| `ReverseProxy__TrustedProxies__0`                                               | none    | Address of your proxy. See [Run it for your team](/docs/production/)                                                      |

To use a certificate, put the file into the folder `secrets`, make it readable with `chmod 644`, and give it to the API in `docker-compose.override.yml`:

```yaml
services:
  api:
    environment:
      DataProtection__Certificate__Path: /run/cookie-keys.pfx
      DataProtection__Certificate__Password: ${COOKIE_CERTIFICATE_PASSWORD}
    volumes:
      - ./secrets/cookie-keys.pfx:/run/cookie-keys.pfx:ro
```

Write the password after `COOKIE_CERTIFICATE_PASSWORD=` in `.env`. Keys that already exist stay unencrypted until they are replaced.

## Settings for the Worker

| Setting                                 | Default | Meaning                                                                                                        |
| --------------------------------------- | ------- | -------------------------------------------------------------------------------------------------------------- |
| `Retention__EvidenceDays`               | 90      | Days until the evidence of a finished investigation is deleted, together with the text that was sent to the AI |
| `Retention__AuditEventsDays`            | 365     | Days until events are deleted                                                                                  |
| `Retention__FinishedJobsDays`           | 30      | Days until the records of finished background jobs are deleted                                                 |
| `BackgroundJobs__MaximumConcurrentJobs` | 3       | Investigations and analyses at the same time                                                                   |
| `Evidence__MaximumEvidenceItems`        | 200     | Pieces of evidence per investigation                                                                           |
| `Evidence__MaximumLogEntries`           | 100     | Log lines among them                                                                                           |

## Settings for both

Give these the same value for `api` and `worker`:

| Setting                                              | Default | Meaning                                                                                       |
| ---------------------------------------------------- | ------- | --------------------------------------------------------------------------------------------- |
| `Security__IntegrationEndpoints__AllowedHosts__0`    | none    | A private host that may be used as a data source                                              |
| `Security__IntegrationEndpoints__AllowedNetworks__0` | none    | The same for a network                                                                        |
| `Security__Redaction__AdditionalPatterns__0`         | none    | A rule of your own for masking. See [Add your own masking rules](#add-your-own-masking-rules) |
| `Integrations__MaximumTimeoutSeconds`                | 120     | Longest time that a data source may get for one answer                                        |
| `Integrations__MaximumConcurrentRequests`            | 10      | Requests to data sources at the same time                                                     |

Allowing a data source host has consequences. Read [Allow a private address](/docs/data-sources/#allow-a-private-address) first.

## Add your own masking rules

If your logs contain secrets or personal data that OpsPilot does not recognize, describe them with a regular expression. The part in the group `secret` is masked:

```yaml title="docker-compose.override.yml"
x-masking: &masking
  Security__Redaction__AdditionalPatterns__0: 'customer-(?<secret>\d{6})'

services:
  api:
    environment: *masking
  worker:
    environment: *masking
```

Without such a group, the whole match is masked. Write `$$` for a `$`, because Compose reads a single one as a variable. A rule applies to evidence that is collected from then on, and again to everything that is sent to an AI.
