// A window is in one place at a time: the page draws the windows shown in it only (pageOnly), and its menu moves one here.
import { test, expect, open, windowBox, win, ctl } from "../fixtures.mjs";

// Alpha is in the page, Bravo on the game's screen
const alpha = win("w1", "Alpha", [ctl("w1.b0", "button", "W", null, { actions: ["press"] }), ctl("w1.r0", "readout", "Mass", "12 t")],
  { styles: { "w1.b0": "title-box" }, layout: [{ bar: ["w1.b0"] }, { row: [{ text: "Mass" }, "w1.r0"] }] });
const bravo = win("w2", "Bravo", [ctl("w2.r0", "readout", "Speed", "10 m/s")], { pageOnly: false });
const menu = () => ({
  version: 1, groups: ["Test"], windows: [
    { id: "AlphaWin", name: "Alpha", group: 0, open: true, webOnly: true },
    { id: "BravoWin", name: "Bravo", group: 0, open: true, webOnly: false },
    { id: "ClosedWin", name: "Closed", group: 0, open: false, webOnly: false },
    { id: "HudWin", name: "Hud", group: 0, open: true, webOnly: false, gameOnly: true },
  ],
});

test.describe("one place at a time", () => {
  test.use({ windows: [[alpha, bravo], { option: true }] });

  test("a window on the game's screen isn't drawn", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await bridge.nextPoll(2);
    await expect(windowBox(page, "Alpha")).toBeVisible();
    await expect(windowBox(page, "Bravo")).toHaveCount(0);
    await expect(page.locator("#empty")).toBeHidden();
  });

  test("a window sent here is drawn with its values of now, and one sent to the game goes", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    // a change while it is in the game, which the page doesn't draw but must know
    bridge.change("w2.r0", { value: "20 m/s" });
    await bridge.nextPoll(2);
    const at = () => windowBox(page, "Alpha").evaluate(e => [e.offsetLeft, e.offsetTop]);
    const place = await at();
    bridge.window("w2").pageOnly = true;
    bridge.window("w1").pageOnly = false;
    await expect(windowBox(page, "Bravo").locator('.val[aria-label="Speed"]')).toHaveText("20 m/s");
    await expect(windowBox(page, "Alpha")).toHaveCount(0);
    // and back, at the place it had
    bridge.window("w1").pageOnly = true;
    await expect(windowBox(page, "Alpha").locator('.val[aria-label="Mass"]')).toHaveText("12 t");
    expect(await at()).toEqual(place);
  });

  test("with no window here, the page says where to get one", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.window("w1").pageOnly = false;
    await expect(page.locator("section.win")).toHaveCount(0);
    await expect(page.locator("#empty")).toBeVisible();
  });

  test("the menu's Show here moves a window from the game to the page", async ({ page, bridge, pageErrors }) => {
    bridge.menu = menu();
    await open(page, bridge, pageErrors);
    await page.locator("#winmenu").click();
    const line = name => page.locator(".menu-line", { hasText: name });
    const button = line("Bravo").getByRole("button", { name: "Show here" });
    await expect(button).toBeVisible();
    // not for one here already, a closed one, or one the page can't show
    for (const name of ["Alpha", "Closed", "Hud"]) await expect(line(name).getByRole("button")).toHaveCount(0);
    await button.click();
    await expect(windowBox(page, "Bravo")).toBeVisible();
    await expect(button).toBeHidden();
    await expect(line("Bravo").getByRole("checkbox")).toBeChecked();
    expect(bridge.moves).toEqual([{ id: "BravoWin", on: true }]);
  });

  test("the place button is a wide box in the title row", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const b = windowBox(page, "Alpha").locator(".head button", { hasText: "W" });
    const r = await b.boundingBox();
    expect(r.width / r.height).toBeCloseTo(16 / 9, 1);
    await b.click();
    await expect.poll(() => bridge.acts.at(-1)).toMatchObject({ ref: "w1.b0", action: "press" });
  });
});
