import type { WorkspaceRole } from "../auth/session";

export const roleNotes: Record<WorkspaceRole, string> = {
  Owner: "Can do everything, and is the only role that can change other owners.",
  Admin: "Manages people, integrations and AI settings, and approves RCA documents.",
  Member: "Starts investigations and writes RCA documents.",
  Viewer: "Reads everything about investigations, and changes nothing.",
};

export const invitedRoles = ["Admin", "Member", "Viewer"] as const;

export function rolesFor(actor: WorkspaceRole): WorkspaceRole[] {
  return actor === "Owner" ? ["Owner", ...invitedRoles] : [...invitedRoles];
}
