import { createServer } from "node:http";

// Docker Desktop reaches the loopback address of this computer; on Linux a container cannot.
const address = process.platform === "linux" ? "0.0.0.0" : "127.0.0.1";

interface Item {
  id: string;
  type: string;
  timestamp?: string;
}
interface ChatRequest {
  messages: { content: string }[];
  response_format?: { json_schema: { schema: { properties: object } } };
}

function report(evidence: Item[]) {
  const names = (type: string, count: number) =>
    evidence
      .filter((item) => item.type.toLowerCase() === type)
      .slice(0, count)
      .map((item) => item.id);
  const logs = names("log", 9);
  // In the public demo only the service with the cause writes error lines.
  const logsOf = (service: string) => {
    const own = evidence
      .filter(
        (item) =>
          item.type.toLowerCase() === "log" &&
          JSON.stringify(item).includes(`"${service}"`),
      )
      .slice(0, 5)
      .map((item) => item.id);

    return own.length > 0 ? own : logs.slice(0, 5);
  };
  const metrics = names("metric", 3);
  const all = [...logs, ...metrics];
  const first = all[0] ?? "";
  const lines = evidence.filter((item) => logs.includes(item.id)).slice(0, 7);

  // As long as the answers of a real model, so the pages are tested with realistic text.
  return {
    schemaVersion: "1.2",
    problemStatement:
      "Customers could not place orders. Requests to /orders failed with status 500 after a wait. Scope: unconfirmed.",
    plainExplanation:
      "The service that checks the stock could not reach its database in time, because all of its connections were in use. Orders wait for that check, so they failed. This cause is likely, not confirmed.",
    causeChain: [
      {
        statement: "customers got an error when they placed an order",
        explanation:
          "The orders-service log contains failed requests to /orders. The requests did not fail inside orders-service. They ended while it waited for inventory-service, which points to the stock check.",
        evidenceIds: logsOf("orders-service"),
      },
      {
        statement: "orders-service got no answer from inventory-service",
        explanation:
          "inventory-service refused the stock requests that belong to these orders. Its own log names the reason, which points to its database connections.",
        evidenceIds: logsOf("inventory-service"),
      },
      {
        statement: "all 5 database connections of inventory-service were in use",
        explanation:
          "Every connection of the pool was taken, so new requests waited for 30 seconds and then failed. This is the likely root cause. The evidence does not show what kept the connections busy.",
        evidenceIds: logsOf("inventory-service"),
      },
    ],
    summary: `Log lines show requests to /orders failing because orders-service waited too long for inventory-service. The most likely cause is that inventory-service had no free database connection (5 of 5 in use), and the failure passed up to the customers. The first error is ${first}. Why the connections were all in use is unknown. The metrics show no higher traffic, so more load is unlikely to be the reason.`,
    severityAssessment: {
      level: "High",
      explanation:
        "Customers could not place orders. The share of failed orders is unknown. The error rate metrics show only low values, which conflicts with the logs.",
    },
    impact: [
      {
        description:
          "The included logs contain several errors with status 500 on the route /orders. This is not a full count, because evidence was left out.",
        evidenceIds: logs,
      },
      {
        description: "One GET /stock/{id} request failed with an upstream timeout.",
        evidenceIds: logs.slice(1, 2),
      },
    ],
    timeline: lines.map((item, index) => ({
      time: item.timestamp,
      description:
        index === 0
          ? "orders-service logs the first upstream timeout on POST /orders (status 500)."
          : "inventory-service logs that no database connection was available within 30 seconds.",
      evidenceIds: [item.id],
    })),
    findings: [
      {
        title: "inventory-service reported an exhausted connection pool",
        description:
          "The included log lines say no database connection was available within 30 seconds, with 5 of 5 in use.",
        importance: "High",
        evidenceIds: logs,
      },
      {
        title: "Failures share trace ids across three services",
        description:
          "Several traces show the pool error in inventory-service, then the 503 seen by orders-service, then the 502 at api-gateway.",
        importance: "High",
        evidenceIds: logs.slice(0, 6),
      },
      {
        title: "The request rate did not rise",
        description: "Traffic stayed at its usual level before and during the errors.",
        importance: "Low",
        evidenceIds: metrics,
      },
    ],
    hypotheses: [
      {
        id: "hypothesis-1",
        title: "Connection pool exhaustion in inventory-service",
        description:
          "inventory-service cannot serve /stock/{id} because all 5 database connections are in use, so orders-service gets 503 and api-gateway returns 502 for /orders.",
        reasoning:
          "The logs show this chain within single traces. Why the connections stayed in use is not shown. The metrics conflict with it: latency stayed near 0.24 s despite reported 30-second waits. The metrics may not record these requests, or the logs and metrics may not describe the same traffic.",
        confidence: "Medium",
        supportingEvidenceIds: logs,
        contradictingEvidenceIds: metrics,
        wouldConfirm: [
          "Pool metrics show 5 active connections and waiting requests during the failures.",
          "Traces for the logged trace ids show a wait of about 30 seconds for a connection.",
        ],
        wouldDisprove: [
          "Pool metrics show free connections during the failures.",
          "The logged trace ids belong to test or replayed traffic, not to customer requests.",
        ],
      },
      {
        id: "hypothesis-2",
        title: "Slow database or dependency keeps connections busy",
        description:
          "inventory-service holds its database connections too long because a query or another call made while holding a connection is slow.",
        reasoning:
          "This would explain a full pool without a large traffic increase. No database evidence was supplied. This is mostly an assumption.",
        confidence: "Low",
        supportingEvidenceIds: logs.slice(0, 3),
        contradictingEvidenceIds: metrics.slice(0, 1),
        wouldConfirm: [
          "Database monitoring shows long-running queries, locks or long transactions from inventory-service.",
        ],
        wouldDisprove: ["Queries from inventory-service completed quickly."],
      },
    ],
    correlations: [
      {
        title: "Pool errors, 503 responses and 502 responses share traces",
        description:
          "Trace ids link the inventory-service pool errors to the orders-service 503 lines and the api-gateway 502 lines.",
        relationship: "SharedAttribute",
        confidence: "High",
        evidenceIds: logs.slice(0, 6),
      },
    ],
    recommendedActions: [
      {
        title: "Check whether failures are still happening",
        description:
          "Query the api-gateway and inventory-service logs after the last included line and try to determine how many /orders requests failed. Include the log lines that were left out.",
        type: "Investigation",
        area: "Process",
        priority: "High",
        relatedHypothesisIds: ["hypothesis-1"],
        evidenceIds: logs.slice(0, 3),
        validation: "You have a failure count and a first and last failure time.",
      },
      {
        title: "Give the stock lookup a shorter limit",
        description: "Fail fast and answer from the last known stock.",
        type: "Mitigation",
        area: "Code",
        priority: "Medium",
        relatedHypothesisIds: ["hypothesis-1"],
        evidenceIds: [],
        validation: "Orders succeed while the stock lookup is slow.",
      },
      {
        title: "Alert when the connection pool is nearly full",
        description:
          "Warn at 80% of the connections in use, so that someone looks before orders fail.",
        type: "Prevention",
        area: "Guard",
        priority: "Low",
        relatedHypothesisIds: ["hypothesis-1"],
        evidenceIds: [],
        validation: "A test with a full pool raises the alert.",
      },
    ],
    missingInformation: [
      {
        description: "Pool usage and connection hold times for inventory-service.",
        whyItMatters: "They show whether the pool was full and for how long.",
        suggestedSource: "inventory-service pool metrics",
      },
      {
        description: "Database query times, locks and open sessions.",
        whyItMatters: "They separate slow queries from a connection leak.",
        suggestedSource: "Database monitoring",
      },
    ],
    limitations: [
      "The context was reduced, so some evidence items were left out.",
      "Log counts in this analysis cover only the included lines.",
    ],
    overallConfidence: {
      level: "Medium",
      explanation:
        "Shared trace ids link pool exhaustion to the failed responses. The reason for the exhaustion is unknown, and the latency metrics do not agree with the logs.",
    },
  };
}

