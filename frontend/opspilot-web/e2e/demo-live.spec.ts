import { expect, type Page } from "@playwright/test";
import { checkPage, operator, testAt } from "./support";

const test = testAt("http://localhost:18082");

test.describe.configure({ mode: "serial" });

async function openDemo(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: "Try the demo" }).click();
  await expect(page.getByRole("heading", { name: "Demo", exact: true })).toBeVisible();
}

test("the operator connects an AI provider with a command", () => {
  const output = operator(
    "set-demo-ai --type OpenAICompatible --model fake-model --base-url http://host.docker.internal:18099/v1",
    "demo-key-that-is-not-real\n",
    "prepare-demo",
  );
  expect(output).not.toContain("demo-key-that-is-not-real");
});

test("a visitor opens the demo without an account", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Try the demo" })).toBeVisible();
  await expect(page.getByLabel("Password")).toHaveCount(0);
  await checkPage(page, "demo-login");

  await openDemo(page);
  await expect(page.getByText("Demo: made-up data")).toBeVisible();
  await expect(page.getByRole("button", { name: /^Start / })).toHaveCount(6);
  await expect(page.getByRole("row", { name: /^api-gateway/ })).toBeVisible();
  await expect(page.getByRole("link", { name: "People" })).toHaveCount(0);
  await checkPage(page, "demo");
});

test("a visitor starts an incident, and nobody can start a second one", async ({
  page,
}) => {
  await openDemo(page);
  await page.getByRole("button", { name: "Start Orders time out" }).click();
  await expect(page.getByText("Orders time out: running")).toBeVisible();
  await expect(page.getByRole("button", { name: "Investigate" })).toBeDisabled();
  for (const start of await page.getByRole("button", { name: /^Start / }).all()) {
    await expect(start).toBeDisabled();
  }
  await expect(
    page.getByRole("listitem").filter({ hasText: "inventory-service" }).first(),
  ).toBeVisible({ timeout: 15_000 });
  await checkPage(page, "demo-running");
});

test("the incident can be investigated after a while", async ({ page }) => {
  await openDemo(page);
  await expect(page.getByRole("button", { name: "Investigate" })).toBeEnabled({
    timeout: 28_000,
  });
});

test("a visitor lets OpsPilot investigate the incident", async ({ page }) => {
  await openDemo(page);
  await page.getByRole("button", { name: "Investigate" }).click({ timeout: 20_000 });
  await expect(page).toHaveURL(/\/investigations\/[0-9a-f-]{36}/);
});

test("a visitor reads the analysis", async ({ page }) => {
  await openDemo(page);
  await page.getByRole("link", { name: "Open the investigation" }).click();
  await expect(
    page.getByText("all 5 database connections of inventory-service were in use").first(),
  ).toBeVisible({ timeout: 20_000 });
  await expect(page.getByRole("button", { name: /Cancel|Retry|Analyze/ })).toHaveCount(0);
  await checkPage(page, "demo-analysis");
});

test("a visitor creates the RCA document but cannot change it", async ({ page }) => {
  await openDemo(page);
  await page.getByRole("link", { name: "Open the investigation" }).click();
  await page.getByRole("link", { name: "Write the RCA" }).click();
  await page.getByRole("button", { name: "Create the draft" }).click();
  await expect(page.getByRole("button", { name: "Download" })).toBeVisible();
  await expect(page.getByRole("button", { name: /Edit|Approve|again/i })).toHaveCount(0);
  await checkPage(page, "demo-rca");
});

test("the operator saves the investigation as a recording", () => {
  const file = JSON.parse(
    operator("record-demo --incident database-timeout", "", "prepare-demo"),
  ) as { incident: { id: string }; tables: Record<string, unknown[]> };
  expect(file.incident.id).toBe("database-timeout");
  expect(file.tables.rca_documents).toHaveLength(1);
  expect(file.tables.evidence?.length).toBeGreaterThan(0);
});

test("a visitor cannot send a change that the demo does not offer", async ({ page }) => {
  await openDemo(page);
  const [workspace] = /workspaces\/[0-9a-f-]{36}/.exec(page.url()) ?? [];
  const answers = await page.evaluate(async (path) => {
    const { token } = (await (await fetch("/api/v1/auth/antiforgery")).json()) as {
      token: string;
    };
    const send = async (method: string, url: string) => {
      const answer = await fetch(`/api/v1/${url}`, {
        method,
        headers: { "X-CSRF-TOKEN": token, "Content-Type": "application/json" },
        body: "{}",
      });
      return answer.status;
    };

    return [
      await send("POST", `${path}/investigations`),
      await send("POST", `${path}/integrations`),
      await send("PUT", `${path}/ai-settings`),
      await send("POST", "auth/change-password"),
      (await fetch(`/api/v1/${path}/members`)).status,
    ];
  }, workspace ?? "");
  expect(answers).toEqual([403, 403, 403, 403, 403]);
});
