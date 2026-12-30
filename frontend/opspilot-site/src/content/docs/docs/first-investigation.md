---
title: Your first investigation
description: Break the sample shop on purpose and let OpsPilot find out why.
---

This page uses the sample shop from [the installation](/docs/install/). You break the shop, see the problem yourself, and then let OpsPilot look for the cause. If you only want to see the result, [open the demo](/demo/).

## 1. Connect an AI

You can skip this step. OpsPilot then collects the evidence, and the investigation ends as **Failed** with the reason that no AI analysis is enabled. The evidence stays readable.

To get an analysis, follow [Choose an AI](/docs/ai-providers/). It takes a few minutes and a key from your AI provider.

## 2. Break the shop

The shop runs normally until you start an incident. List the six incidents:

```bash
curl -s http://localhost:8090/incidents
```

Start one of them:

```bash
curl -X POST http://localhost:8090/incidents/database-timeout/start
```

Wait about three minutes, so that there is something to find.

## 3. Look at it yourself

Open Prometheus at [http://localhost:9090](http://localhost:9090) and run this query in the **Graph** view:

```text
histogram_quantile(0.95, sum by (service, le) (rate(http_request_duration_seconds_bucket[1m])))
```

The response times of some services rise.

## 4. Start the investigation

In OpsPilot, open **Investigations**, choose **New** and fill in the form as a person who only sees the symptoms:

- **Title:** Orders time out
- **What is going wrong?** Many orders fail after a long wait, and product pages are slow.
- **What bad effect does it have?** Customers cannot place orders.
- **Time range:** Last 15 minutes
- **Data sources:** both

Choose **Start the investigation**. The page shows each step while it runs. Collecting takes a few seconds. The analysis takes from a few seconds to a few minutes, depending on the model.

## 5. Read the result

Start with **Problem and result**, then **Cause chain**. Choose an evidence number such as `E14` to see the metric or log line behind a statement.

Did it find the cause? In this incident, all database connections of `inventory-service` are in use, so requests wait and then fail.

[Read a result](/docs/investigations/) explains every part of the page.

## 6. Repair the shop

```bash
curl -X POST http://localhost:8090/incidents/stop
```

Wait a few minutes before you start another incident, or choose an exact time range. Otherwise the new investigation also sees the old problem.
