import { readFile } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { AxeBuilder } from "@axe-core/playwright";
import { test as base, expect, type Page } from "@playwright/test";

// Headless Chrome 159 on macOS closes itself after 30 seconds, so every test starts its own.
const test = base.extend({
  page: async ({ playwright }, run) => {
    const browser = await playwright.chromium.launch({ channel: "chrome" });
    const context = await browser.newContext({ baseURL: "http://localhost:18080" });
    const page = await context.newPage();
    page.setDefaultTimeout(10_000);
    await run(page);
    await browser.close();
  },
});

const password = randomBytes(18).toString("base64url");
const token = randomBytes(18).toString("base64url");

function operator(command: string, input = ""): string {
  return execFileSync(
    "bash",
    ["-c", `${process.env.E2E_COMPOSE ?? ""} run --rm -T migrate ${command}`],
    { input, encoding: "utf8", stdio: "pipe" },
  );
}

// The sample services rarely fail within the first minute, so the incident is written here.
async function writeIncident() {
  const line = (minutesAgo: number, message: string, status: number) => [
    `${String(Date.now() - minutesAgo * 60_000)}000000`,
    JSON.stringify({ message, route: "/orders", status, traceId: "4bf92f3577b34da6" }),
  ];
  const stream = (service: string, values: string[][]) => ({
    stream: { service, level: "error", environment: "demo" },
    values,
  });
  const minutes = [9, 8.6, 8.2, 7.5, 7.4, 7.3, 7, 6.1, 5.2, 5.1, 3];
  const answer = await fetch("http://127.0.0.1:18031/loki/api/v1/push", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      streams: [
        stream(
          "inventory-service",
          minutes.map((minute) =>
            line(minute, "No database connection within 30 s, 5 of 5 in use", 503),
          ),
        ),
        stream(
          "orders-service",
          minutes.map((minute) =>
            line(
              minute - 0.02,
              "Request failed: <b>inventory-service</b> answered 503",
              502,
            ),
          ),
        ),
      ],
    }),
  });
  expect(answer.status).toBe(204);
}

async function signIn(page: Page, email: string) {
  await page.goto("/login");
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Show Password" }).click();
  await page.screenshot({ path: "test-results/pages/login-shown.png" });
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Overview" })).toBeVisible();
}

async function checkPage(page: Page, name: string) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
    const { violations } = await new AxeBuilder({ page }).analyze();
    const summary = violations.map(({ id, nodes }) => [
      id,
      nodes.map((node) => node.html),
    ]);
    expect.soft(summary, `${name}, ${colorScheme}`).toEqual([]);
    for (const [device, width, height] of [
      ["phone", 360, 740],
      ["desktop", 1280, 800],
    ] as const) {
      await page.setViewportSize({ width, height });
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      const empty = await page.evaluate(() => {
        const end = document.getElementById("root")?.getBoundingClientRect().bottom ?? 0;

        return (
          document.documentElement.scrollHeight - Math.max(innerHeight, end + scrollY)
        );
      });
      expect.soft(empty, `${name} scrolls past its end on a ${device}`).toBeLessThan(2);
      expect.soft(overflow, `${name} is wider than a ${device}`).toBeLessThanOrEqual(0);
      await page.screenshot({
        path: `test-results/pages/${name}-${colorScheme}-${device}.png`,
      });
    }
  }
}

test.describe.configure({ mode: "serial" });

test.beforeEach(({ page }) => {
  page.on("pageerror", (error) => {
    expect.soft(error.message, "error in the page").toBe("");
  });
  page.on("console", (message) => {
    if (message.text().includes("Content Security Policy")) {
      expect.soft(message.text(), "blocked by the security policy").toBe("");
    }
  });
});

