import { expect, type Page } from "@playwright/test";
import { collectAnswers, savedAnswers, saveAnswers } from "./demoAnswers";
import { visitorJourneys } from "./demoJourneys";
import { operator, testAt } from "./support";

const test = testAt("http://localhost:18083");

async function openDemo(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: "Try the demo" }).click();
  await expect(page.getByRole("heading", { name: "Choose an incident" })).toBeVisible();
}

visitorJourneys(test, openDemo);

test("the demo on the website gives the answers of the API", async ({ page }) => {
  await openDemo(page);
  const answers = await collectAnswers(page.request);
  if (process.env.UPDATE_DEMO_ANSWERS === "true") {
    saveAnswers(answers);
  }
  for (const [name, expected] of Object.entries(answers)) {
    expect.soft(savedAnswers(name), name).toEqual(expected);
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
