import { readdirSync } from "node:fs";
import { AxeBuilder } from "@axe-core/playwright";
import { expect, test } from "@playwright/test";

const pages = readdirSync("dist", { recursive: true, encoding: "utf8" })
  // The demo has its own tests in opspilot-web.
  .filter((file) => file.endsWith("index.html") && !file.startsWith("demo/"))
  .map((file) => `./${file.slice(0, -"index.html".length)}`)
  .sort();

const devices = { phone: [360, 740], desktop: [1280, 800] } as const;

test("the site has the landing page and all documentation pages", () => {
  expect(pages).toContain("./");
  expect(pages.filter((path) => path.startsWith("./docs/"))).toHaveLength(16);
});

test("every internal link and anchor leads somewhere", async ({ page, request }) => {
  const targets = new Map<string, string>();
  const ids = new Map<string, Set<string>>();

  for (const path of pages) {
    await page.goto(path);
    const found = await page.evaluate(() => ({
      ids: [...document.querySelectorAll("[id]")].map(({ id }) => id),
      links: [...document.querySelectorAll("a")].map((link) => ({
        written: link.getAttribute("href"),
        full: link.href,
      })),
    }));
    ids.set(new URL(page.url()).pathname, new Set(found.ids));

    for (const { written, full } of found.links) {
      expect(written, `a link without an address on ${path}`).toBeTruthy();
      if (new URL(full).origin === new URL(page.url()).origin) {
        targets.set(full, path);
      }
    }
  }

  expect(targets.size).toBeGreaterThan(pages.length);
  for (const [target, from] of targets) {
    const { pathname, hash } = new URL(target);
    const answer = await request.get(pathname, { maxRedirects: 0 });
    expect.soft(answer.status(), `${target}, linked on ${from}`).toBe(200);
    if (hash !== "") {
      const known = ids.get(pathname)?.has(decodeURIComponent(hash.slice(1)));
      expect.soft(known, `${target}, linked on ${from}`).toBe(true);
    }
  }
});

for (const path of pages) {
  test(`${path} is accessible, fits and loads nothing from elsewhere`, async ({
    page,
  }) => {
    const foreign: string[] = [];
    page.on("request", (request) => {
      if (!/^(http:\/\/127\.0\.0\.1:18090\/|data:|blob:)/.test(request.url())) {
        foreign.push(request.url());
      }
    });
    page.on("pageerror", (error) => {
      expect.soft(error.message, "error in the page").toBe("");
    });

    for (const colorScheme of ["light", "dark"] as const) {
      for (const [device, [width, height]] of Object.entries(devices)) {
        await page.emulateMedia({ colorScheme, reducedMotion: "reduce" });
        await page.setViewportSize({ width, height });
        await page.goto(path);
        await expect(page.locator("html")).toHaveAttribute("data-theme", colorScheme);

        const axe = new AxeBuilder({ page });
        if (path !== "./") {
          // Only the search button of Starlight itself breaks this rule.
          axe.disableRules("label-content-name-mismatch");
        }
        const { violations } = await axe.analyze();
        const summary = violations.map(({ id, nodes }) => [id, nodes.map((x) => x.html)]);
        expect.soft(summary, `${colorScheme}, ${device}`).toEqual([]);

        const overflow = await page.evaluate(
          () =>
            document.documentElement.scrollWidth - document.documentElement.clientWidth,
        );
        expect.soft(overflow, `wider than a ${device}`).toBeLessThanOrEqual(0);

        const name =
          path === "./" ? "landing" : path.slice(2).split("/").filter(Boolean).join("-");
        await page.screenshot({
          path: `test-results/pages/${name}-${colorScheme}-${device}.png`,
          fullPage: true,
        });
      }
    }

    expect(foreign).toEqual([]);
  });
}

