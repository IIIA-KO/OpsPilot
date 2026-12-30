import { api, resetAntiforgeryToken } from "../../shared/api/client";
import type { Account, WorkspaceRole } from "./session";

export interface Credentials {
  email: string;
  password: string;
}

export interface SetupRequest extends Credentials {
  code: string;
  displayName: string;
  workspaceName: string;
  workspaceSlug?: string;
}

export interface InvitationPreview {
  workspaceName: string;
  email: string;
  role: WorkspaceRole;
  invitedBy: string;
  expiresAt: string;
}

export const authApi = {
  signIn: (credentials: Credentials) => api.post<Account>("/auth/login", credentials),
  signOut: () => api.post("/auth/logout"),
  signInDemo: () => api.post<Account>("/auth/demo"),
  getSetup: (signal?: AbortSignal) =>
    api.get<{ available: boolean; demo: boolean }>("/auth/setup", signal),
  completeSetup: (request: SetupRequest) => api.post("/auth/setup", request),
  previewInvitation: (code: string) =>
    api.post<InvitationPreview>("/auth/invitations/preview", { code }),
  registerInvited: (request: { code: string; displayName: string; password: string }) =>
    api.post("/auth/invitations/register", request),
  acceptInvitation: (code: string) =>
    api.post<{ workspaceId: string }>("/auth/invitations/accept", { code }),
  changePassword: async (currentPassword: string, newPassword: string) => {
    await api.post("/auth/change-password", { currentPassword, newPassword });
    resetAntiforgeryToken();
  },
};
