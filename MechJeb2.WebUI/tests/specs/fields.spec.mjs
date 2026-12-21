// G22: a committed field shows the game's value (clamped) though it keeps the focus; the windows' places are kept by id; the page
// keeps its windows under the header; a failed /icons is tried again. L3 (not fixed yet): a refused pick shows the game's value.
import { test, expect, open, windowBox, todo, win, ctl } from "../fixtures.mjs";

test.describe("G22: a committed field shows what the game made of it", () => {
  test("a text the game cut, while the field keeps the focus", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const name = page.locator('input[aria-label="Name"]');
    await name.click();
    await name.fill("abcdefgh");
    await page.keyboard.press("Enter");
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c2", action: "set", args: ["abcdefgh"] });
    await expect(name).toHaveValue("abcdef");
    await expect(name).toBeFocused();
    // typed in again, the person's text stays until committed
    await page.keyboard.type("Z");
    await bridge.nextPoll(2);
    await expect(name).toHaveValue("abcdefZ");
  });

  test("a number the game clamped, while the field keeps the focus", async ({ page, bridge, pageErrors }) => {
    // no range for the page: only the game clamps
    bridge.change("w1.c7", { range: undefined, clamp: [0, 100] });
    await open(page, bridge, pageErrors);
    const alt = page.locator('input[aria-label="Altitude"]');
    await alt.click();
    await page.keyboard.press("ControlOrMeta+A");
    await page.keyboard.type("150");
    await page.keyboard.press("Enter");
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c7", action: "set", args: ["150"] });
    await expect(alt).toHaveValue("100");
    await expect(alt).toBeFocused();
  });
});

test.describe("G22: the windows' places", () => {
  test("kept by the window's id, never by its ref", async ({ page, bridge, pageErrors }) => {
    await page.addInitScript(() => {
      if (!sessionStorage.getItem("seeded")) {
        sessionStorage.setItem("seeded", "1");
        localStorage.setItem("mechjeb-window-places", JSON.stringify({ w12: [5, 5], w1: [6, 6], TestWin: [140, 90] }));
      }
    });
    await open(page, bridge, pageErrors);
    expect(await windowBox(page, "Test").evaluate(e => [e.offsetLeft, e.offsetTop])).toEqual([140, 90]);
    // a drag is kept under the id
    const head = windowBox(page, "Test").locator(".head");
    const b0 = await head.boundingBox();
    await page.mouse.move(b0.x + 30, b0.y + b0.height / 2);
    await page.mouse.down();
    await page.mouse.move(b0.x + 80, b0.y + 60, { steps: 5 });
    await page.mouse.up();
    const at = await windowBox(page, "Test").evaluate(e => [e.offsetLeft, e.offsetTop]);
    expect(at).toEqual([140 + 50, Math.round(90 + 60 - b0.height / 2)]);
    const kept = await page.evaluate(() => JSON.parse(localStorage.getItem("mechjeb-window-places")));
    expect(Object.keys(kept).sort()).toEqual(["TestWin"]);
    expect(kept.TestWin).toEqual(at);
  });

  test("a window with no id or title is placed, not remembered", async ({ page, bridge, pageErrors }) => {
    bridge.addWindow(win("w5", "", [ctl("w5.a", "readout", "A", "1")], { id: undefined, module: undefined }));
    await open(page, bridge, pageErrors);
    await expect(page.locator("section.win")).toHaveCount(2);
    const kept = await page.evaluate(() => JSON.parse(localStorage.getItem("mechjeb-window-places")));
    expect(Object.keys(kept)).toEqual(["TestWin"]);
  });

  test("the windows stay under the sticky header", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    expect(await page.locator("main").evaluate(e => getComputedStyle(e).isolation)).toBe("isolate");
    // a window pressed many times (its z-index climbs) still draws under the header
    const head = windowBox(page, "Test").locator(".head");
    for (let i = 0; i < 30; i++) await head.dispatchEvent("pointerdown", { button: 0, pointerId: 1 });
    const hb = await page.locator("header").boundingBox();
    // the window where the header is (as when the page is scrolled under the sticky header)
    await windowBox(page, "Test").evaluate((e, h) => { e.style.top = -h + "px"; e.style.left = "0px"; e.style.width = "2000px"; }, hb.height);
    const top = await page.evaluate(([x, y]) => document.elementFromPoint(x, y)?.closest("header, section")?.tagName, [hb.x + hb.width - 5, hb.y + hb.height / 2]);
    expect(top).toBe("HEADER");
  });
});

test.describe("G22: the game's icons", () => {
  test.use({ windows: [win("w1", "Test", [ctl("w1.x", "button", "Close", null, { id: "Close", actions: ["press"] })], { icons: { "w1.x": 0 } })] });

  test("a failed /icons is asked again", async ({ page, bridge, pageErrors }) => {
    bridge.iconsFail = 1;
    await open(page, bridge, pageErrors);
    const icon = page.locator('[aria-label="Close"] .icon[data-icon="0"]');
    await expect(icon).toHaveCount(1);
    await expect.poll(() => bridge.iconRequests).toBeGreaterThanOrEqual(1);
    expect(await icon.evaluate(e => e.style.getPropertyValue("--icon"))).toBe("");
    await expect.poll(() => icon.evaluate(e => e.style.getPropertyValue("--icon")), { timeout: 9000 }).toContain("data:image/png;base64,");
    expect(bridge.iconRequests).toBe(2);
  });
});

// L3 (review-fable-four): a pick the game refuses stays shown while the list's trigger keeps the focus
test.describe("L3: a refused pick", () => {
  test("shows the game's value again, though the trigger keeps the focus", async ({ page, bridge, pageErrors }) => {
    todo("L3");
    bridge.change("w1.c1", { refuse: "Target: no target now" });
    await open(page, bridge, pageErrors);
    const target = page.locator('ui-select[aria-label="Target"]');
    await target.locator("button").click();
    await page.getByRole("option", { name: "Station" }).click();
    await expect(page.locator("#acterr")).toHaveText("Target: no target now");
    await expect(target.locator("button")).toBeFocused();
    await bridge.nextPoll(2);
    await expect(target.locator("ui-select-value")).toHaveText("Kerbal X");
    expect(await target.evaluate(e => e.value)).toBe("0");
  });
});
