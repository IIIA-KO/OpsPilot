import type { QueryClient } from "@tanstack/react-query";

export const workspaceKey = (workspaceId: string) => ["workspace", workspaceId] as const;

export function removeOtherWorkspaces(client: QueryClient, workspaceId: string): void {
  client.removeQueries({
    predicate: ({ queryKey }) =>
      queryKey[0] === "workspace" && queryKey[1] !== workspaceId,
  });
}
