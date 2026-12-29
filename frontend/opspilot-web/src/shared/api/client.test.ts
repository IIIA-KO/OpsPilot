import { fakeApi, problem } from "../../test/fakeApi";
import { api, bindAccount } from "./client";
import { ApiError } from "./errors";

const failureOf = async (call: Promise<unknown>) => {
  const error: unknown = await call.then(
    () => undefined,
    (reason: unknown) => reason,
  );
  expect(error).toBeInstanceOf(ApiError);

  return error as ApiError;
};

describe("api client", () => {
  it("sends one antiforgery token with every change and none with reads", async () => {
    const server = fakeApi({ "GET /a": { body: 1 }, "POST /b": { status: 204 } });

    await api.get("/a");
    await api.post("/b");
    await api.post("/b", { value: 1 });

    expect(server.sent.map(({ route, token }) => [route, token])).toEqual([
      ["GET /a", null],
      ["GET /auth/antiforgery", null],
      ["POST /b", "token-1"],
      ["POST /b", "token-1"],
    ]);
    expect(vi.mocked(fetch).mock.lastCall?.[1]).toMatchObject({ credentials: "include" });
  });

  it("fetches a new token once when the old one is refused", async () => {
    const server = fakeApi({});
    server.routes["GET /auth/antiforgery"] = () => ({
      body: { token: `token-${String(server.count("GET /auth/antiforgery"))}` },
    });
    server.routes["POST /b"] = ({ token }) =>
      token === "token-2"
        ? { status: 204 }
        : problem(400, "General.InvalidAntiforgeryToken", "The token is not valid.");

    await api.post("/b");

    expect(server.count("POST /b")).toBe(2);
    server.routes["POST /b"] = problem(
      400,
      "General.InvalidAntiforgeryToken",
      "Invalid.",
    );
    await failureOf(api.post("/b"));
    expect(server.count("POST /b")).toBe(4);
  });

  it.each([
    ["repeats the request for the same account", { body: { id: "alice" } }, 2],
    ["does not act for someone else", { body: { id: "bob" } }, 1],
    ["does not repeat it after signing out", { status: 401 }, 1],
  ])("%s when the token is refused", async (_, me, sent) => {
    const refused = problem(400, "General.InvalidAntiforgeryToken", "Invalid.");
    const server = fakeApi({});
    server.routes["GET /auth/me"] = () =>
      server.count("GET /auth/me") === 1 ? { body: { id: "alice" } } : me;
    server.routes["POST /b"] = () =>
      server.count("POST /b") === 1 ? refused : { status: 204 };
    bindAccount("alice");

    if (sent === 2) {
      await api.post("/b");
    } else {
      expect((await failureOf(api.post("/b"))).kind).toBe("unauthorized");
    }

    expect(server.count("POST /b")).toBe(sent);
  });

  it("sends nothing when someone else signed in before the first change", async () => {
    const server = fakeApi({
      "GET /auth/me": { body: { id: "bob" } },
      "POST /b": { status: 204 },
    });
    bindAccount("alice");

    expect((await failureOf(api.post("/b"))).kind).toBe("unauthorized");
    expect((await failureOf(api.post("/b"))).kind).toBe("unauthorized");

    expect(server.count("POST /b")).toBe(0);
  });

  it("sends nothing when the account changes while the change is waiting", async () => {
    const server = fakeApi({
      "GET /auth/antiforgery": () => {
        bindAccount("bob");

        return { body: { token: "token-of-bob" } };
      },
      "GET /auth/me": { body: { id: "bob" } },
      "POST /b": { status: 204 },
    });
    bindAccount("alice");

    expect((await failureOf(api.post("/b"))).kind).toBe("unauthorized");

    expect(server.count("POST /b")).toBe(0);
  });

  it("checks the account again when the check itself failed", async () => {
    const server = fakeApi({
      "GET /auth/me": { status: 500 },
      "POST /b": { status: 204 },
    });
    bindAccount("alice");
    await failureOf(api.post("/b"));
    server.routes["GET /auth/me"] = { body: { id: "bob" } };

    await failureOf(api.post("/b"));

    expect(server.count("POST /b")).toBe(0);
  });

  it.each([
    [401, "unauthorized"],
    [403, "forbidden"],
    [404, "notFound"],
    [409, "conflict"],
    [500, "server"],
    [502, "server"],
  ])("turns an empty %i answer into a readable %s error", async (status, kind) => {
    fakeApi({ "GET /a": { status } });

    const error = await failureOf(api.get("/a"));

    expect(error.kind).toBe(kind);
    expect(error.message).toMatch(/\w+ .*\./);
  });

  it("does not repeat what a server error says", async () => {
    fakeApi({ "GET /a": problem(500, "Internal", "connection string") });

    expect((await failureOf(api.get("/a"))).message).not.toContain("connection string");
  });

  it("says how long to wait after too many requests", async () => {
    fakeApi({ "GET /a": { status: 429, headers: { "Retry-After": "42" } } });

    expect((await failureOf(api.get("/a"))).message).toContain("42 seconds");
  });

  it("tells a lost connection apart from a refused request", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));

    expect((await failureOf(api.get("/a"))).kind).toBe("network");
  });
});