function requestsFor(service: string, evidence: Item[]) {
  const times = evidence
    .filter((item) => item.type.toLowerCase() === "log")
    .flatMap((item) => item.timestamp ?? [])
    .sort((a, b) => Date.parse(a) - Date.parse(b));

  return {
    requests: [
      {
        signal: "Logs",
        service,
        from: times.at(0) ?? null,
        // The allowed time ends at a whole second, and the last line can be a fraction later.
        to: times.at(-1)?.replace(/\.\d+/, "") ?? null,
        reason: "Lines before the first timeout can show what it waited for.",
      },
    ],
  };
}

const connectionAnswer = JSON.stringify({ ok: true });

function answer({ messages, response_format }: ChatRequest): string {
  const properties = response_format?.json_schema.schema.properties ?? {};
  if (!("requests" in properties || "hypotheses" in properties)) {
    return connectionAnswer;
  }

  const { evidence } = JSON.parse(messages[1]?.content ?? "{}") as { evidence: Item[] };

  return JSON.stringify(
    "requests" in properties ? requestsFor("orders-service", evidence) : report(evidence),
  );
}

// Speaks just enough of the OpenAI API. No paid model is called.
createServer((request, response) => {
  const chunks: Buffer[] = [];
  request.on("data", (chunk: Buffer) => chunks.push(chunk));
  request.on("end", () => {
    const body = Buffer.concat(chunks).toString();
    const question = body === "" ? undefined : (JSON.parse(body) as ChatRequest);
    const content = question === undefined ? connectionAnswer : answer(question);
    // A real model needs a while, and the page has to show that.
    setTimeout(
      () => {
        response.setHeader("Content-Type", "application/json");
        response.end(
          JSON.stringify({
            id: "1",
            object: "chat.completion",
            model: "fake-model",
            choices: [
              {
                index: 0,
                finish_reason: "stop",
                message: { role: "assistant", content },
              },
            ],
            usage: {
              prompt_tokens: 12_000,
              completion_tokens: 900,
              total_tokens: 12_900,
            },
          }),
        );
      },
      content === connectionAnswer ? 0 : 4_000,
    );
  });
}).listen(18099, address);