test("the first owner sets up the workspace", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Set up OpsPilot" })).toBeVisible();
  await checkPage(page, "setup");

  await page.getByLabel("Setup code").fill("WRONG-WRONG-WRONG-WRONG");
  await page.getByLabel("Your name").fill("Alice");
  await page.getByLabel("Email").fill("alice@example.test");
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByLabel("Workspace name").fill("Platform team");
  await page.getByRole("button", { name: "Save and continue" }).click();
  await expect(page.getByLabel("Setup code")).toHaveAttribute("aria-invalid", "true");

  const code = /Setup code: (\S+)/.exec(operator("create-setup-code"))?.[1];
  await page.getByLabel("Setup code").fill(code ?? "");
  await page.getByRole("button", { name: "Save and continue" }).click();
  await expect(page.getByRole("heading", { name: "Overview" })).toBeVisible();
  await checkPage(page, "overview-new");

  await page
    .getByRole("main")
    .getByRole("link", { name: "Connect a data source" })
    .last()
    .click();
  await page.getByLabel("Name").fill("Demo metrics");
  await page.getByLabel("Base URL").fill("http://prometheus:9090");
  await checkPage(page, "integration-new");
  await page.getByRole("button", { name: "Save and test" }).click();
  await expect(page.getByText(/Connection works/)).toBeVisible();
  await checkPage(page, "integration");

  await page.getByRole("link", { name: "Add", exact: true }).click();
  await page.getByLabel("Type").selectOption("loki");
  await page.getByLabel("Name").fill("Broken logs");
  await page.getByLabel("Base URL").fill("http://loki:3999");
  await page.getByLabel("Access").selectOption("bearerToken");
  await page.getByLabel("Token", { exact: true }).fill(token);
  await page.getByRole("button", { name: "Save and test" }).click();
  await expect(page.getByText(/Connection failed/)).toBeVisible();
  await expect(page.getByText("Stored encrypted")).toBeVisible();
  expect(await page.content()).not.toContain(token);
  await checkPage(page, "integration-failed");
});

test("the owner connects an AI provider and agrees to send evidence", async ({
  page,
}) => {
  await signIn(page, "alice@example.test");
  await page.getByRole("link", { name: "AI settings" }).click();
  await page.getByRole("link", { name: "Add provider" }).click();
  await page.getByLabel("Service").selectOption("own");
  await page.getByLabel("Name").fill("Local model");
  await page.getByLabel("Base URL").fill("http://host.docker.internal:18099/v1");
  await page.getByLabel("Model").fill("fake-model");
  await page.getByLabel("API key", { exact: true }).fill(token);
  await checkPage(page, "provider-new");
  await page.getByRole("button", { name: "Save and test" }).click();
  await expect(page.getByText(/Connection works/)).toBeVisible();
  expect(await page.content()).not.toContain(token);

  await page.getByRole("button", { name: "Allow evidence…" }).click();
  await expect(page.getByRole("alertdialog")).toContainText("host.docker.internal:18099");
  await checkPage(page, "consent");
  await page.keyboard.press("Escape");
  await expect(page.getByRole("alertdialog")).toBeHidden();
  await expect(page.getByRole("button", { name: "Allow evidence…" })).toBeFocused();
  await page.keyboard.press("Enter");
  await page.getByRole("button", { name: "Allow evidence", exact: true }).click();
  await page.getByRole("button", { name: "Use for the analysis" }).click();
  await expect(
    page.getByRole("heading", { name: "Used for the analysis" }),
  ).toBeVisible();
  await checkPage(page, "provider");

  await page.getByRole("link", { name: "Analysis" }).click();
  await expect(
    page.getByRole("switch", { name: "Analyze investigations with AI" }),
  ).toBeChecked();
  await page.getByRole("switch", { name: "Let the AI ask for more evidence" }).click();
  await expect(page.getByText("Saved.")).toBeVisible();
  await checkPage(page, "analysis");
  await page.getByRole("link", { name: "Integrations" }).click();
  await page.getByRole("link", { name: "Add", exact: true }).click();
  await page.getByLabel("Type").selectOption("loki");
  await page.getByLabel("Name").fill("Demo logs");
  await page.getByLabel("Base URL").fill("http://loki:3100");
  await page.getByRole("button", { name: "Save and test" }).click();
  await expect(page.getByText(/Connection works/)).toBeVisible();
  await page.getByRole("link", { name: "Overview" }).click();
  await expect(page.getByText("Everything is connected.")).toBeVisible();
  await checkPage(page, "overview-ready");

  await page.getByRole("button", { name: "Sign out" }).click();
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await checkPage(page, "login");
  await page.goBack();
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
});

