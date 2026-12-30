import { keepPreviousData, queryOptions, skipToken } from "@tanstack/react-query";
import { api } from "../../shared/api/client";
import { ApiError } from "../../shared/api/errors";
import { workspaceKey } from "../../shared/api/queryKeys";

export type InvestigationStatus =
  "pending" | "running" | "completed" | "failed" | "cancelled";

export interface Failure {
  code: string;
  message: string | null;
}

export interface InvestigationSummary {
  id: string;
  title: string;
  description: string | null;
  impact: string | null;
  status: InvestigationStatus;
  timeRange: { from: string; to: string };
  context: { serviceName: string } | null;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
}

export interface Investigation extends InvestigationSummary {
  createdByUserId: string;
  integrationIds: string[];
  failure: Failure | null;
  cancellationRequested: boolean;
}

export interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface InvestigationRequest {
  title: string;
  description?: string;
  impact?: string;
  timeRange: { from: string; to: string };
  integrationIds: string[];
  context?: { serviceName: string };
}

export type Signal = "request-rate" | "error-rate" | "latency" | "error-logs" | "logs";

export interface Evidence {
  id: string;
  type: "log" | "metric" | "trace" | "event" | "context";
  signal: Signal | null;
  source: string;
  integrationId: string | null;
  summary: string | null;
  timestamp: string | null;
  collectedAt: string;
  requestId: string | null;
  content: unknown;
}

export interface LogContent {
  timestamp: string;
  severity?: string;
  service?: string;
  message: string;
  isMessageCut: boolean;
  attributes: Record<string, string>;
  labelsLeftOut?: number;
}

export interface MetricContent {
  metricName?: string;
  unit: string;
  labels: Record<string, string>;
  labelsLeftOut?: number;
  timeRange: { from: string; to: string };
  stepSeconds: number;
  calculatedSummary: {
    minimum: number;
    maximum: number;
    maximumAt: string;
    average: number;
    first: number;
    last: number;
    changePercent?: number;
    sampleCount: number;
  };
}

export interface EvidenceCollection {
  integrationId: string;
  source: string;
  signal: Signal;
  outcome: "collected" | "no-data" | "failed";
  error: Failure | null;
  itemCount: number;
  withheldCount: number;
  isTruncated: boolean;
  collectedAt: string;
}

export interface EvidenceRequest {
  id: string;
  round: number;
  signal: string | null;
  serviceName: string | null;
  from: string | null;
  to: string | null;
  reason: string | null;
  outcome: "collected" | "no-data" | "failed" | "rejected";
  error: Failure | null;
  itemCount: number;
  createdAt: string;
}

export interface Model {
  provider: string;
  name: string;
  providerId: string | null;
  providerName: string | null;
}

export interface SentToAI {
  id: string;
  purpose: "analysis" | "evidence-requests";
  model: Model;
  evidenceCount: number;
  createdAt: string;
}

export type Rating = "Low" | "Medium" | "High";

export interface Hypothesis {
  id: string;
  title: string;
  description: string;
  reasoning: string;
  confidence: Rating;
  supportingEvidenceIds: string[];
  contradictingEvidenceIds: string[];
  wouldConfirm: string[];
  wouldDisprove: string[];
}

export interface Action {
  title: string;
  description: string;
  type: "Investigation" | "Diagnostic" | "Mitigation" | "Prevention";
  priority: Rating;
  evidenceIds: string[];
  validation: string;
}

export interface Report {
  summary: string;
  // Results from before schema 1.2 have no chain.
  causeChain: { statement: string; explanation: string; evidenceIds: string[] }[];
  severityAssessment: { level: Rating | "Critical"; explanation: string };
  impact: { description: string; evidenceIds: string[] }[];
  timeline: { time: string; description: string; evidenceIds: string[] }[];
  findings: {
    title: string;
    description: string;
    importance: Rating;
    evidenceIds: string[];
  }[];
  hypotheses: Hypothesis[];
  correlations: {
    title: string;
    description: string;
    relationship: "TemporalCorrelation" | "SharedAttribute";
    confidence: Rating;
    evidenceIds: string[];
  }[];
  recommendedActions: Action[];
  missingInformation: {
    description: string;
    whyItMatters: string;
    suggestedSource: string;
  }[];
  limitations: string[];
  overallConfidence: { level: Rating; explanation: string };
  confidenceChanges: {
    hypothesisId: string | null;
    from: Rating;
    to: Rating;
    reason: string;
  }[];
  evidenceNames: Partial<Record<string, string>>;
}

