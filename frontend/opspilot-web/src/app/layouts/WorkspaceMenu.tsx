import { Menu } from "@base-ui/react/menu";
import { Check, ChevronsUpDown } from "lucide-react";
import { Link } from "react-router";
import { useAccount, type WorkspaceMembership } from "../../features/auth/session";
import { Badge, Names } from "./WorkspaceLabel";

const itemClass =
  "flex items-center justify-between gap-4 rounded-ui px-2.5 py-2 text-ink no-underline outline-none data-highlighted:bg-soft pointer-coarse:min-h-11";

export function WorkspaceMenu({
  workspace,
}: {
  workspace: WorkspaceMembership | undefined;
}) {
  const { workspaces } = useAccount();
  const name = workspace?.name ?? "Choose a workspace";
  const note = workspace?.role ?? `${String(workspaces.length)} workspaces`;

  return (
    <Menu.Root>
      <Menu.Trigger className="relative flex items-center justify-center gap-2.5 rounded-ui p-1.5 transition-colors duration-150 hover:bg-white/15 focus-visible:outline-white data-popup-open:bg-white/15 named:w-full named:px-2">
        <span className="sr-only">{`${name} ${note}, switch workspace`}</span>
        <Badge name={workspace?.name ?? "?"} />
        <span aria-hidden="true" className="contents">
          <Names name={name} note={note} />
        </span>
        <ChevronsUpDown
          size={16}
          aria-hidden="true"
          className="hidden shrink-0 text-white/75 named:block"
        />
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Positioner align="start" sideOffset={6} className="z-40">
          <Menu.Popup className="grid max-h-[min(24rem,80dvh)] w-64 max-w-[calc(100vw-1rem)] overflow-y-auto rounded-ui border border-line bg-panel p-1 text-[14px] text-ink outline-none">
            {workspaces.map((item) => (
              <Menu.LinkItem
                key={item.id}
                closeOnClick
                aria-current={item.id === workspace?.id ? "true" : undefined}
                render={<Link to={`/workspaces/${item.id}`} />}
                className={itemClass}
              >
                <span className="grid min-w-0">
                  <span className="truncate font-medium">{item.name}</span>
                  <span className="text-[13px] text-mute">{item.role}</span>
                </span>
                {item.id === workspace?.id && <Check size={16} aria-hidden="true" />}
              </Menu.LinkItem>
            ))}
          </Menu.Popup>
        </Menu.Positioner>
      </Menu.Portal>
    </Menu.Root>
  );
}
