// A window that comes whole is built again: what the person was doing stays (G8); a control whose items change is drawn again (G9).
// Also M1, N1, N2, L2 and L4 of review-fable-four, and P2-1 and P2-2 of its second pass.
import { test, expect, open, windowBox, rebuilt, win, ctl } from "../fixtures.mjs";

const rowAppears = (bridge, n = 1) => () => bridge.addControl("w1", ctl("w1.r" + n, "readout", "Speed " + n, "12 m/s"), 0);

test.describe("G8: a window built again keeps what the person was doing", () => {
  test("the focused field, its typed text and its selection", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const name = page.locator('input[aria-label="Name"]');
    await name.click();
    await page.keyboard.press("End");
    await page.keyboard.type("xy");
    await name.evaluate(e => e.setSelectionRange(1, 3));
    await rebuilt(page, "Test", rowAppears(bridge));
    await expect(page.locator(".ctl.val", { hasText: "12 m/s" })).toBeVisible();
    await expect(name).toBeFocused();
    await expect(name).toHaveValue("abcxy");
    expect(await name.evaluate(e => [e.selectionStart, e.selectionEnd])).toEqual([1, 3]);
    // the typed text stays through the next polls
    await bridge.nextPoll(2);
    await expect(name).toHaveValue("abcxy");
  });

  // N2 (found by these tests): the digits are put back in the new field's input, but ui-number-input keeps its own value (the
  // game's) and writes it over them at the next update (its disabled is set at every poll): the field shows the old number
  test("the focused number field and its typed digits", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const alt = page.locator('input[aria-label="Altitude"]');
    // (End is the spin button's maximum: select the digits and type over them)
    await alt.click();
    await page.keyboard.press("ControlOrMeta+A");
    await page.keyboard.type("57");
    await rebuilt(page, "Test", rowAppears(bridge));
    await expect(alt).toBeFocused();
    await expect(alt).toHaveValue("57");
    await bridge.nextPoll(2);
    await expect(alt).toHaveValue("57");
  });

  test("the focused button", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.locator('[aria-label="Go"] button').focus();
    await rebuilt(page, "Test", rowAppears(bridge));
    await expect(page.locator('[aria-label="Go"] button')).toBeFocused();
  });

  test("an open list", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const site = page.locator('ui-select[aria-label="Site"]');
    await site.locator("button").click();
    await expect(page.getByRole("listbox")).toBeVisible();
    await rebuilt(page, "Test", rowAppears(bridge));
    await expect(page.getByRole("listbox")).toBeVisible();
    expect(await site.evaluate(e => e.open)).toBe(true);
    // and a pick in it still works
    await page.getByRole("option", { name: "Island" }).click();
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c5", action: "select", args: ["#1"] });
  });

  test("its place on the page", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const box = windowBox(page, "Test");
    await box.evaluate(e => { e.style.left = "300px"; e.style.top = "200px"; });
    await rebuilt(page, "Test", rowAppears(bridge));
    expect(await box.evaluate(e => [e.style.left, e.style.top])).toEqual(["300px", "200px"]);
  });
});

test.describe("G9: a control whose items or kind change is drawn again", () => {
  test("a combo's new items", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.change("w1.c5", { items: ["KSC", "Island", "Desert"] });
    await bridge.nextPoll(2);
    await page.locator('ui-select[aria-label="Site"] button').click();
    await expect(page.getByRole("option")).toHaveText(["KSC", "Island", "Desert"]);
    await page.getByRole("option", { name: "Desert" }).click();
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c5", action: "select", args: ["#2"] });
  });

  test("items that go", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.change("w1.c5", { items: ["KSC"], value: "KSC" });
    await bridge.nextPoll(2);
    await page.locator('ui-select[aria-label="Site"] button').click();
    await expect(page.getByRole("option")).toHaveText(["KSC"]);
  });

  test("a new kind", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.change("w1.c8", { kind: "readout", value: "done" });
    await bridge.nextPoll(2);
    await expect(page.locator('.ctl.val[aria-label="Go"]')).toHaveText("done");
    await expect(page.locator('ui-button[aria-label="Go"]')).toHaveCount(0);
  });

  test("a value change alone draws nothing again", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await windowBox(page, "Test").evaluate(e => { e.dataset.testOld = "1"; });
    bridge.change("w1.c5", { value: "Island" });
    await expect(page.locator('ui-select[aria-label="Site"] ui-select-value')).toHaveText("Island");
    await expect(page.locator("section.win[data-test-old]")).toHaveCount(1);
  });
});

