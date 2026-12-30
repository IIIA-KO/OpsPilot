import { expect, type Page } from "@playwright/test";
import { checkPage, operator, testAt } from "./support";

const test = testAt("http://localhost:18083");

async function openDemo(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: "Try the demo" }).click();
  await expect(page.getByRole("heading", { name: "Choose an incident" })).toBeVisible();
}

const openRecording = (page: Page) =>
  page
    .getByRole("link", { name: "Open the investigation of Late confirmations" })
    .click();

test("a visitor sees recorded incidents with their model and date", async ({ page }) => {
  await openDemo(page);
  await expect(page.getByText(/Recorded on .* with /).first()).toBeVisible();
  await expect(page.getByRole("button", { name: /^Start |Investigate/ })).toHaveCount(0);
  await checkPage(page, "recorded-demo");
});

test("a visitor opens a finished investigation at once", async ({ page }) => {
  await openDemo(page);
  await openRecording(page);
  await expect(page.getByText(/This is a recording/)).toBeVisible();
  await expect(page.getByText(/mail provider/).first()).toBeVisible();
  await expect(page.getByRole("button", { name: /Cancel|Retry|Analyze/ })).toHaveCount(0);
  await checkPage(page, "recorded-analysis");
});

test("a visitor reads the evidence, what the AI got and the RCA document", async ({
  page,
}) => {
  await openDemo(page);
  await openRecording(page);
  await page.getByRole("link", { name: /^Evidence \(/ }).click();
  await expect(
    page.getByText(/Confirmation queue is falling behind/).first(),
  ).toBeVisible();
  await checkPage(page, "recorded-evidence");
  await page.getByRole("link", { name: "Sent to the AI" }).click();
  await expect(page.getByRole("heading", { name: /AI/ }).first()).toBeVisible();
  await checkPage(page, "recorded-ai");
});

test("a visitor downloads the RCA document but cannot change it", async ({ page }) => {
  await openDemo(page);
  await openRecording(page);
  await page.getByRole("link", { name: "Open the RCA" }).click();
  await expect(page.getByRole("button", { name: /Download/ }).first()).toBeVisible();
  await expect(page.getByRole("button", { name: /Edit|Approve|again/i })).toHaveCount(0);
  await checkPage(page, "recorded-rca");
});

test("a visitor finds no dead end on the other pages", async ({ page }) => {
  await openDemo(page);
  for (const [name, heading, file] of [
    ["Overview", "Recent investigations", "recorded-overview"],
    ["Investigations", "What went wrong, and when?", "recorded-investigations"],
    ["Integrations", "Integrations", "recorded-integrations"],
    ["AI settings", "Analysis", "recorded-settings"],
  ] as const) {
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.getByRole("link", { name, exact: true }).first().click();
    await expect(page.getByRole("heading", { name: heading, exact: true })).toBeVisible();
    await expect(page.getByRole("alert")).toHaveCount(0);
    await page.screenshot({ path: `test-results/pages/${file}.png` });
  }
});

test("the operator cannot connect an AI provider", () => {
  let refusal = "";
  try {
    operator(
      "set-demo-ai --type Anthropic --model any",
      "key-that-is-not-real\n",
      "prepare-demo",
    );
  } catch (error) {
    refusal = String((error as { stderr?: unknown }).stderr);
  }
  expect(refusal).toContain("never calls an AI");
  expect(refusal).not.toContain("key-that-is-not-real");
});
