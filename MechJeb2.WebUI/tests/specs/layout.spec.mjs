// How the page lays a window out: its title icons, rows, tables, lists, sliders and meters stand as the game's do.
import { test, expect, open, windowBox, win, ctl } from "../fixtures.mjs";

const box = l => l.evaluate(e => { const r = e.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height, right: r.right, bottom: r.bottom }; });
const lastAct = bridge => bridge.acts[bridge.acts.length - 1];

test.describe("a page-only window", () => {
  test.use({ windows: [[win("w1", "Stats", [
    ctl("w1.b0", "button", "Edit this window", null, { actions: ["press"] }),
    ctl("w1.b1", "button", "Copy the values", null, { actions: ["press"] }),
    ctl("w1.s0", "switch", "Hide 0", "true", { actions: ["set"] }),
    ctl("w1.t0", "table", "Stages", "2\t1.67\t1m 49.8s\n4\t2.01\t1m 37.3s\t(selected)", { items: ["Stage", "TWR", "Time"], align: "rrl" }),
    ctl("w1.r0", "readout", "Mass", "12 t"),
  ], {
    headless: true, icons: { "w1.b0": 0, "w1.b1": 0 },
    layout: [{ bar: ["w1.b0", "w1.b1"] }, { row: [{ text: "Mass", grow: true }, "w1.r0"] }, { row: ["w1.s0", { text: "Hide 0", tone: "warn" }] }, "w1.t0"],
  })], { option: true }] });

  test("has its own buttons as icons in its title row, before the page's", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Stats");
    const icons = w.locator(".head button.iconbtn");
    await expect(icons).toHaveCount(2);
    await expect(icons.first()).toHaveAttribute("title", "Edit this window");
    await expect(w.locator(".body button.iconbtn")).toHaveCount(0);
    expect((await box(icons.nth(1))).right).toBeLessThanOrEqual((await box(w.locator(".headbtn").first())).x);
    await icons.first().click();
    await expect.poll(() => lastAct(bridge)).toMatchObject({ ref: "w1.b0", action: "press" });
  });

  test("draws a table's cells in columns, each on its side, the picked row marked", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const t = page.locator("table.mtable");
    await expect(t.locator("th")).toHaveText(["Stage", "TWR", "Time"]);
    await expect(t.locator("tr").nth(1).locator("td")).toHaveText(["2", "1.67", "1m 49.8s"]);
    await expect(t.locator("tr").nth(2).locator("td")).toHaveText(["4", "2.01", "1m 37.3s"]);
    await expect(t.locator("tr.marked")).toHaveCount(1);
    await expect(t.locator("tr").nth(2)).toHaveClass(/marked/);
    await expect(t.locator("td").nth(1)).toHaveCSS("text-align", "right");
    await expect(t.locator("td").nth(2)).toHaveCSS("text-align", "left");
    // a new value is written in the same cells
    bridge.change("w1.t0", { value: "6\t2.17\t15.6s" });
    await expect(t.locator("tr")).toHaveCount(2);
    await expect(t.locator("td")).toHaveText(["6", "2.17", "15.6s"]);
  });

  test("puts a switch's text beside it, and a click on it turns the switch", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const label = page.locator(".ticklabel", { hasText: "Hide 0" }), sw = page.locator('ui-switch[aria-label="Hide 0"]');
    await expect(label).toHaveAttribute("data-tone", "warn");
    const [a, b] = [await box(sw), await box(label)];
    expect(b.x).toBeGreaterThan(a.right);
    expect(Math.abs((a.y + a.h / 2) - (b.y + b.h / 2))).toBeLessThan(4);
    await label.click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.s0", action: "set", args: ["false"] });
  });

  test("is as wide as what it holds", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Stats");
    expect((await box(w)).w).toBeGreaterThanOrEqual(200);
    // a value on the right of its row
    expect((await box(w).then(r => r.right)) - (await box(w.locator('.val[aria-label="Mass"]'))).right).toBeLessThan(12);
    bridge.change("w1.r0", { value: "a value much longer than the window was, on one line to its end" });
    await expect.poll(async () => (await box(w)).w).toBeGreaterThan(300);
    const wide = (await box(w)).w;
    // and it doesn't shrink as its values change
    bridge.change("w1.r0", { value: "1 t" });
    await expect(w.locator('.val[aria-label="Mass"]')).toHaveText("1 t");
    expect((await box(w)).w).toBe(wide);
  });
});

