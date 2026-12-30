import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Outlet, ScrollRestoration, useParams } from "react-router";
import { config } from "../../config";
import { authApi } from "../../features/auth/api";
import { endSession, useAccount } from "../../features/auth/session";
import { messageOf } from "../../shared/api/errors";
import { Notice } from "../../shared/components/Notice";
import { MainMenu } from "./MainMenu";
import { PhoneMenu } from "./PhoneMenu";

export function AppLayout() {
  const client = useQueryClient();
  const { workspaces, demo } = useAccount();
  const { workspaceId } = useParams();
  const workspace =
    workspaces.find((candidate) => candidate.id === workspaceId) ??
    (workspaceId === undefined && workspaces.length === 1 ? workspaces[0] : undefined);
  const signOut = useMutation({
    mutationFn: authApi.signOut,
    onSuccess: () => {
      endSession(client, false);
    },
  });
  const menu = (
    <MainMenu
      workspace={workspace}
      signingOut={signOut.isPending}
      onSignOut={() => {
        signOut.mutate();
      }}
    />
  );

  return (
    <div className="grid min-h-[calc(100dvh-var(--page-top))] grid-rows-[auto_minmax(0,1fr)] md:grid-cols-[3.75rem_minmax(0,1fr)] md:grid-rows-1 named:grid-cols-[13rem_minmax(0,1fr)]">
      <ScrollRestoration />
      <a
        href="#main-content"
        className="sr-only z-40 border-2 border-accent bg-panel px-4 py-2 focus:not-sr-only focus:absolute focus:top-2 focus:left-2"
      >
        Skip to main content
      </a>
      <div className="flex items-center gap-1 bg-rail px-1 py-1 text-white md:hidden">
        <PhoneMenu>{menu}</PhoneMenu>
        <span className="min-w-0 truncate font-medium">
          {workspace?.name ?? config.appName}
        </span>
      </div>
      <nav
        aria-label="Primary"
        className="hidden bg-rail p-2 md:sticky md:top-(--page-top) md:z-10 md:block md:h-[calc(100dvh-var(--page-top))]"
      >
        {menu}
      </nav>
      <div className="grid min-w-0 grid-rows-[auto_minmax(0,1fr)]">
        <div>
          {demo && (
            <aside
              aria-label="Demo"
              className="border-b border-warn bg-panel px-5 py-1 text-[13px] font-medium"
            >
              Demo: made-up data
            </aside>
          )}
          <header className="hidden min-h-10 items-center justify-between gap-4 border-b border-line px-5 py-1.5 text-[14px] md:flex named:hidden">
            <span className="font-medium">{workspace?.name ?? config.appName}</span>
            <span className="text-mute">{workspace?.role}</span>
          </header>
        </div>
        <main id="main-content" tabIndex={-1} className="row-start-2 min-w-0">
          {signOut.isError && (
            <div className="p-3">
              <Notice tone="bad">
                You are still signed in. {messageOf(signOut.error)}
              </Notice>
            </div>
          )}
          <Outlet />
        </main>
      </div>
    </div>
  );
}
