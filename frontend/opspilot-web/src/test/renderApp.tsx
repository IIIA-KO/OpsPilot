import { render } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter } from "react-router";
import { App } from "../app/App";
import { createQueryClient } from "../app/queryClient";
import { routes } from "../app/router";
import type { Account, WorkspaceRole } from "../features/auth/session";

export const workspaceId = "0193f0a0-0000-7000-8000-0000000001a1";
export const workspacePath = `/workspaces/${workspaceId}`;

export const accountWith = (role: WorkspaceRole, demo = false): Account => ({
  demo,
  id: "0193f0a0-0000-7000-8000-000000000101",
  email: "alice@example.test",
  displayName: "Alice",
  workspaces: [{ id: workspaceId, name: "Platform team", slug: "platform-team", role }],
});

export function renderApp(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  const client = createQueryClient();
  client.setDefaultOptions({
    ...client.getDefaultOptions(),
    queries: { ...client.getDefaultOptions().queries, retryDelay: 1 },
  });
  const user = userEvent.setup();
  render(<App client={client} router={router} />);

  return { router, client, user };
}
