import { createContext, useContext } from "react";
import {
  useAccount,
  type WorkspaceMembership,
  type WorkspaceRole,
} from "../auth/session";

export const WorkspaceContext = createContext<WorkspaceMembership | null>(null);

export const canManage = (role: WorkspaceRole) => role === "Owner" || role === "Admin";

export function useWorkspace() {
  const workspace = useContext(WorkspaceContext);
  const { demo } = useAccount();
  if (!workspace) {
    throw new Error("useWorkspace needs a page of a workspace");
  }

  return {
    ...workspace,
    path: `/workspaces/${workspace.id}`,
    // Hides what the API would refuse. The API decides.
    demo,
    canInvestigate: !demo && workspace.role !== "Viewer",
    canManage: !demo && canManage(workspace.role),
  };
}
