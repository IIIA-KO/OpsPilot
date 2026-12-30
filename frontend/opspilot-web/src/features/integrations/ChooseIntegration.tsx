import { useWorkspace } from "../workspaces/workspace";

export function ChooseIntegration() {
  const { canManage, demo } = useWorkspace();

  return (
    <p className="p-5 text-mute">
      {demo
        ? "The demo does not show the address and settings of a data source."
        : canManage
          ? "Choose a data source from the list."
          : "Only owners and admins see the address and settings of a data source."}
    </p>
  );
}
