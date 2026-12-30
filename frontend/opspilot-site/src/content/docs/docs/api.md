---
title: Use the API
description: Start investigations and read results from a script.
---

Everything in the browser goes through an HTTP API under `/api/v1`. You can use the same API from a script, for example to start an investigation when an alert fires.

There are no API keys. A script signs in with an email and a password, like a person. Create an account for it with the role **Member**, so that it cannot change settings.

## Sign in

These examples need `curl` and [`jq`](https://jqlang.org/). Use Bash or Zsh. Replace the address with your own.

```bash
API=http://localhost:8080/api/v1

token() { curl -s -b cookies.txt -c cookies.txt "$API/auth/antiforgery" | jq -r .token; }

post() {
  curl -s -b cookies.txt -c cookies.txt \
    -H "X-CSRF-TOKEN: $(token)" -H "Content-Type: application/json" \
    --data-binary @- "$API/$1"
}

touch cookies.txt && chmod 600 cookies.txt
```

Every request that changes something needs a token in the header `X-CSRF-TOKEN`. `post` fetches a new one each time.

```bash
printf 'Password: '; read -rs OPSPILOT_PASSWORD; echo; export OPSPILOT_PASSWORD
jq -n '{email: "you@example.com", password: env.OPSPILOT_PASSWORD}' | post auth/login
unset OPSPILOT_PASSWORD
```

The answer contains your workspaces. Keep the ID of the first one:

```bash
WORKSPACE=$(curl -s -b cookies.txt "$API/auth/me" | jq -r '.workspaces[0].id')
```

`cookies.txt` signs in as you. Delete it when you are done.

## Start an investigation

Find the IDs of the data sources:

```bash
curl -s -b cookies.txt "$API/workspaces/$WORKSPACE/integrations" | jq -r '.items[] | "\(.id)  \(.name)"'
```

This starts an investigation of the last 15 minutes with all of them:

```bash
SOURCES=$(curl -s -b cookies.txt "$API/workspaces/$WORKSPACE/integrations" | jq '[.items[].id]')

INVESTIGATION=$(jq -n --argjson sources "$SOURCES" '{
  title: "Orders time out",
  description: "Many orders fail after a long wait.",
  impact: "Customers cannot place orders.",
  timeRange: { from: (now - 900 | todate), to: (now | todate) },
  integrationIds: $sources
}' | post "workspaces/$WORKSPACE/investigations" | jq -r .id)
```

`impact` is optional. To look at one service only, add `"context": { "serviceName": "payment-api" }`.

If your script may send the same request twice, add a header `Idempotency-Key` with a value of your own. OpsPilot then returns the first investigation instead of starting a second one. A key counts for 24 hours.

## Wait for the result

```bash
curl -s -b cookies.txt "$API/workspaces/$WORKSPACE/investigations/$INVESTIGATION" | jq '{status, failure}'
```

`status` is `pending`, `running`, `completed`, `failed` or `cancelled`. Ask every few seconds, not more often. When it is `completed`, read the analysis:

```bash
curl -s -b cookies.txt "$API/workspaces/$WORKSPACE/investigations/$INVESTIGATION/result" |
  jq '{summary: .analysis.summary, confidence: .analysis.overallConfidence.level}'
```

The texts come from an AI. Show them as plain text and never as HTML, and do not let a script act on them.

## Other addresses

All of them start with `/api/v1/workspaces/{workspaceId}`.

| Request                                   | What it does                      |
| ----------------------------------------- | --------------------------------- |
| `GET /investigations`                     | List investigations               |
| `POST /investigations/{id}/cancel`        | Stop one                          |
| `POST /investigations/{id}/retry`         | Continue a failed one             |
| `GET /investigations/{id}/evidence`       | List the evidence                 |
| `GET /investigations/{id}/results`        | List all versions of the analysis |
| `GET /investigations/{id}/ai-requests`    | List what was sent to the AI      |
| `POST /investigations/{id}/analysis-runs` | Analyze the same evidence again   |
| `GET /investigations/{id}/rca-document`   | Read the RCA document             |

An installation on your own computer with `docker-compose.dev.yml` shows the complete list at [http://localhost:8080/scalar](http://localhost:8080/scalar). A server for your team does not serve this page.

## Errors

An error has a fitting HTTP status and a body with a stable `code`:

| Status | Usual reason                                      |
| ------ | ------------------------------------------------- |
| 400    | A value is wrong, or the token is missing         |
| 401    | Not signed in, or the session has ended           |
| 403    | Your role does not allow this                     |
| 404    | It does not exist, or it is not in your workspace |
| 409    | It does not fit the current state                 |
| 429    | Too many requests. Wait a minute                  |

## Sign out

```bash
printf '{}' | post auth/logout
rm cookies.txt
```
