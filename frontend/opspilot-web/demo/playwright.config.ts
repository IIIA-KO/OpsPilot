import { defineConfig } from "@playwright/test";

export default defineConfig({
  testDir: ".",
  outputDir: "../test-results",
  fullyParallel: true,
  workers: 3,
  timeout: 60_000,
  webServer: {
    command: "vite preview --config demo/vite.config.ts --host 127.0.0.1 --port 18092",
    cwd: "..",
    port: 18092,
    reuseExistingServer: false,
  },
});
