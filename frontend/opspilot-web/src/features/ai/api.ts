import { queryOptions, skipToken } from "@tanstack/react-query";
import { api } from "../../shared/api/client";
import type { ConnectionTest, TestOutcome } from "../../shared/api/connectionTest";
import { workspaceKey } from "../../shared/api/queryKeys";

export type ProviderKind = "anthropic" | "openai-compatible";

export interface ProviderSummary {
  id: string;
  name: string;
  provider: ProviderKind;
  model: string;
  consented: boolean;
}

export interface Provider {
  id: string;
  name: string;
  provider: ProviderKind;
  model: string;
  baseUrl: string;
  timeoutSeconds: number;
  maximumInputTokens: number;
  maximumOutputTokens: number;
  apiKeyConfigured: boolean;
  consentedAt: string | null;
  lastValidatedAt: string | null;
  createdAt: string;
}

export interface ProviderRequest {
  name: string;
  model: string;
  baseUrl?: string;
  apiKey?: string;
  timeoutSeconds?: number;
  maximumInputTokens?: number;
  maximumOutputTokens?: number;
}

export interface AISettings {
  analysisEnabled: boolean;
  defaultProviderId: string | null;
  evidenceRequestsEnabled: boolean;
}

export const kindNames: Record<ProviderKind, string> = {
  anthropic: "Anthropic",
  "openai-compatible": "OpenAI-compatible",
};

export const labelOf = ({ name, model }: { name: string; model: string }) =>
  name === model ? name : `${name} (${model})`;

const providersPath = (workspaceId: string, id?: string) =>
  `/workspaces/${workspaceId}/ai-providers${id === undefined ? "" : `/${id}`}`;

const settingsPath = (workspaceId: string) => `/workspaces/${workspaceId}/ai-settings`;

export const aiKeys = {
  settings: (workspaceId: string) =>
    [...workspaceKey(workspaceId), "ai-settings"] as const,
  providers: (workspaceId: string) =>
    [...workspaceKey(workspaceId), "ai-providers"] as const,
  provider: (workspaceId: string, id: string) =>
    [...aiKeys.providers(workspaceId), id] as const,
  test: (workspaceId: string, id: string) =>
    [...workspaceKey(workspaceId), "ai-provider-tests", id] as const,
};

export const settingsQuery = (workspaceId: string) =>
  queryOptions({
    queryKey: aiKeys.settings(workspaceId),
    queryFn: ({ signal }) => api.get<AISettings>(settingsPath(workspaceId), signal),
  });

export const providersQuery = (workspaceId: string) =>
  queryOptions({
    queryKey: aiKeys.providers(workspaceId),
    queryFn: async ({ signal }) =>
      (await api.get<{ items: ProviderSummary[] }>(providersPath(workspaceId), signal))
        .items,
  });

export const providerQuery = (workspaceId: string, id: string) =>
  queryOptions({
    queryKey: aiKeys.provider(workspaceId, id),
    queryFn: ({ signal }) => api.get<Provider>(providersPath(workspaceId, id), signal),
  });

export const providerTestQuery = (workspaceId: string, id: string) =>
  queryOptions<TestOutcome>({
    queryKey: aiKeys.test(workspaceId, id),
    queryFn: skipToken,
  });

export const aiApi = {
  changeSettings: (workspaceId: string, change: Partial<AISettings>) =>
    api.put<AISettings>(settingsPath(workspaceId), change),
  create: (workspaceId: string, provider: ProviderKind, request: ProviderRequest) =>
    api.post<Provider>(providersPath(workspaceId), { ...request, provider }),
  update: (workspaceId: string, id: string, request: ProviderRequest) =>
    api.put<Provider>(providersPath(workspaceId, id), request),
  test: (workspaceId: string, id: string) =>
    api.post<ConnectionTest>(`${providersPath(workspaceId, id)}/test`),
  // Consent names the address that the person has read, so a change by someone else is refused.
  allow: (workspaceId: string, id: string, baseUrl: string) =>
    api.put<Provider>(`${providersPath(workspaceId, id)}/consent`, {
      allowed: true,
      baseUrl,
    }),
  withdraw: (workspaceId: string, id: string) =>
    api.put<Provider>(`${providersPath(workspaceId, id)}/consent`, { allowed: false }),
  delete: (workspaceId: string, id: string) => api.delete(providersPath(workspaceId, id)),
};
