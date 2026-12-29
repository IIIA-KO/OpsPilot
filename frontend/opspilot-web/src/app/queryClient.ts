import { MutationCache, QueryCache, QueryClient } from "@tanstack/react-query";
import { endSession, sessionKey } from "../features/auth/session";
import { ApiError } from "../shared/api/errors";

function isExpired(error: Error): boolean {
  return (
    error instanceof ApiError &&
    error.kind === "unauthorized" &&
    !error.has("Accounts.InvalidCredentials")
  );
}

export function createQueryClient(): QueryClient {
  const client: QueryClient = new QueryClient({
    queryCache: new QueryCache({
      onError: (error, query) => {
        if (query.queryKey[0] !== sessionKey[0] && isExpired(error)) {
          endSession(client, true);
        }
      },
    }),
    mutationCache: new MutationCache({
      onError: (error) => {
        if (isExpired(error)) {
          endSession(client, true);
        }
      },
    }),
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: (failures, error) =>
          failures < 2 &&
          error instanceof ApiError &&
          (error.kind === "network" || error.kind === "server"),
      },
      // A finished mutation would keep its input, which can hold a password.
      mutations: { gcTime: 0, retry: false },
    },
  });

  return client;
}
