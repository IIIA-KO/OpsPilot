import type { AuditEvent } from "./api";

export const categories = {
  people: "People",
  investigations: "Investigations",
  integrations: "Integrations",
  aiProviders: "AI providers",
  workspace: "Workspace",
} as const;

type Describe = (name: string, data: AuditEvent["metadata"]) => string;

const quoted = (name: string | null | undefined, missing: string) =>
  name === null || name === undefined ? missing : `“${name}”`;

const descriptions: Partial<Record<string, Describe>> = {
  "Workspace.Created": () => "created the workspace",
  "Workspace.Renamed": (_, { previousName, name }) =>
    `renamed the workspace from ${quoted(previousName, "its old name")} to ${quoted(name, "a new name")}`,
  "Workspace.AIAnalysisEnabled": () => "turned the AI analysis on",
  "Workspace.AIAnalysisDisabled": () => "turned the AI analysis off",
  "Workspace.AIEvidenceRequestsEnabled": () => "allowed the AI to ask for more evidence",
  "Workspace.AIEvidenceRequestsDisabled": () =>
    "stopped the AI from asking for more evidence",
  "Workspace.DefaultAIProviderChanged": () =>
    "changed the AI provider used for the analysis",
  "Setup.Completed": () => "finished the setup",
  "WorkspaceMembership.RoleChanged": (name, { previousRole, role }) =>
    `changed the role of ${name} from ${previousRole ?? "unknown"} to ${role ?? "unknown"}`,
  "WorkspaceMembership.Removed": (name) => `removed ${name}`,
  "WorkspaceInvitation.Created": (_, { email, role, replaced }) =>
    `invited ${email ?? "a person"} as ${role ?? "a member"}${replaced === undefined ? "" : ", in place of an earlier invitation"}`,
  "WorkspaceInvitation.Revoked": (_, { email }) =>
    `withdrew the invitation for ${email ?? "a person"}`,
  "Integration.Created": (name) => `added the integration ${name}`,
  "Integration.Updated": (name) => `changed the integration ${name}`,
  "Integration.CredentialsReplaced": (name) =>
    `replaced the credentials of the integration ${name}`,
  "Integration.Enabled": (name) => `turned the integration ${name} on`,
  "Integration.Disabled": (name) => `turned the integration ${name} off`,
  "Integration.Deleted": (name) => `deleted the integration ${name}`,
  "AIProvider.Created": (name) => `added the AI provider ${name}`,
  "AIProvider.Updated": (name) => `changed the AI provider ${name}`,
  "AIProvider.ApiKeyReplaced": (name) =>
    `replaced the API key of the AI provider ${name}`,
  "AIProvider.ConsentGranted": (name, { server }) =>
    `allowed sending evidence to ${name}${server === undefined ? "" : ` at ${server}`}`,
  "AIProvider.ConsentWithdrawn": (name) => `stopped sending evidence to ${name}`,
  "AIProvider.Deleted": (name) => `deleted the AI provider ${name}`,
  "Investigation.Created": (name) => `started the investigation ${name}`,
  "Investigation.Cancelled": (name) => `cancelled the investigation ${name}`,
  "Investigation.AnalysisRequested": (name) => `asked the AI to analyze ${name} again`,
  "Investigation.AnalysisStopped": (name) => `stopped the analysis of ${name}`,
  "Investigation.MainResultChosen": (name, { version }) =>
    `chose version ${version ?? "?"} as the main analysis of ${name}`,
  "RcaDocument.Created": (name) => `created the RCA document of ${name}`,
  "RcaDocument.Updated": (name) => `edited the RCA document of ${name}`,
  "RcaDocument.StartedAgain": (name) =>
    `replaced the RCA document of ${name} with a new draft`,
  "RcaDocument.Approved": (name) => `approved the RCA document of ${name}`,
  "RcaDocument.ApprovalRemoved": (name) =>
    `changed the approved RCA document of ${name}, which is a draft again`,
};

export function actorOf({ actorType, actorName }: AuditEvent): string {
  return actorType === "User"
    ? (actorName ?? "A former user")
    : actorType === "Worker"
      ? "OpsPilot"
      : "The server operator";
}

export function describeEvent(event: AuditEvent): string {
  const { action, metadata, resourceName, resourceType } = event;
  if (action === "WorkspaceMembership.Created") {
    return metadata.userId === event.actorUserId
      ? `joined as ${metadata.role ?? "a member"}`
      : `added ${resourceName ?? "a person"} as ${metadata.role ?? "a member"}`;
  }

  const isPerson = resourceType === "WorkspaceMembership";
  const name = isPerson
    ? (resourceName ?? "a person")
    : quoted(resourceName, "that no longer exists");

  // A newer server may know actions that this page does not.
  return descriptions[action]?.(name, metadata) ?? action;
}

export function linkOf(event: AuditEvent, path: string): string | undefined {
  if (event.resourceName === null || event.resourceId === null) {
    return undefined;
  }

  switch (event.resourceType) {
    case "Investigation":
      return `${path}/investigations/${event.resourceId}`;
    case "RcaDocument":
      return event.metadata.investigationId === undefined
        ? undefined
        : `${path}/investigations/${event.metadata.investigationId}/rca`;
    case "Integration":
      return `${path}/integrations/${event.resourceId}`;
    case "AIProvider":
      return `${path}/ai-settings/providers/${event.resourceId}`;
    default:
      return undefined;
  }
}

const day = /^\d{4}-\d{2}-\d{2}$/;

// The filter means days on the clock of the reader.
export function dayBoundary(value: string | null, boundary: "start" | "end"): string {
  if (value === null || !day.test(value)) {
    return "";
  }

  const time = boundary === "start" ? "T00:00:00.000" : "T23:59:59.999";
  const date = new Date(value + time);

  return Number.isNaN(date.getTime()) ? "" : date.toISOString();
}
