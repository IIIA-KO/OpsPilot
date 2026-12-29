import { keepPreviousData, queryOptions } from "@tanstack/react-query";
import { api } from "../../shared/api/client";
import { workspaceKey } from "../../shared/api/queryKeys";
import type { WorkspaceRole } from "../auth/session";

export interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface WorkspaceDetails {
  id: string;
  name: string;
  slug: string;
  createdAt: string;
}

export interface Member {
  userId: string;
  displayName: string;
  email: string;
  role: WorkspaceRole;
  isActive: boolean;
  joinedAt: string;
}

export interface Invitation {
  id: string;
  email: string;
  role: WorkspaceRole;
  invitedBy: string;
  createdAt: string;
  expiresAt: string;
}

export interface IssuedInvitation {
  invitation: Invitation;
  code: string;
}

export interface AuditEvent {
  id: string;
  action: string;
  outcome: "Success" | "Failure" | "Denied";
  actorType: "User" | "System" | "Worker";
  actorUserId: string | null;
  actorName: string | null;
  resourceType: string | null;
  resourceId: string | null;
  resourceName: string | null;
  metadata: Partial<Record<string, string>>;
  createdAt: string;
}

export interface EventFilter {
  category: string;
  personId: string;
  from: string;
  to: string;
  page: number;
  pageSize: number;
}

const path = (workspaceId: string) => `/workspaces/${workspaceId}`;

function search(values: Record<string, string | number>): string {
  const query = new URLSearchParams();
  for (const [name, value] of Object.entries(values)) {
    if (value !== "") {
      query.set(name, String(value));
    }
  }

  return query.toString();
}

export const workspaceKeys = {
  details: (id: string) => [...workspaceKey(id), "details"] as const,
  people: (id: string) => [...workspaceKey(id), "people"] as const,
  events: (id: string) => [...workspaceKey(id), "events"] as const,
};

export const workspaceQuery = (id: string) =>
  queryOptions({
    queryKey: workspaceKeys.details(id),
    queryFn: ({ signal }) => api.get<WorkspaceDetails>(path(id), signal),
  });

export const membersQuery = (id: string, page: number, pageSize: number) =>
  queryOptions({
    queryKey: [...workspaceKeys.people(id), "members", page, pageSize],
    queryFn: ({ signal }) =>
      api.get<Page<Member>>(`${path(id)}/members?${search({ page, pageSize })}`, signal),
    placeholderData: keepPreviousData,
  });

export const invitationsQuery = (id: string) =>
  queryOptions({
    queryKey: [...workspaceKeys.people(id), "invitations"],
    queryFn: async ({ signal }) =>
      (await api.get<{ items: Invitation[] }>(`${path(id)}/invitations`, signal)).items,
  });

export const eventsQuery = (id: string, filter: EventFilter) =>
  queryOptions({
    queryKey: [...workspaceKeys.events(id), filter],
    queryFn: ({ signal }) =>
      api.get<Page<AuditEvent>>(
        `${path(id)}/audit-events?${search({ ...filter })}`,
        signal,
      ),
    placeholderData: keepPreviousData,
    // Every action elsewhere in the workspace adds an event.
    staleTime: 0,
  });

export const workspacesApi = {
  rename: (id: string, name: string) => api.put<WorkspaceDetails>(path(id), { name }),
  changeRole: (id: string, userId: string, role: WorkspaceRole) =>
    api.put<Member>(`${path(id)}/members/${userId}`, { role }),
  removeMember: (id: string, userId: string) =>
    api.delete(`${path(id)}/members/${userId}`),
  invite: (id: string, request: { email: string; role: string }) =>
    api.post<IssuedInvitation>(`${path(id)}/invitations`, request),
  withdraw: (id: string, invitationId: string) =>
    api.delete(`${path(id)}/invitations/${invitationId}`),
};
