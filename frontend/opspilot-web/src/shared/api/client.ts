import { config } from "../../config";
import { ApiError, networkError, sessionReplaced, toApiError } from "./errors";

type Method = "GET" | "POST" | "PUT" | "DELETE";

interface RequestOptions {
  body?: unknown;
  signal?: AbortSignal;
  idempotencyKey?: string;
}

let antiforgeryToken: string | undefined;
let accountId: string | null = null;
let serverOffset: number | undefined;

// The clock of the visitor may be wrong, so countdowns use the time of the server.
export const serverNow = () => Date.now() + (serverOffset ?? 0);

// The token belongs to the signed-in account, so it is fetched again after every change of the session.
export function resetAntiforgeryToken(): void {
  antiforgeryToken = undefined;
}

export function bindAccount(id: string | null): void {
  accountId = id;
  serverOffset = undefined;
  resetAntiforgeryToken();
}

async function send(path: string, init: RequestInit): Promise<Response> {
  let response: Response;
  try {
    response = await fetch(`${config.apiBaseUrl}${path}`, {
      ...init,
      credentials: "include",
    });
  } catch (error) {
    if (init.signal?.aborted) {
      throw error;
    }

    throw networkError();
  }

  const sentAt = Date.parse(response.headers.get("Date") ?? "");
  const offset = sentAt - Date.now();
  // The header counts whole seconds. Following every answer would move countdowns back and forth.
  if (
    !Number.isNaN(offset) &&
    (serverOffset === undefined || Math.abs(offset - serverOffset) > 2_000)
  ) {
    serverOffset = offset;
  }

  if (!response.ok) {
    throw await toApiError(response);
  }

  return response;
}

// Another tab may have signed in as someone else. Their account must not carry out what this tab asked for.
async function requireSameAccount(): Promise<void> {
  if (accountId === null) {
    return;
  }

  const response = await send("/auth/me", { method: "GET" });
  if (((await response.json()) as { id: string }).id !== accountId) {
    throw sessionReplaced();
  }
}

async function getAntiforgeryToken(): Promise<string> {
  if (antiforgeryToken === undefined) {
    const response = await send("/auth/antiforgery", { method: "GET" });
    const { token } = (await response.json()) as { token: string };
    // Checked after the token is fetched: if the account changes later, the server refuses this token.
    await requireSameAccount();
    antiforgeryToken = token;
  }

  return antiforgeryToken;
}

async function request(
  method: Method,
  path: string,
  { body, signal, idempotencyKey }: RequestOptions,
  sender: string | null,
): Promise<Response> {
  const headers: Record<string, string> = { Accept: "application/json" };
  if (method !== "GET") {
    headers["X-CSRF-TOKEN"] = await getAntiforgeryToken();
    // The page may have moved on to another account while this waited for the token.
    if (accountId !== sender) {
      throw sessionReplaced();
    }
  }

  if (idempotencyKey !== undefined) {
    headers["Idempotency-Key"] = idempotencyKey;
  }

  if (body !== undefined) {
    headers["Content-Type"] = "application/json";
  }

  return send(path, {
    method,
    headers,
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    ...(signal === undefined ? {} : { signal }),
  });
}

async function call<T>(
  method: Method,
  path: string,
  options: RequestOptions = {},
): Promise<T> {
  const sender = accountId;
  let response: Response;
  try {
    response = await request(method, path, options, sender);
  } catch (error) {
    // The session changed since the token was fetched. Nothing ran on the server.
    if (!(error instanceof ApiError) || !error.has("General.InvalidAntiforgeryToken")) {
      throw error;
    }

    resetAntiforgeryToken();
    response = await request(method, path, options, sender);
  }

  return (response.status === 204 ? undefined : await response.json()) as T;
}

export const api = {
  get: <T>(path: string, signal?: AbortSignal) =>
    call<T>("GET", path, signal === undefined ? {} : { signal }),
  post: <T = void>(path: string, body?: unknown, idempotencyKey?: string) =>
    call<T>("POST", path, {
      body,
      ...(idempotencyKey === undefined ? {} : { idempotencyKey }),
    }),
  put: <T = void>(path: string, body: unknown) => call<T>("PUT", path, { body }),
  delete: (path: string) => call<undefined>("DELETE", path),
};
