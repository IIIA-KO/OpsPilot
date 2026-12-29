import { useQueryClient } from "@tanstack/react-query";
import { recordTest } from "../../shared/api/connectionTest";
import { useWorkspace } from "../workspaces/workspace";
import { aiApi, aiKeys } from "./api";

export function useProviderActions() {
  const client = useQueryClient();
  const { id: workspaceId } = useWorkspace();

  const refresh = () =>
    Promise.all([
      client.invalidateQueries({ queryKey: aiKeys.providers(workspaceId) }),
      client.invalidateQueries({ queryKey: aiKeys.settings(workspaceId) }),
    ]);

  const test = async (id: string) => {
    try {
      await recordTest(client, aiKeys.test(workspaceId, id), () =>
        aiApi.test(workspaceId, id),
      );
    } finally {
      await refresh();
    }
  };

  const forget = (id: string) => {
    client.removeQueries({ queryKey: aiKeys.test(workspaceId, id) });
  };

  return { workspaceId, refresh, test, forget };
}
