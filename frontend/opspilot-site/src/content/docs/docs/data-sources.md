---
title: Connect Prometheus and Loki
description: Add your own data sources, allow private addresses, and check that OpsPilot finds your metrics.
---

OpsPilot reads metrics from Prometheus and logs from Loki. Owners and admins add them under **Integrations**.

## Add a data source

1. Open **Integrations** and choose **Add**.
2. Choose the type, and enter a name and the **Base URL**, for example `https://prometheus.example.com`. Do not add `/api/v1`.
3. If the server asks for credentials, choose **Bearer token** or **User name and password** under **Access**. OpsPilot stores them encrypted and never shows them again.
4. Choose **Save and test**.

With an address that starts with `http://`, the credentials and the logs travel unencrypted. Use it only inside a network that you trust.

An account that can only read is enough. OpsPilot never writes to a data source.

## Allow a private address

OpsPilot refuses private addresses such as `10.0.0.5` or `192.168.1.20` until the person who runs the server allows them. Without this rule, a user could make the server call other systems in your network.

Create a file `docker-compose.override.yml` next to `docker-compose.yml`. The API tests connections and the Worker collects the evidence, so both need the setting:

```yaml
x-allowed: &allowed
  Security__IntegrationEndpoints__AllowedHosts__0: prometheus.internal.example.com
  Security__IntegrationEndpoints__AllowedHosts__1: loki.internal.example.com

services:
  api:
    environment: *allowed
  worker:
    environment: *allowed
```

Then apply it:

```bash
docker compose up -d
```

- To allow a whole network, use `Security__IntegrationEndpoints__AllowedNetworks__0: 10.20.0.0/16` instead. A single IP address goes there too, as `10.0.0.5/32`. `AllowedHosts` takes names only.
- These settings do not work in `.env`.
- `localhost`, `127.0.0.1` and `169.254.x.x` are always refused.

:::note
Docker reads the override file by itself only if you use no `-f` option. With the commands from [the installation](/docs/install/), add `-f docker-compose.override.yml` after the other files, and count from `AllowedHosts__2`, because `docker-compose.dev.yml` uses 0 and 1.
:::

:::caution
This opens **all ports** of the host or network to the owners and admins of every workspace. Name single hosts if you can. Wide ranges such as `172.16.0.0/12` can include Docker's own networks, and with them the database of OpsPilot.
:::

### Prometheus on the same computer

Inside a container, `localhost` is the container itself. Use `http://host.docker.internal:9090` as the base URL and allow the host `host.docker.internal`. On Linux, Prometheus must also listen on the address of the Docker network, often `172.17.0.1`, and not only on `127.0.0.1`.

Do not let it listen on `0.0.0.0` unless a firewall blocks the port from outside. Prometheus has no sign-in by default.

## What OpsPilot looks for in Prometheus

OpsPilot asks three questions per service. It uses the first metric that a service has:

| Question                                      | Metrics                                                                                                                                                  |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Requests per second                           | `http_requests_total`, `http_request_duration_seconds_count`, `http_server_request_duration_seconds_count`                                               |
| Server errors per second                      | `http_requests_total` with the label `status`, `code` or `status_code`, or `http_server_request_duration_seconds_count` with `http_response_status_code` |
| Response time that 95% of requests stay under | the histograms `http_request_duration_seconds` and `http_server_request_duration_seconds`                                                                |

The last names are those of OpenTelemetry. Metrics with other names are not read. The investigation then shows "No data" for that question.

## What OpsPilot looks for in Loki

It collects error lines. A line counts as an error if its `level`, `detected_level` or `severity` says so, for example `error` or `critical`. If a line has no level, OpsPilot looks for words such as "error" or "exception" in the text.

## The service label

OpsPilot groups everything by service. It expects the name of the service in a label called `service`, in both Prometheus and Loki. In Loki it must be a stream label.

If your label has another name, such as `job` or `app`, enter it under **Service label** when you add the data source. This is the most common reason why a connection works but an investigation finds nothing.

To check your label, run this in Prometheus with your own label name. It must list your services:

```text
sum by (service) (rate(http_requests_total[5m]))
```

## Change, disable or delete

- **Disable** keeps the settings but blocks new investigations with this source.
- **Delete** erases the stored credentials. Evidence that was already collected stays.
- If you change the address, you have to enter the credentials again. This keeps a password from going to another server.
