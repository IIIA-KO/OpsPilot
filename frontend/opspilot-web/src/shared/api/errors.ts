export type ApiErrorKind =
  | "network"
  | "unauthorized"
  | "forbidden"
  | "notFound"
  | "validation"
  | "conflict"
  | "rateLimited"
  | "server";

export interface ApiProblem {
  code: string;
  description: string;
}

export class ApiError extends Error {
  readonly kind: ApiErrorKind;
  readonly problems: readonly ApiProblem[];

  constructor(kind: ApiErrorKind, message: string, problems: readonly ApiProblem[] = []) {
    super(message);
    this.name = "ApiError";
    this.kind = kind;
    this.problems = problems;
  }

  has(code: string): boolean {
    return this.problems.some((problem) => problem.code === code);
  }
}

const kinds: Partial<Record<number, ApiErrorKind>> = {
  400: "validation",
  401: "unauthorized",
  403: "forbidden",
  404: "notFound",
  409: "conflict",
  429: "rateLimited",
};

const defaults: Record<ApiErrorKind, string> = {
  network: "OpsPilot cannot be reached. Check your connection and try again.",
  unauthorized: "Your session has ended. Sign in again.",
  forbidden: "Your role in this workspace does not allow this.",
  notFound: "This does not exist, or you have no access to it.",
  validation: "The server did not accept this. Check the values and try again.",
  conflict: "Someone else changed this at the same time. Reload and try again.",
  rateLimited: "Too many requests. Wait a minute and try again.",
  server: "Something went wrong on the server. Try again in a moment.",
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

function problemsOf(body: unknown): ApiProblem[] {
  if (!isRecord(body)) {
    return [];
  }

  if (Array.isArray(body.errors)) {
    return body.errors
      .filter(isRecord)
      .flatMap((item) =>
        typeof item.code === "string" && typeof item.description === "string"
          ? [{ code: item.code, description: item.description }]
          : [],
      );
  }

  return typeof body.code === "string" && typeof body.detail === "string"
    ? [{ code: body.code, description: body.detail }]
    : [];
}

export async function toApiError(response: Response): Promise<ApiError> {
  const kind = kinds[response.status] ?? "server";
  const body: unknown = await response.json().catch(() => undefined);
  // What the server says about its own failure is not shown, but its code can tell what failed.
  const problems =
    kind === "server"
      ? problemsOf(body).map(({ code }) => ({ code, description: defaults.server }))
      : problemsOf(body);
  const seconds = Number(response.headers.get("Retry-After"));
  const retryAfter = kind === "rateLimited" && seconds > 0 ? seconds : undefined;
  const said =
    kind === "server" ? "" : problems.map((problem) => problem.description).join(" ");
  const message =
    retryAfter === undefined
      ? said || defaults[kind]
      : `Too many requests. Try again in ${String(retryAfter)} seconds.`;

  return new ApiError(kind, message, problems);
}

export function networkError(): ApiError {
  return new ApiError("network", defaults.network);
}

export function sessionReplaced(): ApiError {
  return new ApiError("unauthorized", defaults.unauthorized);
}

export function messageOf(error: unknown): string {
  return error instanceof ApiError ? error.message : defaults.server;
}
