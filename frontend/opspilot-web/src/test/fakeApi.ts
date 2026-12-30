export interface SentRequest {
  route: string;
  body: unknown;
  token: string | null;
  idempotencyKey: string | null;
}

export interface Reply {
  status?: number;
  body?: unknown;
  headers?: Record<string, string>;
}
type Handler = Reply | ((request: SentRequest) => Reply);

export const problem = (status: number, code: string, detail: string): Reply => ({
  status,
  body: { status, title: code, code, detail },
});

export const problems = (...errors: { code: string; description: string }[]): Reply => ({
  status: 400,
  body: { status: 400, code: "General.Validation", detail: "One or more errors", errors },
});

// Routes look like "GET /auth/me". A route without a handler fails the test through its answer.
export function fakeApi(handlers: Record<string, Handler>) {
  const sent: SentRequest[] = [];
  const routes: Record<string, Handler> = {
    "GET /auth/antiforgery": { body: { token: "token-1" } },
    "GET /auth/setup": { body: { available: false, demo: false } },
    ...handlers,
  };
  vi.stubGlobal(
    "fetch",
    vi.fn((input: string, init: RequestInit) => {
      const request: SentRequest = {
        route: `${init.method ?? "GET"} ${input.replace("/api/v1", "")}`,
        body:
          typeof init.body === "string" ? (JSON.parse(init.body) as unknown) : undefined,
        token: new Headers(init.headers).get("X-CSRF-TOKEN"),
        idempotencyKey: new Headers(init.headers).get("Idempotency-Key"),
      };
      sent.push(request);
      const handler = routes[request.route] ?? { status: 404 };
      const {
        status = 200,
        body,
        headers,
      } = typeof handler === "function" ? handler(request) : handler;

      return Promise.resolve(
        new Response(body === undefined ? null : JSON.stringify(body), {
          status,
          ...(headers === undefined ? {} : { headers }),
        }),
      );
    }),
  );

  return {
    routes,
    sent,
    bodyOf: (route: string) => sent.findLast((request) => request.route === route)?.body,
    count: (route: string) => sent.filter((request) => request.route === route).length,
  };
}
