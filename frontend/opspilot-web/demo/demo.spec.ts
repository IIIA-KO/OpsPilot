import { expect, type Page } from "@playwright/test";
import { visitorJourneys } from "../e2e/demoJourneys";
import { testAt } from "../e2e/support";

const test = testAt("http://127.0.0.1:18092");
const recording = "/demo/workspaces/sample-shop/investigations/queue-backlog";

async function openDemo(page: Page) {
  page.on("request", (request) => {
    expect.soft(request.url(), "nothing calls a server").not.toContain("/api/");
  });
  page.on("console", (message) => {
    if (message.type() === "error") {
      expect.soft(`${message.text()} ${message.location().url}`, "console").toBe("");
    }
  });
  await page.goto("/demo/");
  await expect(page.getByRole("heading", { name: "Choose an incident" })).toBeVisible();
}

visitorJourneys(test, openDemo);

test("every view of a recording can be opened by its address", async ({ page }) => {
  await openDemo(page);
  for (const [view, text] of [
    ["", /mail provider/],
    ["/evidence", /Confirmation queue is falling behind/],
    ["/rca", /Root cause analysis/],
    ["/ai", /Sent to the AI/],
  ] as const) {
    const response = await page.goto(`${recording}${view}/`);
    expect(response?.status()).toBe(200);
    await expect(page.getByText(text).first()).toBeVisible();
    expect(new URL(page.url()).pathname).toBe(`${recording}${view}`);
  }
});

test("the RCA document downloads as a file", async ({ page }) => {
  await openDemo(page);
  await page.goto(`${recording}/rca/`);
  const download = page.waitForEvent("download");
  await page
    .getByRole("button", { name: /Download/ })
    .first()
    .click();
  expect((await download).suggestedFilename()).toMatch(/\.md$/);
});

test("a visitor signs out, comes back and finds the website", async ({ page }) => {
  await openDemo(page);
  await expect(page.getByRole("link", { name: "Home", exact: true })).toHaveAttribute(
    "href",
    "/",
  );
  await page.getByRole("button", { name: "Sign out" }).first().click();
  await page.getByRole("button", { name: "Try the demo" }).click();
  await expect(page.getByRole("heading", { name: "Choose an incident" })).toBeVisible();
});
