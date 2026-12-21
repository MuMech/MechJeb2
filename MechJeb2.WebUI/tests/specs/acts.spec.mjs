// What a person does becomes the bridge's act: a refusal shows (G7), a pick goes by index (G10), and the kinds drawn with their own
// controls (G11: an arrow selector, a multi-select, a grid).
import { test, expect, open, windowBox, win, ctl } from "../fixtures.mjs";

const lastAct = bridge => bridge.acts.at(-1);

test.describe("G7: a refused act is shown", () => {
  test("beside the status line, past the next polls, until an accepted act", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const err = page.locator("#acterr");
    await expect(err).toBeHidden();
    await page.locator('[aria-label="Refuse"] button').click();
    await expect(err).toBeVisible();
    await expect(err).toHaveText("Refuse: the game refuses this on purpose");
    await bridge.nextPoll(3);
    await expect(page.locator("#conn")).toHaveText("live");
    await expect(err).toBeVisible();
    await page.locator('[aria-label="Go"] button').click();
    await expect(err).toBeHidden();
  });

  test("for a few seconds", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.locator('[aria-label="Refuse"] button').click();
    await expect(page.locator("#acterr")).toBeVisible();
    await expect(page.locator("#acterr")).toBeHidden({ timeout: 9000 });
  });

  test("an act that doesn't reach the game", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.route("**/act", r => r.abort());
    await page.locator('[aria-label="Go"] button').click();
    await expect(page.locator("#acterr")).toHaveText("the act did not reach the game");
  });
});

test.describe("G10: a pick is sent by its index", () => {
  test("two items of one name stay apart", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const target = page.locator('[aria-label="Target"]');
    await target.locator("button").click();
    await page.getByRole("option").nth(1).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.c1", action: "select", args: ["#1"] });
    // the second "Kerbal X" stays the one shown, through the polls and once the focus leaves
    await page.locator("header").click();
    await bridge.nextPoll(3);
    expect(await target.evaluate(e => e.value)).toBe("1");
    await expect(target.locator('[role="option"][aria-selected="true"]')).toHaveAttribute("value", "1");
  });

  test("an item named like an index is still that item", async ({ page, bridge, pageErrors }) => {
    bridge.change("w1.c5", { items: ["#1", "KSC"], value: "KSC" });
    await open(page, bridge, pageErrors);
    await page.locator('[aria-label="Site"] button').click();
    await page.getByRole("option", { name: "#1" }).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.c5", action: "select", args: ["#0"] });
    await expect.poll(() => bridge.control("w1.c5").value).toBe("#1");
  });
});

test.describe("G11: the kinds with their own controls", () => {
  test.use({
    windows: [win("w2", "Kinds", [
      ctl("w2.cy", "cycle", "Mode", "Prograde", { actions: ["next", "previous"], cycle: ["Prograde", "Retrograde", "Normal"] }),
      ctl("w2.tg", "toggles", "Parts", "A, C", { items: ["A", "B", "C"], actions: ["select"] }),
      ctl("w2.gi", "grid", "Grid", "Two", { items: ["One", "Two", "Two"], actions: ["select"] }),
      ctl("w2.gn", "grid", "Bare grid", "3", { actions: ["select"] }),
      ctl("w2.ch", "choice", "Choice", "B", { items: ["A", "B", "B"], actions: ["select"] }),
    ])],
  });

  test("a cycle is drawn as previous and next", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const mode = page.locator('[aria-label="Mode"]');
    await expect(mode.locator(".cycle-val")).toHaveText("Prograde");
    await mode.getByRole("button", { name: "Next" }).click();
    await expect.poll(() => lastAct(bridge)).toMatchObject({ ref: "w2.cy", action: "next" });
    await expect(mode.locator(".cycle-val")).toHaveText("Retrograde");
    await mode.getByRole("button", { name: "Previous" }).click();
    await expect.poll(() => lastAct(bridge)).toMatchObject({ ref: "w2.cy", action: "previous" });
    await expect(mode.locator(".cycle-val")).toHaveText("Prograde");
  });

  test("a multi-select is a toggle per item", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const parts = page.locator('[aria-label="Parts"]');
    const pressed = () => parts.locator("button").evaluateAll(bs => bs.map(b => b.getAttribute("aria-pressed")));
    await expect.poll(pressed).toEqual(["true", "false", "true"]);
    await parts.getByRole("button", { name: "B" }).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w2.tg", action: "select", args: ["#1"] });
    await expect.poll(pressed).toEqual(["true", "true", "true"]);
    await parts.getByRole("button", { name: "A" }).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w2.tg", action: "select", args: ["#0"] });
    await expect.poll(pressed).toEqual(["false", "true", "true"]);
  });

  test("a grid with items is a segmented control, by index", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const grid = page.locator('ui-segmented-control[aria-label="Grid"]');
    await expect(grid.locator("ui-segmented-control-item")).toHaveText(["One", "Two", "Two"]);
    await grid.locator("ui-segmented-control-item").nth(2).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w2.gi", action: "select", args: ["#2"] });
    await bridge.nextPoll(2);
    expect(await grid.evaluate(e => e.value)).toBe("2");
  });

  test("a grid with no items shows its value", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await expect(page.locator('.ctl.val[aria-label="Bare grid"]')).toHaveText("3");
  });

  test("a choice goes by index", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const choice = page.locator('ui-segmented-control[aria-label="Choice"]');
    expect(await choice.evaluate(e => e.value)).toBe("1");
    await choice.locator("ui-segmented-control-item").nth(2).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w2.ch", action: "select", args: ["#2"] });
    await bridge.nextPoll(2);
    expect(await choice.evaluate(e => e.value)).toBe("2");
  });
});

test("each kind sends its act", async ({ page, bridge, pageErrors }) => {
  bridge.addWindow(win("w3", "More", [
    ctl("w3.sw", "switch", "Switch", "false", { actions: ["set"] }),
    ctl("w3.cb", "checkbox", "Check", "true", { actions: ["set"] }),
    ctl("w3.ch", "chip", "Chip", "false", { actions: ["set"] }),
    ctl("w3.ds", "disclosure", "Fold", "closed", { actions: ["toggle"] }),
  ]));
  await open(page, bridge, pageErrors);
  const w = windowBox(page, "More");
  await w.locator('[aria-label="Switch"]').click();
  await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w3.sw", action: "set", args: ["true"] });
  await w.locator('[aria-label="Check"]').click();
  await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w3.cb", action: "set", args: ["false"] });
  await w.locator('[aria-label="Chip"] button').click();
  await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w3.ch", action: "set", args: ["true"] });
  await w.locator('[aria-label="Fold"] button').click();
  await expect.poll(() => lastAct(bridge)).toMatchObject({ ref: "w3.ds", action: "toggle" });
  await expect(w.locator('[aria-label="Fold"] button')).toHaveText("▾ Fold");
});
