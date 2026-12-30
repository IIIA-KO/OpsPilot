import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { isDeepStrictEqual } from "node:util";
import type { APIRequestContext } from "@playwright/test";
import { filterInvestigations, type InvestigationList } from "../demo/investigations";
import { workspaceName } from "../demo/names";

type Answers = Record<string, unknown>;
interface Demo {
  incidents: { id: string; recording: { investigationId: string } }[];
}
interface Account {
  id: string;
  workspaces: { id: string }[];
}

const folder = new URL("../demo/answers/", import.meta.url);
const parts = [
  "",
  "/evidence",
  "/evidence-collections",
  "/evidence-requests",
  "/ai-requests",
  "/results",
  "/analysis-runs",
  "/rca-document",
];

// Everything a visitor of the recorded demo can read, with readable names in place of random IDs.
export async function collectAnswers(request: APIRequestContext) {
  const read = async <T>(path: string): Promise<T> => {
    const response = await request.get(`/api/v1${path}`);
    if (!response.ok()) {
      throw new Error(`${path}: ${String(response.status())}`);
    }

    return (await response.json()) as T;
  };

  const account = await read<Account>("/auth/me");
  const workspaceId = account.workspaces[0]?.id ?? "";
  const workspace = `/workspaces/${workspaceId}`;
  const names = new Map([
    [workspaceId, workspaceName],
    [account.id, "visitor"],
  ]);
  const rename = (value: unknown) => {
    let text = JSON.stringify(value);
    for (const [id, name] of names) {
      text = text.replaceAll(id, name);
    }

    return JSON.parse(text) as Answers;
  };

  const { incidents } = await read<Demo>(`${workspace}/demo`);
  for (const { id, recording } of incidents) {
    names.set(recording.investigationId, id);
  }

  const sources = await read<{ items: { id: string; name: string }[] }>(
    `${workspace}/integrations`,
  );
  for (const { id, name } of sources.items) {
    names.set(id, name.toLowerCase().replaceAll(/\W+/g, "-"));
  }

  const common: Answers = { "/auth/me": account };
  for (const path of [
    workspace,
    `${workspace}/demo`,
    `${workspace}/investigations?pageSize=100`,
    `${workspace}/integrations`,
    `${workspace}/ai-providers`,
    `${workspace}/ai-settings`,
  ]) {
    common[path] = await read(path);
  }

  // These are created with the demo itself, so they differ after every start.
  const sourceList = common[`${workspace}/integrations`] as {
    items: { createdAt: string }[];
  };
  for (const item of [common[workspace] as { createdAt: string }, ...sourceList.items]) {
    item.createdAt = "2026-12-30T12:00:00+00:00";
  }

  const list = common[`${workspace}/investigations?pageSize=100`] as InvestigationList;
  for (const query of [
    "",
    "pageSize=4&page=2",
    "search=15%3A14&pageSize=20",
    "search=SAMPLE&status=completed",
    "status=failed",
  ]) {
    const expected = await read(`${workspace}/investigations?${query}`);
    if (
      !isDeepStrictEqual(filterInvestigations(list, new URLSearchParams(query)), expected)
    ) {
      throw new Error(`The demo on the website filters differently: ${query}`);
    }
  }

  const files: Record<string, Answers> = { common: rename(common) };
  for (const { id, recording } of incidents) {
    const root = `${workspace}/investigations/${recording.investigationId}`;
    const answers: Answers = {};
    for (const part of parts) {
      answers[root + part] = await read(root + part);
    }

    const evidence = answers[`${root}/evidence`] as { items: { id: string }[] };
    const first = evidence.items[0];
    if (!isDeepStrictEqual(await read(`${root}/evidence/${first?.id ?? ""}`), first)) {
      throw new Error("One piece of evidence differs from the same one in the list.");
    }

    const results = answers[`${root}/results`] as { items: { version: number }[] };
    for (const { version } of results.items) {
      const path = `${root}/results/${String(version)}`;
      answers[path] = await read(path);
    }

    const sent = answers[`${root}/ai-requests`] as { items: { id: string }[] };
    for (const item of sent.items) {
      const path = `${root}/ai-requests/${item.id}`;
      answers[path] = await read(path);
    }

    files[id] = rename(answers);
  }

  return files;
}

export function saveAnswers(files: Record<string, Answers>): void {
  mkdirSync(folder, { recursive: true });
  for (const [name, answers] of Object.entries(files)) {
    writeFileSync(new URL(`${name}.json`, folder), `${JSON.stringify(answers)}\n`);
  }
}

export const savedAnswers = (name: string) =>
  JSON.parse(readFileSync(new URL(`${name}.json`, folder), "utf8")) as Answers;