// N1 (found by these tests, Chromium 161): the rebuild itself sends what was typed. When the focused field's window is replaced,
// Chromium fires change and blur on the old field before it leaves the page, so the page sends its text unfinished ("15" of
// "150"), and a number field commits (and clamps) it.
test.describe("N1: a rebuild sends nothing", () => {
  test("for a text field being typed in", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.locator('input[aria-label="Name"]').click();
    await page.keyboard.press("End");
    await page.keyboard.type("x");
    const acts = bridge.acts.length;
    await rebuilt(page, "Test", rowAppears(bridge));
    await bridge.nextPoll(2);
    expect(bridge.acts.slice(acts)).toEqual([]);
  });

  test("for a number field being typed in", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await page.locator('input[aria-label="Altitude"]').click();
    await page.keyboard.press("ControlOrMeta+A");
    await page.keyboard.type("57");
    const acts = bridge.acts.length;
    await rebuilt(page, "Test", rowAppears(bridge));
    await bridge.nextPoll(2);
    expect(bridge.acts.slice(acts)).toEqual([]);
    await expect(page.locator('input[aria-label="Altitude"]')).toHaveValue("57");
  });
});

// M1 (review-fable-four): the text put back into a field after a rebuild is never sent, as a browser fires no change for a value
// set by script. On Chromium the rebuild sends it early instead (N1), so each test checks first that nothing went before Enter.
test.describe("M1: text restored after a rebuild is committed", () => {
  const typedThenRebuilt = async (page, bridge, label, text) => {
    const field = page.locator(`input[aria-label="${label}"]`);
    await field.click();
    await field.fill(text);
    const acts = bridge.acts.length;
    await rebuilt(page, "Test", rowAppears(bridge));
    await expect(field).toBeFocused();
    expect(bridge.acts.slice(acts), "sent by the rebuild (N1)").toEqual([]);
    return field;
  };

  test("on Enter", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await typedThenRebuilt(page, bridge, "Name", "xyz");
    await page.keyboard.press("Enter");
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c2", action: "set", args: ["xyz"] });
    await expect.poll(() => bridge.control("w1.c2").value).toBe("xyz");
  });

  test("on leaving the field", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const name = await typedThenRebuilt(page, bridge, "Name", "xyz");
    await page.locator("header").click();
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c2", action: "set", args: ["xyz"] });
    await bridge.nextPoll(2);
    await expect(name).toHaveValue("xyz");
  });

  test("a number field on Enter", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await typedThenRebuilt(page, bridge, "Altitude", "75");
    await page.keyboard.press("Enter");
    await expect.poll(() => bridge.acts.at(-1)).toEqual({ ref: "w1.c7", action: "set", args: ["75"] });
  });
});

// L2 (review-fable-four): a window with no control is built again at every poll
test.describe("L2: a window with no control", () => {
  test.use({ windows: [win("w9", "Empty", [], { headless: true, layout: [] })] });

  test("is built once", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await windowBox(page, "Empty").evaluate(e => { e.dataset.testOld = "1"; });
    await bridge.nextPoll(4);
    await expect(page.locator("section.win[data-test-old]")).toHaveCount(1);
  });
});

