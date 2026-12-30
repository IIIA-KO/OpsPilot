import { execFileSync } from "node:child_process";
import { AxeBuilder } from "@axe-core/playwright";
import { test as base, expect, type Page } from "@playwright/test";

// Headless Chrome 159 on macOS closes itself after 30 seconds, so every test starts its own.
export const testAt = (baseURL: string) =>
  base.extend({
    page: async ({ playwright }, run) => {
      const browser = await playwright.chromium.launch({ channel: "chrome" });
      const context = await browser.newContext({ baseURL });
      const page = await context.newPage();
      page.setDefaultTimeout(10_000);
      page.on("pageerror", (error) => {
        expect.soft(error.message, "error in the page").toBe("");
      });
      page.on("console", (message) => {
        if (message.text().includes("Content Security Policy")) {
          expect.soft(message.text(), "blocked by the security policy").toBe("");
        }
      });
      await run(page);
      await browser.close();
    },
  });

export function operator(command: string, input = "", service = "migrate"): string {
  return execFileSync(
    "bash",
    ["-c", `${process.env.E2E_COMPOSE ?? ""} run --rm -T ${service} ${command}`],
    { input, encoding: "utf8", stdio: "pipe" },
  );
}

export async function checkPage(page: Page, name: string) {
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
