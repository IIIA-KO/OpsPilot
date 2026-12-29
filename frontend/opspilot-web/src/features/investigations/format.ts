import type { Evidence, LogContent, MetricContent, Report, Signal } from "./api";

export const signalNames: Record<Signal, string> = {
  "request-rate": "Request rate",
  "error-rate": "Error rate",
  latency: "Latency",
  "error-logs": "Error logs",
  logs: "Logs",
};

// The AI names a signal "ErrorRate". A refused request can contain any other word.
export function requestedSignal(name: string): string {
  const key = name.replace(/\B[A-Z]/g, "-$&").toLowerCase();

  return Object.hasOwn(signalNames, key) ? signalNames[key as Signal] : name;
}

const number = new Intl.NumberFormat("en", { maximumSignificantDigits: 3 });

export function measure(value: number, unit: string): string {
  if (unit.startsWith("seconds")) {
    return value < 1 ? `${number.format(value * 1000)} ms` : `${number.format(value)} s`;
  }

  return unit.endsWith("/second")
    ? `${number.format(value)}/s`
    : `${number.format(value)} ${unit}`;
}

export function duration(milliseconds: number): string {
  const seconds = Math.max(0, Math.round(milliseconds / 1000));
  const minutes = Math.floor(seconds / 60);

  return minutes === 0
    ? `${String(seconds)} s`
    : `${String(minutes)} min ${String(seconds % 60)} s`;
}

export const count = (value: number, one: string, many = `${one}s`) =>
  `${value.toLocaleString("en")} ${value === 1 ? one : many}`;

export function metricOf(item: Evidence): MetricContent | undefined {
  return item.type === "metric" && item.content !== null
    ? (item.content as MetricContent)
    : undefined;
}

export function logOf(item: Evidence): LogContent | undefined {
  return item.type === "log" && item.content !== null
    ? (item.content as LogContent)
    : undefined;
}

export function serviceOf(labels: Record<string, string>): string | undefined {
  return labels.service ?? labels.service_name ?? labels.job ?? Object.values(labels)[0];
}

// "Error from orders-service: message", as the API writes it.
const logSummary = /^(\S+) from ([^:]+): /;

export function partsOf(item: Evidence): { kind: string; service: string | undefined } {
  const [, severity, source] = logSummary.exec(item.summary ?? "") ?? [];
  if (item.type === "log" && severity !== undefined && source !== undefined) {
    return { kind: severity === "Log" ? "Log" : `${severity} log`, service: source };
  }

  const metric = metricOf(item);

  return {
    kind: item.signal === null ? item.source : signalNames[item.signal],
    service: metric && serviceOf(metric.labels),
  };
}

export function titleOf(item: Evidence): string {
  const { kind, service } = partsOf(item);

  return service === undefined ? kind : `${kind}, ${service}`;
}

const structuredMessage = /"(?:message|msg|@m|error)"\s*:\s*"((?:[^"\\]|\\.)+)/i;

// The summary of a log can end in the middle of its JSON, so it cannot simply be parsed.
export function readableLog(summary: string): string {
  const start = summary.indexOf("{");
  const message =
    start < 0 ? undefined : structuredMessage.exec(summary.slice(start))?.[1];
  if (message === undefined) {
    return summary;
  }

  try {
    return summary.slice(0, start) + (JSON.parse(`"${message}"`) as string);
  } catch {
    return summary;
  }
}

const jsonToken = /"[^"\\]*(?:\\.[^"\\]*)*"|[{}[\],:]|[^\s"{}[\],:]+/g;
const maximumDepth = 20;

// Only adds white space. Parsing and writing again would round long numbers and drop repeated names.
export function indentJson(text: string): string {
  if (!/^\s*[{[]/.test(text)) {
    return text;
  }

  try {
    JSON.parse(text);
  } catch {
    return text;
  }

  const parts: string[] = [];
  let depth = 0;
  let last = "";
  const newLine = () => `\n${"  ".repeat(depth)}`;
  for (const [token] of text.matchAll(jsonToken)) {
    if (token === "{" || token === "[") {
      depth += 1;
      if (depth > maximumDepth) {
        return text;
      }

      parts.push(token, newLine());
    } else if (token === "}" || token === "]") {
      depth -= 1;
      if (last === "{" || last === "[") {
        parts.pop();
        parts.push(token);
      } else {
        parts.push(newLine(), token);
      }
    } else if (token === ",") {
      parts.push(token, newLine());
    } else {
      parts.push(token === ":" ? ": " : token);
    }

    last = token;
  }

  return parts.join("");
}

export function lineOf(item: Evidence): string {
  const metric = metricOf(item);
  if (metric === undefined) {
    return readableLog((item.summary ?? "").replace(logSummary, ""));
  }

  const { minimum, maximum } = metric.calculatedSummary;

  const [lowest, highest] = [
    measure(minimum, metric.unit),
    measure(maximum, metric.unit),
  ];

  return lowest === highest ? `Steady at ${highest}` : `${lowest} to ${highest}`;
}

export const momentOf = (item: Evidence): string =>
  metricOf(item)?.calculatedSummary.maximumAt ?? item.timestamp ?? item.collectedAt;

// The AI can ask for lines that are already stored. Like the API, this keeps the requested copy of them.
export function withoutCopies(items: Evidence[], names: Report["evidenceNames"]) {
  const keyOf = (item: Evidence) =>
    JSON.stringify([item.integrationId, item.timestamp, item.summary, item.content]);
  const requested = new Set(
    items.filter((item) => item.requestId !== null).map((item) => keyOf(item)),
  );
  const named = new Set(Object.values(names));
  const seen = new Set<string>();

  return items.filter((item) => {
    const key = keyOf(item);
    const first = item.requestId !== null && !seen.has(key);
    if (first) {
      seen.add(key);
    }

    return first || !requested.has(key) || named.has(item.id);
  });
}

export type EvidenceGroup = [Evidence, ...Evidence[]];

// The same line often comes from several services in turn, so equal lines are rarely neighbours.
export function groupRepeats(items: Evidence[]): EvidenceGroup[] {
  const groups = new Map<string, EvidenceGroup>();
  for (const item of items) {
    const line = lineOf(item);
    const key =
      item.type === "log" && line !== ""
        ? JSON.stringify([titleOf(item), item.source, item.integrationId, line])
        : item.id;
    const group = groups.get(key);
    if (group === undefined) {
      groups.set(key, [item]);
    } else {
      group.push(item);
    }
  }

  return [...groups.values()];
}

export const citedIn = (report: Report): Set<string> =>
  new Set([
    ...[
      report.causeChain,
      report.impact,
      report.timeline,
      report.findings,
      report.correlations,
      report.recommendedActions,
    ].flatMap((part) => part.flatMap((entry) => entry.evidenceIds)),
    ...report.hypotheses.flatMap((hypothesis) => [
      ...hypothesis.supportingEvidenceIds,
      ...hypothesis.contradictingEvidenceIds,
    ]),
  ]);
