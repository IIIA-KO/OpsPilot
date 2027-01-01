import { defineConfig } from "@playwright/test";
import { base } from "./src/settings";

export default defineConfig({
  testDir: "e2e",
  outputDir: "test-results",
  fullyParallel: true,
  workers: 4,
  use: { baseURL: `http://127.0.0.1:18090${base}`, channel: "chrome" },
  webServer: {
    command: "pnpm preview --ignore-lock --host 127.0.0.1 --port 18090",
    port: 18090,
    reuseExistingServer: false,
  },
});