async function openInvestigation(page: Page) {
  await signIn(page, "alice@example.test");
  await page.getByRole("link", { name: /Orders fail with timeouts/ }).click();
  await expect(page.getByRole("heading", { name: "Most likely cause" })).toBeVisible();
}

test("the owner investigates an incident", async ({ page }) => {
  await writeIncident();
  await signIn(page, "alice@example.test");
  await page.getByRole("link", { name: "New investigation" }).click();
  await page.getByLabel("Title", { exact: true }).fill("Orders fail with timeouts");
  await page
    .getByLabel("What is going wrong?")
    .fill(
      "Many orders end with an error page since a few minutes ago. We changed nothing on purpose.",
    );
  await page.getByLabel(/What bad effect/).fill("Customers cannot place orders.");
  await page.getByText("Last 15 minutes").click();
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.getByText("Exact time").click();
  const from = page.getByLabel("From", { exact: true });
  const to = page.getByLabel("To", { exact: true });
  await expect(from).not.toHaveValue("");
  const [left, right] = [await from.boundingBox(), await to.boundingBox()];
  expect([left?.y, left?.height]).toEqual([right?.y, right?.height]);
  await page.screenshot({ path: "test-results/pages/investigation-new-exact.png" });
  await page.getByText("Last 15 minutes").click();
  await checkPage(page, "investigation-new");
  await page.getByRole("button", { name: "Start the investigation" }).click();

  await expect(page.getByText("The AI is working on it")).toBeVisible();
  await expect(page.getByText("Customers cannot place orders.")).toBeVisible();
  await expect(page.getByText("Look closer")).toBeVisible({ timeout: 20_000 });
  await page.screenshot({ path: "test-results/pages/investigation-running.png" });
  await expect(page.getByRole("heading", { name: "Most likely cause" })).toBeVisible({
    timeout: 60_000,
  });
  await expect(page.getByLabel("Selected evidence")).toBeHidden();
  await checkPage(page, "investigation-analysis");
  const sections = page.getByRole("navigation", { name: "Sections of the analysis" });
  await sections.getByRole("link", { name: /^Fixes/ }).click();
  await expect(
    page.getByRole("heading", { name: "Fixes", exact: true }),
  ).toBeInViewport();
  await expect(sections.getByRole("link", { name: /^Fixes/ })).toHaveAttribute(
    "aria-current",
    "location",
  );
  await expect(sections).toBeInViewport();
  await expect(
    sections.getByRole("link", { name: /^What the evidence shows/ }),
  ).toBeInViewport({ ratio: 1 });
  await page.screenshot({ path: "test-results/pages/investigation-fixes.png" });
  await page
    .getByRole("button", { name: /^Show evidence E/ })
    .first()
    .click();
  await expect(page.getByLabel("Selected evidence")).toContainText("Severity");
  await checkPage(page, "investigation-evidence-selected");
  await page.screenshot({
    path: "test-results/pages/investigation-full.png",
    fullPage: true,
  });
  await page.getByRole("button", { name: "Close evidence" }).click();

  const views = page.getByRole("navigation", { name: "Investigation" });
  await views.getByRole("link", { name: /^Evidence/ }).click();
  await expect(page.getByLabel("Search the evidence")).toBeVisible();
  await checkPage(page, "investigation-evidence");
  const row = page.getByRole("main").locator("li button[aria-pressed]").last();
  await row.scrollIntoViewIfNeeded();
  const rowBefore = await row.boundingBox();
  await row.click();
  await expect(page.getByLabel("Selected evidence")).toBeVisible();
  await expect
    .poll(async () => Math.abs(((await row.boundingBox())?.y ?? 0) - (rowBefore?.y ?? 0)))
    .toBeLessThan(3);
  await page.screenshot({ path: "test-results/pages/evidence-selected.png" });
  await page.getByRole("button", { name: "Close evidence" }).click();
  await views.getByRole("link", { name: "Sent to the AI" }).click();
  const question = page.getByRole("listitem").filter({
    has: page.getByRole("heading", { name: "Logs, orders-service" }),
  });
  await expect(question.first()).toContainText(/\d+ items?/);
  await page.getByText("To write the analysis").click();
  await expect(page.getByLabel("Text sent to the AI")).toContainText("orders-service");
  await checkPage(page, "investigation-ai");
});