test.describe("a page-only window's drop-down", () => {
  test.use({ windows: [[win("w1", "Body", [
    ctl("w1.c0", "combo", "Body", "Kerbin", { items: ["Kerbin", "Mun"], actions: ["select"] }),
    ctl("w1.sl", "slider", "Mach", "10", { range: "1..100", actions: ["set"] }),
  ], { headless: true, looks: { "w1.sl": { grow: true } }, layout: [{ row: ["w1.c0", { grow: true, col: [{ row: ["w1.sl"] }] }] }] })], { option: true }] });

  test("that takes no free width leaves it to the sliders beside it", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Body");
    expect((await box(w.getByRole("combobox"))).w).toBeLessThan(110);
    expect((await box(w.locator("input[type=range]"))).w).toBeGreaterThanOrEqual(100);
  });
});

test.describe("rows", () => {
  test.use({ windows: [[win("w1", "Rows", [
    ctl("w1.c0", "combo", "Launch", "Now", { items: ["Now", "At a very long moment that no window is wide enough to show"], actions: ["select"] }),
    ctl("w1.b0", "button", "Create", null, { actions: ["press"] }),
    ctl("w1.b1", "button", "PRO\nGRAD", null, { actions: ["press"] }),
    ctl("w1.b2", "button", "Extend", null, { actions: ["press"] }),
    ctl("w1.s0", "switch", "Deploy", "false", { actions: ["set"] }),
    ctl("w1.b3", "button", "Off", null, { actions: ["press"], disabled: true }),
  ], {
    width: 240, widths: { "w1.c0": 180, "w1.b0": 40, "w1.b2": 50 },
    layout: [{ row: [{ text: "Launch at", w: 40 }, "w1.c0", "w1.b0"] }, { row: ["w1.b1"] }, { row: [{ w: 180, row: ["w1.s0", { text: "Deploy", w: 150 }] }, "w1.b2"] }, "w1.b3"],
  })], { option: true }] });

  test("a row too narrow cuts no text or button, its drop-down gives the room", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Rows");
    for (const l of [w.locator(".txt", { hasText: "Launch at" }), w.getByRole("button", { name: "Create" })])
      expect(await l.evaluate(e => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(1);
    expect((await box(w.getByRole("button", { name: "Create" }))).right).toBeLessThanOrEqual((await box(w)).right);
  });

  test("a text on two lines stands on two lines", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Rows");
    const two = await box(w.locator("button", { hasText: "GRAD" })), one = await box(w.getByRole("button", { name: "Create" }));
    expect(two.h).toBeGreaterThan(one.h + 6);
  });

  test("a row in a row keeps its width, what follows it its place", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const w = windowBox(page, "Rows");
    const x = (await box(w.getByRole("button", { name: "Extend" }))).x - (await box(w)).x;
    expect(x).toBeGreaterThan(175);
  });
});

