import { useWorkspace } from "../workspaces/workspace";

export function ChooseIntegration() {
  return (
    <p className="p-5 text-mute">
      {useWorkspace().canManage
        ? "Choose a data source from the list."
        : "Only owners and admins see the address and settings of a data source."}
    </p>
  );
}
