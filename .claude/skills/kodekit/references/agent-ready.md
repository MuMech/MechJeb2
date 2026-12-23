# Agent-ready, and driving the UI

## When you build

A window is agent-ready when an agent can find every control by a name that stays the same in every language, act on it, and see the change as its own.

- **Value controls** are KodeKit widgets. They are named by their own text or by the label right before them. One after a switch, button, cell or field, or alone in its row, gets `label:` (`name:` on `w.Combo`, `ArrowSelector` and an empty `CheckBox`).
- **Buttons** get their id from their `'#key'`. A literal text ("+", "Copy") or an icon has none: use a key, or `KodeWindow.NameButton(b, "name")`.
- **Descriptions** are tooltips: `KodeWindow.Tooltip(part, "#key")`, or a `key + "_tooltip"` text.
- **A list edited in place** exposes `target.Model = new ListEdits { ... }`.
- **Nothing to register:** the bridge reads what is on screen.

To prove it in game: every value control has a label and every button an id, the ids are unique in the window and the same in en-us and zh-cn, and one act per control changes what it should.

## When you drive it

The bridge is off unless KSP was launched with `-mechjeb-ui-agent <port>`. It is HTTP on 127.0.0.1: the endpoints and the token are in `MechJeb2.UI/KodeKit/LAYOUTS.md`, "The agent bridge".

1. `GET /snapshot` within one window (`within` takes the module's type name), or `GET /query` for one control, rather than a snapshot of every window.
2. In anything kept (a test, a script), act by `id` and `within`. A ref (`w3.b2`) holds for this launch only.
3. Read the values in the answer, or `GET /changes`: `ok` alone doesn't prove the value took. Each commit in the feed carries its `source` and `reason` (`itemPress`, `enter`, `step`, `drag`, `typing`…).

A control's snapshot lists the actions it takes (`Headless/ControlActions.cs` has them all): `flip` or `set true|false` for a switch, check box or chip; `select <label|#n>` for a choice or a list (also kind `toggles`, a toggle group, where it presses the item and `set "a, #2"` sets the items that are on; a multi-select drop-down, where it turns that entry over; a free-text drop-down, where the entry's text becomes the text and `set <text>` types one); `nudge [+n|-n] [big]` and `set <text>` for a stepper or a field; `set <number>` for a slider; `set <#rrggbb|r,g,b[,a]>` and `channel <r|g|b|a|h|s|v> <0..1>` for a colour picker; `apply`, `revert` and `defaults` for a form (kind `form`; a refused `apply` says why); `press` for a button (a button that needs a hold, `HoldToConfirm`, runs at once: the bridge has no confirmation gates); `pick <label|#n>` and `close` for an open menu (kind `menu`, in the snapshot's `menus`: `menu`, and `menu.1` for the submenu it has open; the widgets of an open popover are controls of its window); `expand`, `collapse`, `toggle` for a folding header; `scroll <pixels|top|bottom|to n|fraction f|notches n>` for a scroll list; `select <row>` and `hide <header>` for a table, and `sort <header> [asc|desc|none]` and `resize <header> <width|fit>` when its columns opted in (kind `table`); `size <panel> <units>` and `collapse <handle>` for a split (kind `split`, a handle's double-click being `collapse`). A scroll list is listed only once its view names it (`ScrollAreaView.Expose(scrollView, "#key")`): name a long list whose rows an agent must reach, not every list.

- A dialog that holds a file picker (`FilePicker.Open`) also takes `select <file key|name|#n>`, `open <folder>` and `go <crumb>`; its value is the selected file and its description the folder, the path and the rows. A node canvas (`NodeCanvas`) is a control of kind `canvas` (`w3.c<n>`): `select node|link <id>|none`, `link <port id> <port id>`, `move <node id> <x> <y>`, `remove`, `zoom <factor> [x y]`, `pan <dx> <dy>`, `reset`; its value is the selection, and its items list the ids those verbs take (`node <id> "<label>" x,y`, each node's `port <id> out|in`, `link <id> <from> -> <to>`). A tree's check box is the button `check.<row key>`.
- Read-only kinds: `meter` (a busy meter, whose value is unknown with `NanIsBusy`, is not `invalid`) and `pips` (ref `w3.i<n>`, the sentence "3.5 of 5" as the value; an act says "pips have no action"). A button whose action is pending (`w.Pending`) is listed `busy` with no actions, and an act on it is refused ("the action is under way").
- It acts with no confirmation, up to 100 steps in one frame, on covered and scrolled-away controls too. A step that engages an autopilot engages it: act on a game only when its player asked for that.
- While a dialog or the palette is open, only that takes steps, and a dialog's own window too: the widgets its content drew (a list to pick a row from) are controls of the window the snapshot marks `dialog`.
- A 503 means nothing pumps the server (loading, main menu, space centre, game in the background): retry later.
- `/undo` only reaches windows that opted into undo.