test.describe("a property table", () => {
  test.use({ windows: [[win("w1", "Grid", [
    ctl("w1.s0", "switch", "Limit", "false", { actions: ["set"] }),
    ctl("w1.f0", "text", "Limit value", "20000", { actions: ["set"] }),
    ctl("w1.f1", "text", "Rise", "100", { actions: ["set"] }),
    ctl("w1.m0", "meter", "Throttle", "Throttle: 50 %", { shown: "50 %", fraction: 0.5, tone: "good" }),
    ctl("w1.m1", "meter", "Acceleration", "Acceleration: not available", { shown: "n/a" }),
  ], {
    width: 300, widths: { "w1.f0": 60, "w1.f1": 60 },
    layout: [
      { flex: 1, table: [{ cells: [["w1.s0"], [{ text: "Limit Q to" }], ["w1.f0"], [{ text: "Pa" }]] }, { cells: [[], [{ text: "Vertical rise" }], ["w1.f1"], [{ text: "m" }]] }] },
      { flex: 1, table: [{ control: "w1.m0", cells: [] }, { control: "w1.m1", cells: [] }] },
    ],
  })], { option: true }] });

  test("lines its fields up in one column, and dims what a switch that is off sets", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const [a, b] = [await box(page.locator('[aria-label="Limit value"]')), await box(page.locator('[aria-label="Rise"]'))];
    expect(a.x).toBe(b.x);
    expect(a.w).toBe(b.w);
    await expect(page.locator(".tcell.off")).toHaveCount(2);
    bridge.change("w1.s0", { value: "true" });
    await expect(page.locator(".tcell.off")).toHaveCount(0);
    // a row the game fades: its label, field and unit
    bridge.change("w1.f1", { faded: true });
    await expect(page.locator(".tcell.off")).toHaveCount(4);
    await expect(page.locator(".tcell.off .faded")).toHaveCSS("opacity", "1");
    bridge.change("w1.f1", { faded: false });
    await expect(page.locator(".tcell.off")).toHaveCount(0);
  });

  test("shows a meter as its label, a bar over the window's width and its value", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const m = page.locator(".meter");
    await expect(m.nth(0).locator(".meter-label")).toHaveText("Throttle");
    await expect(m.nth(0).locator(".meter-value")).toHaveText("50 %");
    await expect(m.nth(1).locator(".meter-value")).toHaveText("n/a");
    expect((await box(m.nth(0))).w).toBeGreaterThan(280);
    const [bar, fill] = [await box(m.nth(0).locator(".meter-bar")), await box(m.nth(0).locator(".meter-fill"))];
    expect(fill.w / bar.w).toBeCloseTo(0.5, 1);
    expect((await box(m.nth(1).locator(".meter-fill"))).w).toBe(0);
  });
});

test.describe("lists and sliders", () => {
  test.use({ windows: [[win("w1", "Lists", [
    ctl("w1.n0", "items", "Contents", "Apoapsis", { items: ["Speed", "Apoapsis"], sources: ["Mass", "Roll"], actions: ["select", "add"] }),
    ctl("w1.sl", "slider", "Mach", "10", { range: "1..100", log: true, actions: ["set"] }),
    ctl("w1.r0", "readout", "10 k", "10 k"),
  ], { layout: ["w1.n0", { sources: "w1.n0" }, { row: ["w1.sl"] }, { picture: ["w1.r0"] }] })], { option: true }] });

  test("a list's rows are plain lines, its selected one marked; a registry's item is added", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const list = page.locator(".listbox").first(), sources = page.locator(".listbox.sources");
    await expect(list.locator("button")).toHaveText(["Speed", "Apoapsis"]);
    await expect(list.locator('[aria-selected="true"]')).toHaveText("Apoapsis");
    await list.locator("button").first().click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.n0", action: "select", args: ["#0"] });
    await expect(sources.locator("button")).toHaveText(["Mass", "Roll"]);
    await sources.locator("button").nth(1).click();
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.n0", action: "add", args: ["#1"] });
    await expect(page.locator(".listbox").first().locator("button")).toHaveText(["Speed", "Apoapsis", "Roll"]);
  });

  test("a slider is a slider, a logarithmic one in decades", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    const s = page.locator('input[type=range][aria-label="Mach"]');
    expect(+(await s.inputValue())).toBeCloseTo(1, 3);
    await s.fill("2");
    await expect.poll(() => lastAct(bridge)).toEqual({ ref: "w1.sl", action: "set", args: ["100"] });
  });

  test("what is part of a picture the page doesn't draw is left out", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    await expect(page.locator(".val")).toHaveCount(0);
  });
});
