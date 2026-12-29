import { useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { Outlet, useParams } from "react-router";
import { useAccount } from "../../features/auth/session";
import { AnalysisWatch } from "../../features/investigations/AnalysisWatch";
import { WorkspaceContext } from "../../features/workspaces/workspace";
import { removeOtherWorkspaces } from "../../shared/api/queryKeys";
import { NotFoundPage } from "../pages/NotFoundPage";

export function WorkspaceLayout() {
  const { workspaceId = "" } = useParams();
  const client = useQueryClient();
  useEffect(() => {
    removeOtherWorkspaces(client, workspaceId);
  }, [client, workspaceId]);
  const workspace = useAccount().workspaces.find((item) => item.id === workspaceId);

  return workspace ? (
    <WorkspaceContext value={workspace}>
      <AnalysisWatch key={workspace.id}>
        <Outlet />
      </AnalysisWatch>
    </WorkspaceContext>
  ) : (
    <NotFoundPage />
  );
}
