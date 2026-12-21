// The page's tests: Chromium against the mock bridge, which each test starts in-process (fixtures.mjs), so no web server here.
import { defineConfig, devices } from "@playwright/test";

export default defineConfig({
  testDir: "./specs",
  // the page polls every 500 ms: a test waits a few polls at most, the hidden-tab and backoff ones about 10 s
  timeout: 30000,
  expect: { timeout: 5000 },
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: process.env.CI ? [["list"], ["github"]] : "list",
  use: {
    ...devices["Desktop Chrome"],
    trace: "retain-on-failure",
  },
  projects: [{ name: "chromium", use: { browserName: "chromium" } }],
});
