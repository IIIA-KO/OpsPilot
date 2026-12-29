import { useQueryClient } from "@tanstack/react-query";
import { recordTest } from "../../shared/api/connectionTest";
import { useWorkspace } from "../workspaces/workspace";
import { integrationKeys, integrationsApi } from "./api";

export function useIntegrationActions() {
  const client = useQueryClient();
  const { id: workspaceId } = useWorkspace();

  const refresh = () =>
    client.invalidateQueries({ queryKey: integrationKeys.all(workspaceId) });

  const test = async (id: string) => {
    try {
      await recordTest(client, integrationKeys.test(workspaceId, id), () =>
        integrationsApi.test(workspaceId, id),
      );
    } finally {
      await refresh();
    }
  };

  const forget = (id: string) => {
    client.removeQueries({ queryKey: integrationKeys.test(workspaceId, id) });
  };

  return { workspaceId, refresh, test, forget };
}