test("the owner turns the analysis into an approved RCA document", async ({ page }) => {
  await openInvestigation(page);
  const strip = page.getByRole("region", { name: "Timeline of the evidence" });
  await strip.getByRole("button", { includeHidden: true }).nth(3).hover();
  await expect(strip.getByText(/UTC, \d+ lines?$/)).toBeVisible();
  await page.screenshot({ path: "test-results/pages/strip-logs.png" });
  await strip.getByRole("button", { name: /UTC/ }).last().hover();
  await page.screenshot({ path: "test-results/pages/strip-events.png" });
  await strip.getByRole("button", { name: /UTC/ }).first().hover();
  await page.screenshot({ path: "test-results/pages/strip-peaks.png" });
  const views = page.getByRole("navigation", { name: "Investigation" });
  const size = page.viewportSize();
  await page.setViewportSize({ width: 800, height: 900 });
  const sections = page.getByRole("navigation", { name: "Sections of the analysis" });
  await sections.getByRole("link", { name: /^What is missing/ }).click();
  const bar = await sections.boundingBox();
  const title = await page
    .getByRole("heading", { name: "What is missing" })
    .boundingBox();
  expect(title?.y).toBeGreaterThan((bar?.y ?? 0) + (bar?.height ?? 0));
  await page.screenshot({ path: "test-results/pages/investigation-tablet.png" });
  await page.setViewportSize({ width: 360, height: 740 });
  await views.getByRole("link", { name: "Sent to the AI" }).click();
  await expect(views.getByRole("link", { name: "Sent to the AI" })).toBeInViewport({
    ratio: 1,
  });
  await page.setViewportSize(size ?? { width: 1280, height: 800 });
  await views.getByRole("link", { name: "RCA document" }).click();
  await page.getByRole("button", { name: "Create the draft" }).click();
  await expect(page.getByText(/^Customers could not place orders\./)).toBeVisible();
  await expect(page.getByRole("heading", { name: /^Root cause \(likely/ })).toBeVisible();
  await page.getByRole("button", { name: "Edit" }).click();
  await page.getByLabel("Problem statement").fill("Orders failed for four minutes.");
  await checkPage(page, "rca-edit");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByRole("button", { name: "Approve" })).toBeVisible();
  await page.screenshot({ path: "test-results/pages/rca-draft.png" });
  const outline = page.getByRole("navigation", { name: "Sections of the document" });
  const text = page.getByRole("heading", { name: "Problem statement" });
  expect((await outline.boundingBox())?.x).toBeLessThan(
    ((await text.boundingBox())?.x ?? 0) - 150,
  );
  const chip = page
    .getByRole("figure")
    .getByRole("button", { name: /^Show evidence/ })
    .first();
  await chip.scrollIntoViewIfNeeded();
  const before = await chip.boundingBox();
  await chip.click();
  await expect(page.getByLabel("Selected evidence")).toContainText("RCA document");
  await expect(outline.locator("[aria-current]")).toBeInViewport({ ratio: 1 });
  await expect
    .poll(async () => Math.abs(((await chip.boundingBox())?.y ?? 0) - (before?.y ?? 0)))
    .toBeLessThan(3);
  await page.screenshot({ path: "test-results/pages/rca-used-in.png" });
  await page.getByRole("button", { name: "Close evidence" }).click();
  await expect(chip).toBeFocused();
  await expect
    .poll(async () => Math.abs(((await chip.boundingBox())?.y ?? 0) - (before?.y ?? 0)))
    .toBeLessThan(3);
  await outline.getByRole("link", { name: "Root cause analysis" }).click();
  await page.screenshot({ path: "test-results/pages/rca-chain.png" });
  await page.getByRole("button", { name: "List of investigations" }).click();
  await expect(page.getByLabel("Search by title")).toBeHidden();
  await page.evaluate(() => {
    scrollTo(0, 0);
  });
  await expect(outline.getByRole("link", { name: "Problem statement" })).toHaveAttribute(
    "aria-current",
    "location",
  );
  await page.screenshot({ path: "test-results/pages/rca-no-list.png" });
  await page.getByRole("button", { name: "List of investigations" }).click();
  await page.getByRole("button", { name: "Approve" }).click();
  await expect(page.getByText("Approved", { exact: true })).toBeVisible();
  await checkPage(page, "rca");
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Download Markdown" }).click();
  const file = await download;
  expect(file.suggestedFilename()).toBe("rca-orders-fail-with-timeouts.md");
  await file.saveAs("test-results/pages/rca.md");
  const exported = await readFile("test-results/pages/rca.md", "utf8");
  expect(exported).not.toMatch(/\bE\d+\b/);
  expect(exported.split("Assessment of the likely cause")[0]).toMatch(
    /> \*\*Evidence 1: [^]*> \*\*Evidence 2: /,
  );
  await page
    .getByRole("figure")
    .first()
    .evaluate((box) => {
      box.scrollIntoView();
    });
  await page.screenshot({ path: "test-results/pages/rca-evidence.png" });

  await page.getByRole("button", { name: "Edit" }).click();
  for (const name of [
    "Root cause analysis",
    "Systemic impact",
    "Actions",
    "Investigation",
  ]) {
    await page.getByRole("textbox", { name, exact: true }).fill("ї".repeat(10_000));
  }

  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByText("Draft", { exact: true })).toBeVisible();
});

