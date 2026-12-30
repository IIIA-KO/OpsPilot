import { Outlet } from "react-router";
import { Notice } from "../../shared/components/Notice";
import { useWorkspace } from "./workspace";

export function ManagersOnly() {
  const { canManage, demo } = useWorkspace();

  return canManage ? (
    <Outlet />
  ) : (
    <div className="p-5">
      <Notice tone="info">
        {demo
          ? "This page is not part of the demo."
          : "Only an owner or admin of this workspace can open this page."}
      </Notice>
    </div>
  );
}
