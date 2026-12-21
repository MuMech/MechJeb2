// The game's dialog (G12): each step names the dialog by its id, and a double click can't answer the next one in the queue.
import { test, expect, open } from "../fixtures.mjs";

const two = () => [
  { id: "dialog:1", label: "Delete window?", description: "First", items: ["Delete", "Cancel"], actions: ["confirm", "cancel"] },
  { id: "dialog:2", label: "Remove nodes?", description: "Second", items: ["Remove", "Cancel"], actions: ["confirm", "cancel"] },
];
const dialogActs = bridge => bridge.acts.filter(s => s.ref === "dialog" || (s.id || "").startsWith("dialog:"));
const button = (page, text) => page.locator("#dialog-buttons button", { hasText: text });

test.describe("G12: the game's dialog", () => {
  test("a double click answers the dialog shown, not the next", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = two();
    await expect(page.locator("#dialog-title")).toHaveText("Delete window?");
    await expect(page.locator("#dialog-message")).toHaveText("First");
    await button(page, "Delete").dblclick();
    await expect(page.locator("#dialog-title")).toHaveText("Remove nodes?");
    await bridge.nextPoll(2);
    expect(dialogActs(bridge)).toEqual([{ id: "dialog:1", action: "confirm" }]);
    expect(bridge.dialogs.map(d => d.id)).toEqual(["dialog:2"]);
    // the next dialog's buttons are on again
    await expect(button(page, "Remove")).toBeEnabled();
  });

  test("a click turns the buttons off until the next snapshot", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = two();
    await expect(page.locator("#dialog-title")).toHaveText("Delete window?");
    // the game answers late: the act waits, and the buttons stay off meanwhile
    await page.route("**/act", async r => { await new Promise(x => setTimeout(x, 800)); await r.continue(); });
    await button(page, "Delete").click();
    await expect(button(page, "Delete")).toBeDisabled();
    await expect(button(page, "Cancel")).toBeDisabled();
    await button(page, "Cancel").click({ force: true });
    await expect(page.locator("#dialog-title")).toHaveText("Remove nodes?");
    expect(dialogActs(bridge)).toEqual([{ id: "dialog:1", action: "confirm" }]);
  });

  test("a step for a dialog no longer shown is refused", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = two();
    await expect(page.locator("#dialog-title")).toHaveText("Delete window?");
    // answered elsewhere (the game's screen, an agent) before the page's click arrives
    bridge.dialogs.shift();
    await button(page, "Delete").click();
    await expect(page.locator("#acterr")).toHaveText('no control with id "dialog:1"');
    await expect(page.locator("#dialog-title")).toHaveText("Remove nodes?");
    expect(bridge.dialogs.map(d => d.id)).toEqual(["dialog:2"]);
  });

  test("Escape asks the game to cancel; the dialog stays until it does", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = two().slice(0, 1);
    await expect(page.locator("#dialog-title")).toHaveText("Delete window?");
    // the game takes the first cancel but keeps its dialog (it never reaches the mock)
    const keep = bridge.dialogs[0];
    await page.route("**/act", r => r.fulfill({ json: { version: 1, acted: 1 } }), { times: 1 });
    await page.keyboard.press("Escape");
    await bridge.nextPoll(2);
    await expect(page.locator("#dialog-title")).toBeVisible();
    expect(bridge.dialogs[0]).toBe(keep);
    await page.keyboard.press("Escape");
    await expect(page.locator("#dialog-title")).toBeHidden();
    expect(dialogActs(bridge)).toEqual([{ id: "dialog:1", action: "cancel" }]);
  });

  test("a prompt sends its text, then confirm, in one act", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = [{ id: "dialog:7", label: "Name?", description: "The window's name", items: ["OK", "Cancel"], actions: ["type", "confirm", "cancel"], value: "old" }];
    const input = page.locator("#dialog-input input");
    await expect(input).toHaveValue("old");
    await input.fill("new");
    await button(page, "OK").click();
    await expect(page.locator("#dialog-title")).toBeHidden();
    expect(bridge.actBodies.at(-1)).toEqual([
      { id: "dialog:7", action: "type", args: ["new"] },
      { id: "dialog:7", action: "confirm" },
    ]);
  });

  test("a window's act is refused while the dialog is open, and the refusal shows", async ({ page, bridge, pageErrors }) => {
    await open(page, bridge, pageErrors);
    bridge.dialogs = two().slice(0, 1);
    await expect(page.locator("#dialog-title")).toHaveText("Delete window?");
    await expect(page.locator("section.win.blocked")).toHaveCount(1);
    // the modal dialog covers the page: the click is sent the way a script or a keyboard would reach the button
    await page.locator('[aria-label="Go"] button').dispatchEvent("click");
    await expect(page.locator("#acterr")).toHaveText("a dialog is open: answer it first");
  });
});