test("a visitor finds a page with the search and the keyboard only", async ({ page }) => {
  await page.goto("./docs/");
  // The search adds its text box after the page has loaded, and only a box that is there gets the focus.
  await expect(page.locator("site-search input")).toBeAttached();
  await page.getByRole("button", { name: /Search/ }).focus();
  await page.keyboard.press("Enter");
  await page.keyboard.type("private address");
  const hit = page
    .getByRole("dialog")
    .getByRole("link", { name: /Allow a private address/ });
  await expect(hit.first()).toBeVisible();
  for (let i = 0; i < 20; i += 1) {
    await page.keyboard.press("Tab");
    if (await hit.first().evaluate((link) => link === document.activeElement)) {
      break;
    }
  }
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/\/docs\/data-sources\//);
});

test("a visitor opens the menu on a phone with the keyboard", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 740 });
  await page.goto("./docs/");
  await page.getByRole("button", { name: "Menu" }).focus();
  await page.keyboard.press("Enter");
  const link = page.getByRole("navigation", { name: "Main" }).getByRole("link", {
    name: "Install OpsPilot",
  });
  await expect(link).toBeVisible();
  await link.focus();
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/\/docs\/install\//);
});

test("the first key press on the landing page offers to skip the menu", async ({
  page,
}) => {
  await page.goto("./");
  await page.keyboard.press("Tab");
  await expect(page.getByRole("link", { name: "Skip to content" })).toBeFocused();
  await expect(page.getByRole("link", { name: "Skip to content" })).toBeInViewport();
});

test("the chosen theme stays on every page", async ({ page }) => {
  await page.emulateMedia({ colorScheme: "light" });
  await page.goto("./");
  await page.getByRole("button", { name: "Dark theme" }).click();
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  await page.goto("./docs/");
  await expect(page.locator("html")).toHaveAttribute("data-theme", "dark");
  await page.goto("./");
  await expect(page.getByRole("button", { name: "Dark theme" })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
});

test("links to the source code appear only when its address is set", async ({ page }) => {
  const source = process.env["SOURCE_URL"];
  await page.goto("./");
  const menu = page.getByRole("navigation", { name: "Footer" });

  if (source) {
    await expect(menu.getByRole("link", { name: "Source code" })).toHaveAttribute(
      "href",
      source,
    );
  } else {
    await expect(page.getByRole("link", { name: "Source code" })).toHaveCount(0);
  }

  await page.goto("./docs/install/");
  await expect(page.getByText("git clone")).toHaveCount(source ? 1 : 0);
});

test("a visitor tries OpsPilot in the browser and returns to the website", async ({
  page,
}) => {
  const calls: string[] = [];
  page.on("request", (request) => {
    if (request.url().includes("/api/")) {
      calls.push(request.url());
    }
  });
  await page.goto("./");
  await page.getByRole("link", { name: "Try the demo" }).click();
  await page
    .getByRole("link", { name: "Open the investigation of Late confirmations" })
    .click();
  await page.getByRole("link", { name: /^Evidence \(/ }).click();
  await expect(
    page.getByText(/Confirmation queue is falling behind/).first(),
  ).toBeVisible();
  // The preview server does not add the slash that a static host adds.
  await page.goto(`${page.url()}/`);
  await expect(
    page.getByText(/Confirmation queue is falling behind/).first(),
  ).toBeVisible();
  await page.getByRole("link", { name: "Home", exact: true }).click();
  await expect(page.getByRole("link", { name: "Try the demo" })).toBeVisible();
  expect(calls).toEqual([]);
});

test("each step shows its own whole picture in the same place", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto("./");
  const steps = page.locator(".step");
  const places: { x: number; y: number; width: number; height: number }[] = [];
  for (let i = 0; i < 3; i += 1) {
    await steps
      .nth(i)
      .locator(".words")
      .evaluate((words) => {
        words.scrollIntoView({ block: "center", behavior: "instant" });
      });
    await expect(page.locator(".step.on")).toHaveCount(1);
    await expect(steps.nth(i)).toHaveClass(/\bon\b/);
    const image = steps.nth(i).getByRole("img");
    await expect(image).toBeInViewport({ ratio: 1 });
    const { shown, file, ...place } = await image.evaluate((element) => {
      const picture = element as HTMLImageElement;
      const { x, y, width, height } = picture.getBoundingClientRect();
      const border = 2;
      return {
        shown: (width - border) / (height - border),
        file:
          Number(picture.getAttribute("width")) / Number(picture.getAttribute("height")),
        x,
        y,
        width,
        height,
      };
    });
    expect(shown).toBeCloseTo(file, 1);
    places.push(place);
  }
  for (const place of places) {
    expect(Math.abs(place.y - (places[0]?.y ?? 0))).toBeLessThan(1);
    expect({ ...place, y: 0 }).toEqual({ ...places[0], y: 0 });
  }
});

test("without JavaScript every step still shows its picture", async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();
  await page.goto("./");
  for (const step of await page.locator(".step").all()) {
    await step.scrollIntoViewIfNeeded();
    await expect(step.locator(".picture")).toHaveCSS("opacity", "1");
  }
  await context.close();
});

