import {
  useQuery,
  type QueryClient,
  type QueryFunctionContext,
} from "@tanstack/react-query";
import { createContext, useContext } from "react";
import { api, bindAccount } from "../../shared/api/client";
import { ApiError } from "../../shared/api/errors";

export type WorkspaceRole = "Owner" | "Admin" | "Member" | "Viewer";

export interface WorkspaceMembership {
  id: string;
  name: string;
  slug: string;
  role: WorkspaceRole;
}

export interface Account {
  id: string;
  email: string;
  displayName: string;
  demo: boolean;
  workspaces: WorkspaceMembership[];
}

export interface Session {
  account: Account | null;
  expired: boolean;
}

export const sessionKey = ["session"] as const;

function removeAccountData(client: QueryClient): void {
  client.removeQueries({ predicate: (query) => query.queryKey[0] !== sessionKey[0] });
}

async function fetchSession({ client, signal }: QueryFunctionContext): Promise<Session> {
  const previous = client.getQueryData<Session>(sessionKey)?.account;
  let account: Account | null;
  try {
    account = await api.get<Account>("/auth/me", signal);
  } catch (error) {
    if (!(error instanceof ApiError) || error.kind !== "unauthorized") {
      throw error;
    }

    account = null;
  }

  // Another tab may have signed out, or signed in as someone else.
  if (previous?.id !== account?.id) {
    bindAccount(account?.id ?? null);
    removeAccountData(client);
  }

  return { account, expired: Boolean(previous) && account === null };
}

export function useSession() {
  return useQuery({ queryKey: sessionKey, queryFn: fetchSession });
}

export function startSession(client: QueryClient, account: Account): void {
  bindAccount(account.id);
  // An answer from before the sign-in must not end the new session.
  void client.cancelQueries();
  removeAccountData(client);
  client.setQueryData<Session>(sessionKey, { account, expired: false });
}

export function endSession(client: QueryClient, expired: boolean): void {
  bindAccount(null);
  void client.cancelQueries();
  client.setQueryData<Session>(sessionKey, { account: null, expired });
  removeAccountData(client);
}

export const AccountContext = createContext<Account | null>(null);

export function useAccount(): Account {
  const account = useContext(AccountContext);
  if (!account) {
    throw new Error("useAccount needs a signed-in account");
  }

  return account;
}