test("the owner analyzes the incident again", async ({ page }) => {
  await openInvestigation(page);
  const views = page.getByRole("navigation", { name: "Investigation" });
  await page.getByRole("button", { name: "Analyze again" }).click();
  await page.getByRole("button", { name: "Analyze", exact: true }).click();
  await expect(page.getByText(/is analyzing again/)).toBeVisible();
  await page.screenshot({ path: "test-results/pages/analyzing-again.png" });
  await expect(page.getByText("The new analysis is ready")).toBeVisible({
    timeout: 20_000,
  });
  await page.screenshot({ path: "test-results/pages/analysis-ready.png" });
  await page.getByRole("link", { name: "Show version 2" }).click();
  await expect(
    page
      .getByRole("region", { name: "Versions" })
      .getByRole("link", { name: "Version 2" }),
  ).toBeVisible();
  await checkPage(page, "investigation-versions");
  await page.setViewportSize({ width: 1280, height: 800 });
  await page.getByRole("button", { name: "Evidence by time" }).click();
  await page.screenshot({ path: "test-results/pages/analysis-outline.png" });
  await page.getByRole("button", { name: "Evidence by time" }).click();
  await views.getByRole("link", { name: /^Evidence/ }).click();
  const repeated = page.getByRole("button", {
    name: /Error log inventory-service.*11 times/,
  });
  await expect(
    page.getByRole("button", { name: /Error log orders-service.*11 times/ }),
  ).toBeVisible();
  await repeated.click();
  await expect(repeated).toHaveAttribute("aria-expanded", "true");
  await checkPage(page, "investigation-evidence-repeats");
  await page.setViewportSize({ width: 1920, height: 1000 });
  await page.screenshot({ path: "test-results/pages/investigation-evidence-wide.png" });
  await page.setViewportSize({ width: 1280, height: 800 });
  const rows = page.getByRole("main").locator("li button[aria-pressed]");
  await rows.last().click();
  await expect(page.getByRole("button", { name: /Close/ })).toBeInViewport({ ratio: 1 });
  await page.keyboard.press("Escape");
  await expect(page.getByRole("button", { name: /Close/ })).toHaveCount(0);
  await page.getByRole("link", { name: "Overview" }).click();
  await expect(page.getByText("Recent investigations")).toBeVisible();
  await checkPage(page, "overview-used");
  await page.getByRole("button", { name: "Use the light theme" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
  await page.reload();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
});

test("a viewer can look but not change anything", async ({ page }) => {
  operator(
    "add-user --email bob@example.test --name Bob --workspace platform-team --role Viewer",
    `${password}\n`,
  );
  await signIn(page, "bob@example.test");
  await page.getByRole("link", { name: "Integrations" }).click();
  await expect(page.getByText("Demo metrics")).toBeVisible();
  await expect(page.getByRole("main").getByRole("button")).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("link")).toHaveCount(0);
  await checkPage(page, "integrations-viewer");
  for (const name of ["People", "Events", "Workspace settings"]) {
    await expect(page.getByRole("link", { name })).toHaveCount(0);
  }

  const answers = await page.evaluate(async () => {
    const list = `/api/v1${location.pathname}`;
    const { items } = (await (await fetch(list)).json()) as { items: { id: string }[] };
    const item = `${list}/${items[0]?.id ?? ""}`;
    const antiforgery = (await (await fetch("/api/v1/auth/antiforgery")).json()) as {
      token: string;
    };
    const headers = { "X-CSRF-TOKEN": antiforgery.token };

    return [
      (await fetch(item)).status,
      (await fetch(item, { method: "DELETE", headers })).status,
    ];
  });
  expect(answers).toEqual([403, 403]);

  await page.getByRole("link", { name: "Investigations" }).click();
  await page.getByRole("link", { name: /Orders fail with timeouts/ }).click();
  await expect(page.getByRole("heading", { name: "Most likely cause" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Analyze again" })).toHaveCount(0);

  await page.getByRole("link", { name: "Your settings" }).click();
  await expect(page.getByLabel("Current password", { exact: true })).toBeVisible();
  await checkPage(page, "user-settings");
});

test("the owner invites a person, who joins with the link", async ({ page }) => {
  await signIn(page, "alice@example.test");
  await page.getByRole("link", { name: "Workspace settings" }).click();
  await page.getByLabel("Name", { exact: true }).fill("Platform and payments");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByText("The new name is saved.")).toBeVisible();
  await expect(page.getByRole("banner")).toContainText("Platform and payments");
  await checkPage(page, "workspace-settings");

  await page.getByRole("link", { name: "People" }).click();
  await page.getByRole("button", { name: "Invite a person" }).click();
  await page.getByLabel("Email").fill("nina@example.test");
  await page.getByRole("button", { name: "Create the link" }).click();
  const link = await page.getByLabel("Invitation link").inputValue();
  await page.screenshot({ path: "test-results/pages/invitation-link.png" });
  await page.getByRole("button", { name: "Close" }).click();
  await expect(page.getByText("nina@example.test")).toBeVisible();
  await checkPage(page, "people");

  await page.setViewportSize({ width: 360, height: 740 });
  await page.getByRole("button", { name: "Open the menu" }).click();
  await expect(page.getByRole("dialog")).toContainText("Workspace settings");
  await page.screenshot({ path: "test-results/pages/phone-menu.png" });
  await page.getByRole("dialog").getByRole("button", { name: "Sign out" }).click();
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();

  await page.goto(link);
  await expect(page.getByRole("heading", { name: /^Join/ })).toBeVisible();
  expect(page.url()).not.toContain("#");
  await checkPage(page, "invite");
  await page.getByLabel("Your name").fill("Nina");
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Create the account and join" }).click();
  await expect(page.getByRole("heading", { name: "Overview" })).toBeVisible();
  await expect(page.getByRole("link", { name: "People" })).toHaveCount(0);
});

test("the owner sees what happened and removes a person", async ({ page }) => {
  await signIn(page, "alice@example.test");
  await page.getByRole("link", { name: "People" }).click();
  await page.getByLabel("Role of Nina").selectOption("Viewer");
  await page.getByRole("button", { name: "Change role" }).click();
  await expect(page.getByLabel("Role of Nina")).toHaveValue("Viewer");
  await page.getByRole("button", { name: "Remove Nina" }).click();
  await page.getByRole("button", { name: "Remove", exact: true }).click();
  await expect(page.getByText("nina@example.test")).toHaveCount(0);

  await page.getByRole("link", { name: "Events", exact: true }).click();
  const events = page.getByRole("list", { name: "Events" });
  await expect(events).toContainText("removed Nina");
  await expect(events).toContainText("changed the role of Nina from Member to Viewer");
  await expect(events).toContainText("joined as Member");
  await checkPage(page, "events");
  await page.setViewportSize({ width: 1728, height: 1000 });
  await page.screenshot({ path: "test-results/pages/events-wide.png" });
  const spill = await page
    .getByRole("navigation", { name: "Primary" })
    .evaluate((menu) => menu.scrollWidth - menu.clientWidth);
  expect(spill).toBe(0);
  await page.getByLabel("About").selectOption("Investigations");
  await expect(events).not.toContainText("Nina");
  await events
    .getByRole("link", { name: /Open Orders fail/ })
    .last()
    .click();
  await expect(page.getByRole("heading", { name: "Most likely cause" })).toBeVisible();
  await page.screenshot({ path: "test-results/pages/investigation-wide.png" });
  await page.setViewportSize({ width: 1360, height: 850 });
  await page.screenshot({ path: "test-results/pages/investigation-1360.png" });
});

// Last, because Alice has two workspaces from here on.
test("a person with two workspaces switches between them", async ({ page }) => {
  operator(
    'create-owner --email olga@example.test --name Olga --workspace "Other team"',
    `${password}\n`,
  );
  operator("add-member --email alice@example.test --workspace other-team --role Viewer");
  await page.goto("/login");
  await page.getByLabel("Email").fill("alice@example.test");
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
  await page
    .getByRole("main")
    .getByRole("link", { name: /Other team/ })
    .click();

  const switchTo = async (from: string, to: string, shot: string) => {
    await page
      .getByRole("button", { name: new RegExp(`^${from} .*switch workspace$`) })
      .click();
    await expect(page.getByRole("menuitem", { name: new RegExp(to) })).toBeInViewport({
      ratio: 1,
    });
    await page.screenshot({ path: `test-results/pages/switcher-${shot}.png` });
    await page.getByRole("menuitem", { name: new RegExp(to) }).click();
    await expect(page.getByRole("menu")).toHaveCount(0);
  };
  await page.setViewportSize({ width: 1280, height: 800 });
  await switchTo("Other team", "Platform and payments", "icons");
  await expect(page.getByRole("banner")).toContainText("Platform and payments");
  await expect(page.getByRole("link", { name: "People" })).toBeVisible();

  await page.setViewportSize({ width: 1440, height: 900 });
  await switchTo("Platform and payments", "Other team", "names");
  await expect(page.getByRole("link", { name: "People" })).toHaveCount(0);
  await checkPage(page, "overview-second");

  await page.setViewportSize({ width: 360, height: 740 });
  await page.getByRole("button", { name: "Open the menu" }).click();
  await switchTo("Other team", "Platform and payments", "phone");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByText("Platform and payments").first()).toBeVisible();
});