export interface Usage {
  inputTokens: number | null;
  outputTokens: number | null;
  durationMs: number;
}

interface ResultFacts {
  version: number;
  model: Model;
  usage: Usage;
  evidence: { included: number; total: number } | null;
  generatedAt: string;
}

export interface Result extends ResultFacts {
  analysis: Report;
}

export interface ResultSummary extends ResultFacts {
  likelyCause: { title: string; confidence: Rating } | null;
  overallConfidence: Rating;
}

export interface AnalysisRun {
  id: string;
  providerId: string;
  providerName: string;
  status: "pending" | "completed" | "failed";
  resultVersion: number | null;
  failure: Failure | null;
  createdAt: string;
}

export interface ListFilter {
  search?: string;
  status?: string;
  page?: number;
  pageSize?: number;
}

export const isActive = (status: InvestigationStatus | undefined) =>
  status === "pending" || status === "running";

export const isId = (value: string) => /^[\w-]+$/.test(value);

// Ids come from the address, and ".." in one would lead to another resource.
const path = (workspaceId: string, id?: string, part?: string) =>
  [
    `/workspaces/${workspaceId}/investigations`,
    id === undefined || isId(id) ? id : "unknown",
    part,
  ]
    .filter(Boolean)
    .join("/");

export const investigationKeys = {
  all: (workspaceId: string) => [...workspaceKey(workspaceId), "investigations"] as const,
  lists: (workspaceId: string) =>
    [...investigationKeys.all(workspaceId), "list"] as const,
  one: (workspaceId: string, id: string) =>
    [...investigationKeys.all(workspaceId), "one", id] as const,
};

const part = <T>(workspaceId: string, id: string, name: string) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), name] as const,
    queryFn: ({ signal }) => api.get<T>(path(workspaceId, id, name), signal),
  });

export function investigationsQuery(workspaceId: string, filter: ListFilter) {
  const params = new URLSearchParams();
  for (const [name, value] of Object.entries(filter)) {
    if (value !== undefined && value !== "") {
      params.set(name, String(value));
    }
  }

  const query = params.toString();

  return queryOptions({
    queryKey: [...investigationKeys.lists(workspaceId), query] as const,
    queryFn: ({ signal }) =>
      api.get<Page<InvestigationSummary>>(
        `${path(workspaceId)}${query === "" ? "" : `?${query}`}`,
        signal,
      ),
    placeholderData: keepPreviousData,
    refetchInterval: ({ state }) =>
      state.data?.items.some((item) => isActive(item.status)) === true ? 5_000 : false,
  });
}

export const investigationQuery = (workspaceId: string, id: string) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "details"] as const,
    queryFn: ({ signal }) => api.get<Investigation>(path(workspaceId, id), signal),
    refetchInterval: ({ state }) => (isActive(state.data?.status) ? 2_000 : false),
    // The title of the browser tab tells when the work is done.
    refetchIntervalInBackground: true,
  });

export const collectionsQuery = (workspaceId: string, id: string) =>
  part<{ items: EvidenceCollection[] }>(workspaceId, id, "evidence-collections");

export const evidenceRequestsQuery = (workspaceId: string, id: string) =>
  part<{ items: EvidenceRequest[] }>(workspaceId, id, "evidence-requests");

export const sentToAIQuery = (workspaceId: string, id: string) =>
  part<{ items: SentToAI[] }>(workspaceId, id, "ai-requests");

export const resultsQuery = (workspaceId: string, id: string) =>
  part<{ mainVersion: number | null; items: ResultSummary[] }>(
    workspaceId,
    id,
    "results",
  );

const isOutOfReach = (error: Error) =>
  error instanceof ApiError && (error.kind === "forbidden" || error.kind === "notFound");

