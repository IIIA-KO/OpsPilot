import { Outlet } from "react-router";
import { Notice } from "../../shared/components/Notice";
import { useWorkspace } from "./workspace";

export function ManagersOnly() {
  return useWorkspace().canManage ? (
    <Outlet />
  ) : (
    <div className="p-5">
      <Notice tone="info">
        Only an owner or admin of this workspace can open this page.
      </Notice>
    </div>
  );
}