for (const [device, [width, height]] of Object.entries(devices)) {
  test(`the header is the same on every part of the website on a ${device}`, async ({
    page,
  }) => {
    await page.setViewportSize({ width, height });
    const seen: unknown[] = [];
    for (const [path, name] of [
      ["./", "Home"],
      ["./docs/", "Docs"],
      ["./demo/", "Demo"],
    ] as const) {
      await page.goto(path);
      await page.evaluate(() => document.fonts.ready);
      const menu = page.getByRole("navigation", { name: "Website" });
      await expect(menu.locator("[aria-current=page]")).toHaveText(name);
      seen.push(
        await page.locator(".site-header").evaluate((header) =>
          [
            header,
            ...header.querySelectorAll(
              ".site-brand, .site-beta, nav a, .site-install, .site-theme",
            ),
          ].map((element) => {
            const { x, y, width, height } = element.getBoundingClientRect();
            const { backgroundColor } = getComputedStyle(element);
            return { x, y, width, height, backgroundColor };
          }),
        ),
      );
    }
    expect(seen[1]).toEqual(seen[0]);
    expect(seen[2]).toEqual(seen[0]);
  });
}

test("the header fits on a very narrow phone and says that OpsPilot is in beta", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 640 });
  for (const path of ["./", "./docs/", "./demo/"]) {
    await page.goto(path);
    await page.evaluate(() => document.fonts.ready);
    const theme = await page.getByRole("button", { name: "Dark theme" }).boundingBox();
    expect((theme?.x ?? 320) + (theme?.width ?? 0)).toBeLessThanOrEqual(320);
    await page.getByRole("link", { name: "Beta", exact: true }).click();
    await expect(
      page.getByRole("heading", { name: "OpsPilot is in beta" }),
    ).toBeInViewport();
  }
});

test("the search field of the other pages opens the search of the documentation", async ({
  page,
}) => {
  for (const path of ["./", "./demo/"]) {
    await page.goto(path);
    await page.getByRole("link", { name: "Search" }).click();
    await expect(page.getByRole("dialog").getByRole("textbox")).toBeFocused();
    await expect(page).toHaveURL(/\/docs\/$/);
  }
});

test("website, documentation and demo lead to each other and keep the theme", async ({
  page,
}) => {
  await page.emulateMedia({ colorScheme: "light" });
  const theme = (value: string) =>
    expect(page.locator("html")).toHaveAttribute("data-theme", value);
  const menu = page.getByRole("navigation", { name: "Website" });
  await page.goto("./");
  await page.getByRole("button", { name: "Dark theme" }).click();
  await page.getByRole("link", { name: /Creeping slowness/ }).click();
  await expect(page.getByText(/This is a recording/)).toBeVisible();
  await expect(page.getByText("Demo: made-up data")).toBeVisible();
  await theme("dark");
  await menu.getByRole("link", { name: "Docs" }).click();
  await expect(page).toHaveURL(/\/docs\/$/);
  await theme("dark");
  await menu.getByRole("link", { name: "Demo" }).click();
  await page.getByRole("button", { name: "Dark theme" }).click();
  await theme("light");
  await page.getByRole("link", { name: "Install", exact: true }).click();
  await expect(page).toHaveURL(/\/docs\/install\/$/);
  await theme("light");
  await menu.getByRole("link", { name: "Home" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(/Know why it broke/);
  await theme("light");
});
