import { defineConfig } from "@playwright/test";

if (process.env.E2E_COMPOSE === undefined) {
  throw new Error("Start the browser tests with e2e/run.sh.");
}

export default defineConfig({
  testDir: "e2e",
  outputDir: "test-results",
  workers: 1,
  timeout: 60_000,
  webServer: {
    command: "node e2e/fakeAI.ts",
    port: 18099,
    reuseExistingServer: false,
  },
});
