// The polls (G19): slow in a hidden tab, longer and longer waits while the game doesn't answer; a fault in the page's own drawing
// is "page error", logged once, and the polls go on (G20).
import { test, expect, open } from "../fixtures.mjs";

const gaps = polls => polls.slice(1).map((p, i) => p.at - polls[i].at);

// a hidden tab, as the browser tells the page (a headless browser's tab is never hidden by itself)
const setHidden = (page, hidden) => page.evaluate(h => {
  Object.defineProperty(document, "hidden", { configurable: true, get: () => h });
  Object.defineProperty(document, "visibilityState", { configurable: true, get: () => (h ? "hidden" : "visible") });
  document.dispatchEvent(new Event("visibilitychange"));
}, hidden);

test.describe("G19: the polls", () => {
  test("twice a second while the tab is seen", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const from = bridge.polls.length;
    await page.waitForTimeout(2600);
    const n = bridge.polls.length - from;
    expect(n).toBeGreaterThanOrEqual(4);
    expect(n).toBeLessThanOrEqual(7);
  });

  test("every 5 s in a hidden tab, and at once when it shows again", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await setHidden(page, true);
    // the poll already planned goes, then the hidden waits
    await page.waitForTimeout(800);
    const from = bridge.polls.length;
    await page.waitForTimeout(10600);
    const hidden = bridge.polls.slice(from - 1);
    expect(hidden.length - 1).toBeGreaterThanOrEqual(1);
    expect(hidden.length - 1).toBeLessThanOrEqual(2);
    for (const g of gaps(hidden)) expect(g).toBeGreaterThan(4500);
    const shown = Date.now();
    await setHidden(page, false);
    await bridge.nextPoll(1, 1000);
    // (the hidden wait would have been up to 5 s)
    expect(bridge.polls.at(-1).at - shown).toBeLessThan(1000);
    await bridge.nextPoll(2, 2000);
  });

  test("longer waits while the game is loading a scene, then live again", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.down = true;
    await expect(page.locator("#conn")).toHaveText("the game is loading a scene");
    const from = bridge.polls.length - 1;
    await page.waitForTimeout(7600);
    const g = gaps(bridge.polls.slice(from));
    // 1 s, 2 s, 4 s: each wait longer than the last
    expect(g.length).toBeGreaterThanOrEqual(2);
    expect(g.length).toBeLessThanOrEqual(4);
    for (let i = 1; i < g.length; i++) expect(g[i]).toBeGreaterThan(g[i - 1] * 1.5);
    bridge.down = false;
    await expect(page.locator("#conn")).toHaveText("live", { timeout: 7000 });
    // and back to twice a second
    const back = bridge.polls.length;
    await page.waitForTimeout(1600);
    expect(bridge.polls.length - back).toBeGreaterThanOrEqual(2);
  });

  test("no game: asks again from a whole snapshot, with waits up to 5 s", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.down = "network";
    await expect(page.locator("#conn")).toHaveText("no game");
    await bridge.nextPoll(1);
    expect(bridge.polls.at(-1).since).toBe(0);
    bridge.down = false;
    await expect(page.locator("#conn")).toHaveText("live", { timeout: 7000 });
    await expect(page.locator("section.win")).toHaveCount(1);
  });

  test("a new session (the game launched again) loads the page again", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.evaluate(() => { window.testMark = 1; });
    // asked while the page loads again, evaluate would throw: wait for the load first
    const loaded = page.waitForEvent("load");
    bridge.session = "another launch";
    await loaded;
    expect(await page.evaluate(() => window.testMark)).toBeUndefined();
    await expect(page.locator("#conn")).toHaveText("live");
  });
});

test.describe("G20: a fault in the page's drawing", () => {
  test("is a page error, logged once, and the polls go on", async ({ page, bridge, pageErrors }) => {
    pageErrors.expected = true;
    await open(page, bridge, pageErrors);
    // a layout the page can't draw (a table whose rows aren't a list)
    bridge.window("w1").layout = [{ table: "not rows" }];
    bridge.rebuild("w1");
    await expect(page.locator("#conn")).toHaveText(/^page error: /);
    const from = bridge.polls.length;
    await bridge.nextPoll(4);
    // still asking for the changes only, twice a second
    for (const p of bridge.polls.slice(from)) expect(p.since).toBeGreaterThan(0);
    for (const g of gaps(bridge.polls.slice(from))) expect(g).toBeLessThan(1000);
    await expect(page.locator("#conn")).toHaveText(/^page error: /);
    const logged = pageErrors.errors.filter(e => e.includes("drawing the snapshot failed"));
    expect(logged).toHaveLength(1);
    expect(pageErrors.errors.filter(e => e.startsWith("uncaught"))).toEqual([]);
    // the game sends a layout it can draw: live again
    bridge.window("w1").layout = undefined;
    bridge.rebuild("w1");
    await expect(page.locator("#conn")).toHaveText("live");
    await expect(page.locator('[aria-label="Go"]')).toBeVisible();
  });
});
