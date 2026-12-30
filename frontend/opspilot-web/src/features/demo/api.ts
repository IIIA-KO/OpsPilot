import { queryOptions, useQuery } from "@tanstack/react-query";
import { api } from "../../shared/api/client";
import { ApiError } from "../../shared/api/errors";
import { workspaceKey } from "../../shared/api/queryKeys";

export interface Recording {
  investigationId: string;
  model: string;
  recordedAt: string;
}

export interface Incident {
  id: string;
  name: string;
  service: string;
  summary: string;
  symptoms: string;
  whatHappens: string;
  durationSeconds: number;
  recording: Recording | null;
}

export interface DemoRun {
  id: string;
  incidentId: string;
  startedAt: string;
  endsAt: string;
  readyAt: string;
  investigationId: string | null;
}

export interface ServiceReading {
  name: string;
  requestsPerMinute: number;
  errorPercent: number;
  p95Milliseconds: number;
}

export interface ErrorLine {
  time: string;
  service: string;
  message: string;
}

export interface Demo {
  mode: "Recorded" | "Live";
  incidents: Incident[];
  run: DemoRun | null;
  nextStartAt: string | null;
  services: ServiceReading[];
  errorLogs: ErrorLine[];
  investigationsLeftToday: number;
}

const path = (workspaceId: string) => `/workspaces/${workspaceId}/demo`;

async function explained<T>(answer: Promise<T>): Promise<T> {
  try {
    return await answer;
  } catch (error) {
    if (error instanceof ApiError && error.has("Demo.Unavailable")) {
      throw new ApiError(
        error.kind,
        "The sample shop cannot be reached right now. Try again in a moment.",
        error.problems,
      );
    }

    throw error;
  }
}

export const demoQuery = (workspaceId: string) =>
  queryOptions({
    queryKey: [...workspaceKey(workspaceId), "demo"] as const,
    queryFn: ({ signal }) => explained(api.get<Demo>(path(workspaceId), signal)),
    staleTime: 0,
    retry: false,
    // The sample shop may start later than the API, so a failed first load is tried again.
    refetchInterval: ({ state }) => {
      if (state.data !== undefined) {
        return state.data.mode === "Live" ? 5_000 : false;
      }

      return state.errorUpdateCount > 0 ? 15_000 : false;
    },
  });

// For pages that show recordings but not the state of the sample shop.
export function useRecordings(workspaceId: string, demo: boolean) {
  const { data } = useQuery({
    ...demoQuery(workspaceId),
    enabled: demo,
    refetchInterval: false,
  });

  return data?.mode === "Recorded" ? data.incidents : undefined;
}

// The stored titles hold only a time, because the AI must not read the name of the incident.
export function useIncidentNames(workspaceId: string, demo: boolean) {
  const recordings = useRecordings(workspaceId, demo);

  return (
    recordings &&
    new Map(recordings.map((item) => [item.recording?.investigationId, item.name]))
  );
}

export const demoApi = {
  start: (workspaceId: string, incidentId: string) =>
    explained(api.post<Demo>(`${path(workspaceId)}/incidents/${incidentId}/start`)),
  investigate: (workspaceId: string, runId: string) =>
    explained(api.post<{ id: string }>(`${path(workspaceId)}/runs/${runId}/investigate`)),
};