// L4 (review-fable-four): a drag whose window is built again (a row appeared) ends without its place being kept
test.describe("L4: a drag through a rebuild", () => {
  test("keeps the place where it ends", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const head = windowBox(page, "Test").locator(".head");
    const b0 = await head.boundingBox();
    await page.mouse.move(b0.x + 40, b0.y + b0.height / 2);
    await page.mouse.down();
    await page.mouse.move(b0.x + 140, b0.y + 120, { steps: 4 });
    await rebuilt(page, "Test", rowAppears(bridge));
    await page.mouse.move(b0.x + 240, b0.y + 220, { steps: 4 });
    await page.mouse.up();
    const box = windowBox(page, "Test");
    const at = await box.evaluate(e => [e.offsetLeft, e.offsetTop]);
    const kept = await page.evaluate(() => JSON.parse(localStorage.getItem("mechjeb-window-places") || "{}").TestWin);
    expect(kept).toEqual(at);
    // and a reload finds it there
    await page.reload();
    await expect(page.locator("#conn")).toHaveText("live");
    expect(await windowBox(page, "Test").evaluate(e => [e.offsetLeft, e.offsetTop])).toEqual(at);
  });
});

// P2-1 (review-fable-four, pass 2): a window that leaves the page while one of its fields has the focus, typed in, sends nothing (the
// browser blurs the field on its way out): the control is gone with it, and the game's refusal would show for nothing
test.describe("P2-1: a window gone while its field is typed in", () => {
  const goneWhileTyped = async (page, bridge, label) => {
    await page.locator(`input[aria-label="${label}"]`).click();
    await page.keyboard.press("ControlOrMeta+A");
    await page.keyboard.type("57");
    const acts = bridge.acts.length;
    bridge.removeWindow("w1");
    await expect(windowBox(page, "Test")).toHaveCount(0);
    await bridge.nextPoll(2);
    expect(bridge.acts.slice(acts)).toEqual([]);
    await expect(page.locator("#acterr")).toBeHidden();
  };

  test("a text field sends nothing", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await goneWhileTyped(page, bridge, "Name");
  });

  test("a number field sends nothing", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await goneWhileTyped(page, bridge, "Altitude");
  });
});

// P2-2 (review-fable-four, pass 2): a window built again mid-drag keeps the pointer captured, and a drag whose button was let go
// outside the page (its release not seen) ends at the next move, rather than the window following the pointer
test.describe("P2-2: a drag through a rebuild, let go outside the page", () => {
  const dragThroughRebuild = async (page, bridge) => {
    const head = windowBox(page, "Test").locator(".head");
    const b0 = await head.boundingBox();
    await page.mouse.move(b0.x + 40, b0.y + b0.height / 2);
    await page.mouse.down();
    await page.mouse.move(b0.x + 140, b0.y + 120, { steps: 4 });
    await rebuilt(page, "Test", rowAppears(bridge));
    return head;
  };
  const at = page => windowBox(page, "Test").evaluate(e => [e.offsetLeft, e.offsetTop]);

  test("the new head has the pointer captured", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const head = await dragThroughRebuild(page, bridge);
    expect(await head.evaluate(e => e.hasPointerCapture(1))).toBe(true);
    await page.mouse.up();
  });

  test("a move with the button up ends the drag", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const head = await dragThroughRebuild(page, bridge);
    // the button let go outside the page: no pointerup reaches it, then the pointer comes back with no button down (made by hand:
    // Playwright's mouse sends its release to the page even outside it)
    await head.evaluate(e => { try { e.releasePointerCapture(1); } catch { /* none */ } });
    await page.evaluate(() => window.dispatchEvent(new PointerEvent("pointermove", { pointerId: 1, buttons: 0, clientX: 300, clientY: 300, bubbles: true })));
    const end = await at(page);
    await expect(head).not.toHaveClass(/dragging/);
    // the place where the drag ended is kept, and a move that follows doesn't take the window along
    expect(await page.evaluate(() => JSON.parse(localStorage.getItem("mechjeb-window-places") || "{}").TestWin)).toEqual(end);
    await page.evaluate(() => window.dispatchEvent(new PointerEvent("pointermove", { pointerId: 1, buttons: 1, clientX: 500, clientY: 400, bubbles: true })));
    expect(await at(page)).toEqual(end);
    await page.mouse.up();
  });
});
