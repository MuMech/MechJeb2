// The page loads, connects with the token, draws the window and its controls, and logs no error; the token checks (G21).
import { test, expect, open, windowBox } from "../fixtures.mjs";

test("loads with the token, draws the window, no console error", async ({ page, bridge, pageErrors }) => {
  await open(page, bridge, pageErrors);
  const w = windowBox(page, "Test");
  await expect(w).toHaveCount(1);
  for (const label of ["Target", "Name", "Mode", "Refuse", "Site", "Parts", "Altitude", "Go"])
    await expect(w.locator(`[aria-label="${label}"]`)).toHaveCount(1);
  await expect(page.locator("#login")).toBeHidden();
  // the token leaves the address bar, and the polls go on with it, asking for the changes only
  expect(new URL(page.url()).hash).toBe("");
  await bridge.nextPoll(2);
  expect(bridge.polls.at(-1).since).toBeGreaterThan(0);
});

test("a reload keeps the token for the tab", async ({ page, bridge, pageErrors }) => {
  await open(page, bridge, pageErrors);
  await page.reload();
  await expect(page.locator("#conn")).toHaveText("live");
  await expect(windowBox(page, "Test")).toBeVisible();
});

test("no token: the page asks for one, and connects with it", async ({ page, bridge, pageErrors }) => {
  void pageErrors;
  await page.goto(bridge.url);
  await expect(page.locator("#conn")).toHaveText("no token");
  await expect(page.locator("#login")).toBeVisible();
  expect(bridge.polls.length).toBe(0);
  await page.locator("#token").fill(bridge.token);
  await page.locator("#login button[type=submit]").click();
  await expect(page.locator("#conn")).toHaveText("live");
  await expect(windowBox(page, "Test")).toBeVisible();
});

test.describe("G21: a malformed token is refused without an exception", () => {
  for (const [what, hash] of [
    ["a bad % escape", "#token=%E0%A4%A"],
    ["a non-ASCII character", "#token=" + encodeURIComponent("t\u20acst")],
    ["a space", "#token=a%20b"],
  ]) {
    test(what, async ({ page, bridge, pageErrors }) => {
      void pageErrors; // no uncaught exception
      await page.goto(bridge.url + hash);
      await expect(page.locator("#conn")).toHaveText("the token in the address is malformed");
      await expect(page.locator("#login")).toBeVisible();
      expect(new URL(page.url()).hash).toBe("");
      expect(bridge.polls.length).toBe(0);
    });
  }

  test("typed in the form", async ({ page, bridge, pageErrors }) => {
    void pageErrors;
    await page.goto(bridge.url);
    await page.locator("#token").fill("t\u20acst");
    await page.locator("#login button[type=submit]").click();
    await expect(page.locator("#conn")).toHaveText("the token is malformed");
    expect(bridge.polls.length).toBe(0);
  });
});

test("a refused token stops the polls and asks again", async ({ page, bridge, pageErrors }) => {
  void pageErrors;
  await page.goto(bridge.url + "#token=wrong");
  await expect(page.locator("#conn")).toHaveText("the token was refused");
  await expect(page.locator("#login")).toBeVisible();
  const n = bridge.polls.length;
  await page.waitForTimeout(1500);
  expect(bridge.polls.length).toBe(n);
  expect(await page.evaluate(() => sessionStorage.getItem("mechjeb-token"))).toBeNull();
});

test("a new token in the fragment of the open page is taken", async ({ page, bridge, pageErrors }) => {
  void pageErrors;
  await page.goto(bridge.url + "#token=wrong");
  await expect(page.locator("#conn")).toHaveText("the token was refused");
  await page.evaluate(t => { location.hash = "token=" + t; }, bridge.token);
  await expect(page.locator("#conn")).toHaveText("live");
  await expect(windowBox(page, "Test")).toBeVisible();
});
