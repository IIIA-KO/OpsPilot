import { filterInvestigations, type InvestigationList } from "./investigations";

type Answers = Record<string, unknown>;

const prefix = "/api/v1";
const files = import.meta.glob<Answers>("./answers/*.json", { import: "default" });
const investigation = /^\/workspaces\/[^/]+\/investigations\/([^/]+)/;
const evidenceItem = /^(.+\/evidence)\/([^/]+)$/;

let signedIn = true;

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });

const problem = (status: number, code: string, detail: string) =>
  json({ status, title: code, code, detail }, status);

const load = async (name: string): Promise<Answers> =>
  (await files[`./answers/${name}.json`]?.()) ?? {};

async function read(path: string, params: URLSearchParams): Promise<unknown> {
  const incident = investigation.exec(path)?.[1];
  if (incident !== undefined) {
    const answers = await load(incident);
    const [, list, id] = evidenceItem.exec(path) ?? [];
    if (list !== undefined) {
      const evidence = answers[list] as { items: { id: string }[] } | undefined;
      return evidence?.items.find((item) => item.id === id);
    }

    return answers[path];
  }

  const answers = await load("common");
  return path.endsWith("/investigations")
    ? filterInvestigations(answers[`${path}?pageSize=100`] as InvestigationList, params)
    : answers[path];
}

async function answer(method: string, url: URL): Promise<Response> {
  const path = url.pathname.slice(prefix.length);
  switch (`${method} ${path}`) {
    case "GET /auth/setup":
      return json({ available: false, demo: true });
    case "GET /auth/antiforgery":
      return json({ token: "demo" });
    case "POST /auth/logout":
      signedIn = false;
      return new Response(null, { status: 204 });
    case "POST /auth/demo":
      signedIn = true;
      return json(await read("/auth/me", url.searchParams));
  }

  if (!signedIn) {
    return problem(401, "General.Unauthorized", "Sign in first.");
  }

  if (method !== "GET") {
    return problem(
      403,
      "Demo.NotAllowed",
      "This change is not allowed in the public demo.",
    );
  }

  const body = await read(path, url.searchParams);
  if (body === undefined) {
    console.error(`The demo has no answer for ${path}`);
    return problem(404, "General.NotFound", "This does not exist in the demo.");
  }

  return json(body);
}

export function answerFromRecordings(): void {
  const realFetch = window.fetch.bind(window);
  window.fetch = (input, init) => {
    const url = new URL(input instanceof Request ? input.url : input, location.href);
    return url.origin === location.origin && url.pathname.startsWith(`${prefix}/`)
      ? answer(init?.method ?? "GET", url)
      : realFetch(input, init);
  };
}
