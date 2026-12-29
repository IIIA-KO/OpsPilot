import { lazy, Suspense } from "react";
import { useAccount, type WorkspaceMembership } from "../../features/auth/session";
import { Badge, Names } from "./WorkspaceLabel";

const WorkspaceMenu = lazy(async () => ({
  default: (await import("./WorkspaceMenu")).WorkspaceMenu,
}));

export function WorkspaceSwitcher({
  workspace,
}: {
  workspace: WorkspaceMembership | undefined;
}) {
  const { workspaces } = useAccount();
  const current = workspace && (
    <div className="hidden w-full items-center gap-2.5 px-2 py-1.5 named:flex">
      <Badge name={workspace.name} />
      <Names name={workspace.name} note={workspace.role} />
    </div>
  );

  return workspaces.length < 2 ? (
    current
  ) : (
    <Suspense fallback={current}>
      <WorkspaceMenu workspace={workspace} />
    </Suspense>
  );
}
