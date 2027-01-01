---
title: Solve problems
description: Common messages and what to do about them.
---

Start with the state and the logs. OpsPilot masks the secrets that it recognizes, but read the logs before you share them:

```bash
docker compose ps -a
docker compose logs --tail 100 migrate api worker
```

If you started OpsPilot with `./setup.sh`, write `./setup.sh compose` instead of `docker compose` in every command of this guide, for example `./setup.sh compose ps -a`. Otherwise Docker applies the settings for a server and restarts containers with them.

## Starting

**"Docker does not answer"**
Docker is installed but not running. Start Docker Desktop, or on Linux run `sudo systemctl start docker`. If it is running, your Linux user may not be allowed to use it. [Docker explains how to change that](https://docs.docker.com/engine/install/linux-postinstall/).

**"./setup.sh: No such file or directory"**
The terminal is in another folder. Go to the folder that contains `docker-compose.yml`.

**"Set POSTGRES_PASSWORD"**
The file `.env` is missing or has no password. `./setup.sh prepare` creates one.

**"Set POSTGRES_APP_PASSWORD"**
Your installation is older than the second database account. On a single computer run `./setup.sh`. On a server follow [Add the second database account](/docs/backup/#add-the-second-database-account).

**"There is already a database, but .env has no password for it"**
OpsPilot ran here before. Put the old `.env` back. If you do not need the old accounts and investigations, [remove them](/docs/install/#stop-start-and-remove) and start again. That needs any value as the password, for example `POSTGRES_PASSWORD=x POSTGRES_APP_PASSWORD=x ./setup.sh compose down --volumes`.

**"port is already allocated"**
Another program uses the port. Stop it. For the additional ports you can also choose others in `.env`: `POSTGRES_PORT`, `PROMETHEUS_PORT`, `LOKI_PORT` and `SHOP_PORT`.

**`migrate` failed with "password authentication failed"**
The password in `.env` is not the one from the first start. Put the old one back.

**`api` or `worker` stops right after the start**
A setting is not allowed. `docker compose logs api worker` names it.

**The encryption key cannot be read (Linux)**
Run `chmod 644 secrets/credential_encryption_key`. The folder around it stays closed to other users.

## Signing in

**The site does not open, or answers with "This server accepts HTTPS requests only"**
Outside a development setup, OpsPilot needs a proxy with HTTPS. See [Run it for your team](/docs/production/). If the proxy is there, `ReverseProxy__TrustedProxies__0` has the wrong address.

**The setup code is not accepted**
It works for 24 hours, and only the newest one counts. Create a new one with `./setup.sh code`, or on a server with `docker compose run --rm migrate create-setup-code`. If the page says that there is already an owner, sign in or ask that person for an invitation.

**"The email or password is not correct", but it is**
The account may be locked after five wrong attempts. Wait 15 minutes, or run `reset-password`. See [On the server](/docs/people/#on-the-server).

**Everybody was signed out**
This happens after 12 hours, or when the volume with the cookie keys was deleted.

## Data sources

**"The base URL points to an address that is not allowed"**
It is a private address. The operator has to [allow it](/docs/data-sources/#allow-a-private-address).

**"The integration could not be reached"**
OpsPilot gives the same answer for a wrong name, a closed port and a refused address, so that nobody can explore your network with it. Check that:

- The address is not `localhost`. See [Prometheus on the same computer](/docs/data-sources/#prometheus-on-the-same-computer).
- A private address is allowed for both `api` and `worker`.
- The server itself reaches the address.

**"The provider returned an unexpected response. Check the base URL"**
Often there is a sign-in page or a redirect at this address. Enter the final address, without `/api/v1`.

**The connection works, but the investigation shows "No data"**
Usually the name of the service is in another label. See [The service label](/docs/data-sources/#the-service-label). Otherwise your metrics have [other names](/docs/data-sources/#what-opspilot-looks-for-in-prometheus), or nothing happened in this time range.

## AI

**"AI analysis is not enabled for this workspace"**
Follow [Choose an AI](/docs/ai-providers/), then choose **Retry** on the investigation. The evidence is still there.

**"The AI provider rejected the API key"**
Enter the key again. Check that it belongs to this service and is still active.

**"The account at the AI provider has no credit left or has reached its spend limit"**
Add credit at your provider. A subscription for a chat product usually does not include the API.

**"The AI provider does not know the configured model or address"**
Copy the exact model name from the provider's documentation.

**"The AI provider did not answer in time"**
Raise the timeout of the provider. With your own model, also raise the [two limits in `.env`](/docs/ai-providers/#your-own-model).

**"The analysis did not fit in the configured AI output limit"**
Raise **Most tokens to receive** on the page of the provider.

**"The AI provider did not return a valid analysis, even after one correction"**
The model did not follow the required form. Try again, or use a stronger model.

**The analysis misses the obvious cause**
Look at the list of evidence. If the important line is not there, the AI could not know it. Use a shorter time range, describe the problem more precisely, or [let the AI ask for more](/docs/ai-providers/#let-the-ai-ask-for-more).
