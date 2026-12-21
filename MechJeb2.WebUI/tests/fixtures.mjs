// Each test gets its own mock bridge (mock/bridge.mjs) serving ../web, and a page that records its console errors and uncaught
// exceptions: a test that loads the page fails if any were logged, unless it says it expects them (expectErrors).
import { test as base, expect } from "@playwright/test";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createBridge, testWindow, win, ctl } from "./mock/bridge.mjs";

// the page under test: ../web, or another copy of it (WEBUI_WEB=<folder>, an older version to see which tests catch its bugs)
export const WEB = path.resolve(process.env.WEBUI_WEB || path.join(path.dirname(fileURLToPath(import.meta.url)), "../web"));
export { expect, testWindow, win, ctl };

export const test = base.extend({
  // the windows the bridge starts with; a test changes them with test.use({ windows: [...] })
  windows: [[testWindow()], { option: true }],
  prefix: ["", { option: true }],
  bridge: async ({ windows, prefix }, use) => {
    const b = await createBridge({ root: WEB, windows: structuredClone(windows), prefix });
    await use(b);
    await b.close();
  },
  // console errors and uncaught exceptions seen in the page
  pageErrors: async ({ page }, use) => {
    const errors = [];
    // Chromium logs a failed request (a 403, a 503, a dropped connection) as a console error: those are the tests' own doing
    page.on("console", m => { if (m.type() === "error" && !m.text().startsWith("Failed to load resource")) errors.push("console: " + m.text()); });
    page.on("pageerror", e => errors.push("uncaught: " + e.message));
    const box = { errors, expected: false };
    await use(box);
    if (!box.expected) expect(errors, "console errors or uncaught exceptions in the page").toEqual([]);
  },
});

/**
 * Marks the test (or every test of a describe) as a review finding not fixed yet: reported as skipped, and run with
 * WEBUI_RUN_TODO=1 to see whether a fix makes it pass. Take the call out once the fix lands.
 */
export const todo = id => test.fixme(!process.env.WEBUI_RUN_TODO, `${id}: not fixed yet (WEBUI_RUN_TODO=1 runs it)`);

/** Opens the page with the token in the fragment, and waits for its first window. */
export async function open(page, bridge, pageErrors, { token = bridge.token, hash, url = bridge.url } = {}) {
  void pageErrors; // asked for so its checks run
  await page.goto(url + (hash ?? "#token=" + encodeURIComponent(token)));
  await expect(page.locator("#conn")).toHaveText("live");
  await expect(page.locator("section.win").first()).toBeVisible();
}

/** The window's box by title. */
export const windowBox = (page, title) => page.locator("section.win", { has: page.locator(".head .title", { hasText: title }) });

/** The cell holding a control, found by the label the page gives it (aria-label on the control or its field). */
export const control = (page, label) => page.locator(`.cell:has([aria-label="${label}"])`);

/** Marks the window's current box, then waits until the page has replaced it (the window came whole and was built again). */
export async function rebuilt(page, title, change) {
  const box = windowBox(page, title);
  await box.evaluate(e => { e.dataset.testOld = "1"; });
  await change();
  await expect(page.locator("section.win[data-test-old]")).toHaveCount(0);
  await expect(box).toBeVisible();
}

/** The steps /act received since `from` (an index into bridge.acts), without the args' noise. */
export const actsSince = (bridge, from = 0) => bridge.acts.slice(from);
