import { workspacePath } from "./renderApp";
import type {
  Evidence,
  Investigation,
  RcaDocument,
  Report,
  Result,
  ResultSummary,
} from "../features/investigations/api";

export const root = `${workspacePath}/investigations`;
export const accountId = "0193f0a0-0000-7000-8000-000000000101";

export const investigation: Investigation = {
  id: "inv1",
  title: "Orders fail with 502",
  description: "Many orders end with an error page.",
  impact: "Customers cannot buy.",
  status: "completed",
  timeRange: { from: "2026-12-29T14:00:00Z", to: "2026-12-29T15:00:00Z" },
  context: null,
  createdAt: "2026-12-29T15:00:05Z",
  startedAt: "2026-12-29T15:00:06Z",
  completedAt: "2026-12-29T15:00:50Z",
  createdByUserId: accountId,
  integrationIds: ["i1"],
  failure: null,
  cancellationRequested: false,
};

export const logItem: Evidence = {
  id: "ev-log",
  type: "log",
  signal: "error-logs",
  source: "Loki",
  integrationId: "i1",
  summary: "Error from inventory: no connection <b>available</b>",
  timestamp: "2026-12-29T14:30:00Z",
  collectedAt: "2026-12-29T15:00:07Z",
  requestId: null,
  content: null,
};

export const logDetails: Evidence = {
  ...logItem,
  content: {
    timestamp: "2026-12-29T14:30:00Z",
    severity: "Error",
    service: "inventory",
    message: "no connection <b>available</b> after 30 s",
    isMessageCut: false,
    attributes: { trace_id: "abc" },
  },
};

export const metricItem: Evidence = {
  ...logItem,
  id: "ev-metric",
  type: "metric",
  signal: "latency",
  source: "Prometheus",
  summary: "Latency",
  content: {
    unit: "seconds (95th percentile)",
    labels: { service: "api-gateway" },
    timeRange: investigation.timeRange,
    stepSeconds: 30,
    calculatedSummary: {
      minimum: 0.12,
      maximum: 0.24,
      maximumAt: "2026-12-29T14:31:00Z",
      average: 0.2,
      first: 0.12,
      last: 0.2,
      sampleCount: 120,
    },
  },
};

export const report: Report = {
  summary: "Orders fail because the pool is full (E1). E9 is not a name.",
  causeChain: [
    {
      statement: "customers got an error page",
      explanation: "The log shows failed orders. They point to the stock check.",
      evidenceIds: ["ev-log"],
    },
    {
      statement: "the connection pool was too small",
      explanation: "All connections were in use.",
      evidenceIds: ["ev-log"],
    },
  ],
  severityAssessment: { level: "High", explanation: "Customers cannot order." },
  impact: [{ description: "Orders return 502.", evidenceIds: ["ev-log"] }],
  timeline: [
    {
      time: "2026-12-29T14:30:00Z",
      description: "The pool is full.",
      evidenceIds: ["ev-log"],
    },
  ],
  findings: [
    {
      title: "Pool errors",
      description: "Inventory reports them.",
      importance: "High",
      evidenceIds: ["ev-log", "ev-gone"],
    },
  ],
  hypotheses: [
    {
      id: "h1",
      title: "Connection pool is too small",
      description: "All connections are in use.",
      reasoning: "The errors say so.",
      confidence: "Medium",
      supportingEvidenceIds: ["ev-log"],
      contradictingEvidenceIds: ["ev-metric"],
      wouldConfirm: ["Pool metrics show no free connection."],
      wouldDisprove: [],
    },
    {
      id: "h2",
      title: "The database is slow",
      description: "Queries hold connections.",
      reasoning: "Nothing shows it.",
      confidence: "Low",
      supportingEvidenceIds: [],
      contradictingEvidenceIds: [],
      wouldConfirm: [],
      wouldDisprove: [],
    },
  ],
  correlations: [],
  recommendedActions: [
    {
      title: "Check the pool",
      description: "Look at its metrics.",
      type: "Investigation",
      priority: "High",
      evidenceIds: [],
      validation: "You know how many are in use.",
    },
  ],
  missingInformation: [
    {
      description: "Pool metrics.",
      whyItMatters: "They settle it.",
      suggestedSource: "Prometheus",
    },
  ],
  limitations: ["Some logs were left out."],
  overallConfidence: { level: "Medium", explanation: "One source." },
  confidenceChanges: [
    { hypothesisId: "h1", from: "High", to: "Medium", reason: "Only one source." },
  ],
  evidenceNames: { E1: "ev-log", E2: "ev-metric", E3: "ev-gone" },
};

export const result: Result = {
  version: 1,
  model: {
    provider: "Anthropic",
    name: "claude-sonnet-5-6",
    providerId: "p1",
    providerName: "Claude",
  },
  usage: { inputTokens: 28_000, outputTokens: 7_000, durationMs: 44_000 },
  evidence: { included: 2, total: 3 },
  generatedAt: "2026-12-29T15:00:50Z",
  analysis: report,
};

export const summaryOf = (version: number): ResultSummary => ({
  version,
  model: result.model,
  usage: result.usage,
  evidence: result.evidence,
  generatedAt: result.generatedAt,
  likelyCause: { title: "Connection pool is too small", confidence: "Medium" },
  overallConfidence: "Medium",
});

export const rcaDocument: RcaDocument = {
  investigationId: "inv1",
  resultVersion: 1,
  status: "draft",
  revision: 1,
  sections: {
    problem: "Orders failed.",
    resources: "",
    causeChain: "The pool was too small.",
    impact: "- Orders returned 502 (E1)",
    actions: "",
    remediations: "",
    investigation: "",
    openQuestions: "",
  },
  createdAt: "2026-12-29T15:10:00Z",
  updatedAt: "2026-12-29T15:10:00Z",
  updatedBy: "Alice",
  approvedAt: null,
  approvedBy: null,
};