export const runsQuery = (workspaceId: string, id: string) =>
  queryOptions({
    ...part<{ items: AnalysisRun[] }>(workspaceId, id, "analysis-runs"),
    refetchInterval: ({ state }) => {
      const pending = state.data?.items.some((run) => run.status === "pending") === true;
      if (!pending || (state.error !== null && isOutOfReach(state.error))) {
        return false;
      }

      return state.error === null ? 2_000 : 30_000;
    },
    refetchIntervalInBackground: true,
  });

// The count is part of the key, so the evidence is loaded again only when there is more of it.
export const evidenceQuery = (workspaceId: string, id: string, count: number) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "evidence", count] as const,
    queryFn: async ({ signal }) =>
      (await api.get<{ items: Evidence[] }>(path(workspaceId, id, "evidence"), signal))
        .items,
    placeholderData: keepPreviousData,
  });

export const evidenceItemQuery = (workspaceId: string, id: string, evidenceId: string) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "item", evidenceId] as const,
    queryFn: ({ signal }) =>
      api.get<Evidence>(path(workspaceId, id, `evidence/${evidenceId}`), signal),
    staleTime: Infinity,
  });

export const resultQuery = (
  workspaceId: string,
  id: string,
  version: number | undefined,
) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "result", version] as const,
    queryFn:
      version === undefined
        ? skipToken
        : ({ signal }) =>
            api.get<Result>(path(workspaceId, id, `results/${String(version)}`), signal),
    staleTime: Infinity,
    placeholderData: keepPreviousData,
  });

export const sentContextQuery = (
  workspaceId: string,
  id: string,
  requestId: string | null,
) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "sent", requestId] as const,
    queryFn:
      requestId === null
        ? skipToken
        : ({ signal }) =>
            api.get<{ context: string }>(
              path(workspaceId, id, `ai-requests/${requestId}`),
              signal,
            ),
    staleTime: Infinity,
  });

export const sectionNames = {
  problem: "Problem statement",
  resources: "Resources",
  causeChain: "Root cause analysis",
  impact: "Systemic impact",
  actions: "Actions",
  remediations: "Remediations",
  investigation: "Investigation",
  openQuestions: "Open questions",
} as const;

export type SectionName = keyof typeof sectionNames;
export type Sections = Record<SectionName, string>;
export const sectionOrder = Object.keys(sectionNames) as SectionName[];

export interface RcaDocument {
  investigationId: string;
  resultVersion: number;
  status: "draft" | "approved";
  revision: number;
  sections: Sections;
  createdAt: string;
  updatedAt: string;
  updatedBy: string | null;
  approvedAt: string | null;
  approvedBy: string | null;
}

export const rcaQuery = (workspaceId: string, id: string) =>
  queryOptions({
    queryKey: [...investigationKeys.one(workspaceId, id), "rca"] as const,
    queryFn: async ({ signal }) => {
      try {
        return await api.get<RcaDocument>(path(workspaceId, id, "rca-document"), signal);
      } catch (error) {
        if (error instanceof ApiError && error.has("RcaDocuments.NotFound")) {
          return null;
        }

        throw error;
      }
    },
  });

export const investigationsApi = {
  create: (workspaceId: string, request: InvestigationRequest, key: string) =>
    api.post<{ id: string }>(path(workspaceId), request, key),
  cancel: (workspaceId: string, id: string) =>
    api.post<unknown>(path(workspaceId, id, "cancel")),
  retry: (workspaceId: string, id: string) =>
    api.post<unknown>(path(workspaceId, id, "retry")),
  analyze: (workspaceId: string, id: string, providerId: string) =>
    api.post<AnalysisRun>(path(workspaceId, id, "analysis-runs"), { providerId }),
  chooseMain: (workspaceId: string, id: string, version: number) =>
    api.put<Result>(path(workspaceId, id, "main-result"), { version }),
  createRca: (
    workspaceId: string,
    id: string,
    resultVersion?: number,
    replacedRevision?: number,
  ) =>
    api.post<RcaDocument>(path(workspaceId, id, "rca-document"), {
      resultVersion,
      replacedRevision,
    }),
  saveRca: (workspaceId: string, id: string, revision: number, sections: Sections) =>
    api.put<RcaDocument>(path(workspaceId, id, "rca-document"), {
      revision,
      ...sections,
    }),
  approveRca: (workspaceId: string, id: string, revision: number) =>
    api.post<RcaDocument>(path(workspaceId, id, "rca-document/approve"), { revision }),
};
