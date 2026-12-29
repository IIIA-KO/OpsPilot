import { queryOptions, skipToken } from "@tanstack/react-query";
import { api } from "../../shared/api/client";
import type { ConnectionTest, TestOutcome } from "../../shared/api/connectionTest";
import { workspaceKey } from "../../shared/api/queryKeys";

export type IntegrationProvider = "prometheus" | "loki";
export type IntegrationStatus = "pending" | "active" | "disabled" | "error";

export interface IntegrationSummary {
  id: string;
  name: string;
  provider: IntegrationProvider;
  status: IntegrationStatus;
  authenticationConfigured: boolean;
  lastValidatedAt: string | null;
  createdAt: string;
}

export interface Integration extends IntegrationSummary {
  configuration: { baseUrl: string; timeoutSeconds: number; serviceLabel: string };
}

export type CredentialsRequest =
  | { type: "none" }
  | { type: "bearerToken"; value: string }
  | { type: "basic"; userName: string; password: string };

export interface IntegrationRequest {
  name: string;
  configuration: { baseUrl: string; timeoutSeconds?: number; serviceLabel?: string };
  credentials?: CredentialsRequest;
}

export const providerNames: Record<IntegrationProvider, string> = {
  prometheus: "Prometheus",
  loki: "Loki",
};

const path = (workspaceId: string, integrationId?: string) =>
  `/workspaces/${workspaceId}/integrations${integrationId === undefined ? "" : `/${integrationId}`}`;

export const integrationKeys = {
  all: (workspaceId: string) => [...workspaceKey(workspaceId), "integrations"] as const,
  one: (workspaceId: string, id: string) =>
    [...integrationKeys.all(workspaceId), id] as const,
  test: (workspaceId: string, id: string) =>
    [...workspaceKey(workspaceId), "integration-tests", id] as const,
};

export const integrationsQuery = (workspaceId: string) =>
  queryOptions({
    queryKey: integrationKeys.all(workspaceId),
    queryFn: async ({ signal }) =>
      (await api.get<{ items: IntegrationSummary[] }>(path(workspaceId), signal)).items,
  });

export const integrationQuery = (workspaceId: string, id: string) =>
  queryOptions({
    queryKey: integrationKeys.one(workspaceId, id),
    queryFn: ({ signal }) => api.get<Integration>(path(workspaceId, id), signal),
  });

export const integrationTestQuery = (workspaceId: string, id: string) =>
  queryOptions<TestOutcome>({
    queryKey: integrationKeys.test(workspaceId, id),
    queryFn: skipToken,
  });

export const integrationsApi = {
  create: (
    workspaceId: string,
    provider: IntegrationProvider,
    request: IntegrationRequest,
  ) => api.post<IntegrationSummary>(path(workspaceId), { ...request, provider }),
  update: (workspaceId: string, id: string, request: IntegrationRequest) =>
    api.put<IntegrationSummary>(path(workspaceId, id), request),
  test: (workspaceId: string, id: string) =>
    api.post<ConnectionTest>(`${path(workspaceId, id)}/test`),
  enable: (workspaceId: string, id: string) =>
    api.post<IntegrationSummary>(`${path(workspaceId, id)}/enable`),
  disable: (workspaceId: string, id: string) =>
    api.post<IntegrationSummary>(`${path(workspaceId, id)}/disable`),
  delete: (workspaceId: string, id: string) => api.delete(path(workspaceId, id)),
};
