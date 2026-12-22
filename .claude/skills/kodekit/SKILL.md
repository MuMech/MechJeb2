---
name: kodekit
description: Use before planning, writing or reviewing any change the player would see, click or type into in MechJeb - any window, button, toggle, option, field, read-out, key or shortcut, confirmation, status or localized text - even when the request only names a window, an autopilot or a feature and never says UI. Also for anything in MechJeb2.UI (KodeKit, KodeView) and for the agent bridge.
---

# KodeKit

MechJeb's windows have no IMGUI: each is a view in `MechJeb2.UI/src/`, built on KodeKit (uGUI + TextMeshPro, all in code). A view only builds widgets and binds them to the module: what the game does is the module's, and how a control behaves is a headless model's. A widget's behaviour is a Unity-free model in `MechJeb2.UI/KodeKit/Headless/` with one shape (`Value`, `ValueChanged` with a source and a reason, `Enabled`, `Key(PartKey, source)`) and its parts declared once (`IPartProps`); the uGUI side draws it; every edit takes one commit path, which undo and the agent bridge read.

Checked against MechJeb2 `dev` at `76211e19` (MuMech/MechJeb2#2801, the ui-sdk port's second half).

## 1. Read before the code

**First read, whole, the reference of each task that applies.** They are short. Then read the guide sections of that row.

| Task | 1. Read this file | 2. Then these sections |
|---|---|---|
| A window, a row or a setting in one, a fix in a view included | [build-window.md](references/build-window.md) | PORTING: Keep the logic in MechJeb, Widget map, Edits go through the widgets, Rules. LAYOUTS: Conventions, and each widget used |
| A widget, or behaviour on one, an existing one's included (what a field accepts, a key, a click) | [new-widget.md](references/new-widget.md) | LAYOUTS: The headless pattern (all its subsections), Keyboard scopes, Design notes, Rules learned, and the closest widget |
| Names, ids, driving the UI | [agent-ready.md](references/agent-ready.md) | LAYOUTS: Names and descriptions, The agent bridge |
| Any change, before calling it done | [testing.md](references/testing.md) | LAYOUTS: How to test a model |
| Reviewing a UI change (a diff, a PR) | [review.md](references/review.md) | PORTING: Keep the logic in MechJeb, A widget's behaviour: headless models, Rules |

**Then, before the first edit, place each piece of the change in its layer and state that list in your reply or plan** (build-window.md, "Place each piece first"). A piece that changes how a control behaves takes the new-widget row too, even when the task is a one-line fix in a view.

The guides:

- PORTING is [MechJeb2.UI/PORTING.md](../../../MechJeb2.UI/PORTING.md): how to write a window.
- LAYOUTS is [MechJeb2.UI/KodeKit/LAYOUTS.md](../../../MechJeb2.UI/KodeKit/LAYOUTS.md): every widget, about 190 KB. Never read it whole: list its headings, then read each section you need from its heading to the next one of the same level, to its end.

[scripts/guide.sh](scripts/guide.sh) does both, from the repository root:

```bash
bash .claude/skills/kodekit/scripts/guide.sh layouts                  # LAYOUTS' headings (porting: PORTING's)
bash .claude/skills/kodekit/scripts/guide.sh layouts "conventions"    # each section whose heading matches
bash .claude/skills/kodekit/scripts/guide.sh skill build-window       # this skill or one of its references
```

A heading matches when it contains the text, in any case (a heading pasted from the list works); otherwise the text is tried as a regular expression (`"^Conventions"`). It reads the working tree it is in. `MJ=<checkout>` reads another one, and `REF=<ref>` (`REF=origin/dev`) reads a branch's committed files instead.

Then open the closest existing view or model and copy its shape: how it builds and binds, not logic it still computes in place.

## 2. Check the request against what is settled

Each of these was decided in review or was a real bug. When a request needs one broken, **don't build that part and don't work around it**: build the rest, say which rule it meets, and offer the alternative. The last two rows refuse nothing: they say which layer to build a piece in.

| Settled | Instead |
|---|---|
| No flight key acts on a hovered or clicked widget: Space (stage), Left Shift and Left Ctrl (throttle), the arrows, letters. Right Alt is unsafe too (AltGr sends Left Ctrl) | The pointer, or an opt-in action in `Shortcuts.Actions`. A KSP control lock on hover does not make the key safe, and holding the key is no exception |
| No `Input.GetKey*` in a view or a widget, no control lock taken by hand | A `KeyboardScope`, or the focused field's `Route` |
| No undo chords. Undo never re-engages a flight mode or an autopilot | Title-bar icons; `Undoable = false` |
| No shortcut is bound by default | `ShortcutMap`, bound by the player |
| The context menu is pointer-only and never the only way to an action | The same action on a button or icon |
| A palette command that changes the flight takes a second Enter | `.Confirm(...)` |
| A key for a command that engages an autopilot asks for a second press by default; a stop never does | `UiAction.PressedTwice(true)`; none for a stop (`SecondPress.Never`) |
| Abort and Disengage are instant. What can't be brought back (delete, reset) asks once | `Dialogs.ConfirmOn` for the second kind only |
| The agent bridge has no confirmation gates or marks: it is for tests and full control | Nothing to add |
| A new bar or preview in a flight window is off by default | A setting |
| A new widget's state look is never painted in a closure or by a uGUI tint | A `StyledPart` with a rule in `Headless.Skins` |
| A view never asks which kind of window it builds and takes no uGUI object: no `InHeadless`, `IsHeadlessWindow` or `IsHeadless` in `MechJeb2.UI/src`, no `ObjectOf`, `TextOf`, `UI(`, `PartOf`, `w.Root`, `GetComponent` or `.tmpText`, no `part.Node` written by hand. The exception is drawing on the surface a canvas hands it (`draw`, `drawn`) | A call on the part: a factory or a helper of `KodeWindow.Looks.cs`, added to KodeKit when none fits, which writes the node and leaves the drawing to its renderer (LAYOUTS: One build for a drawn and a headless window). `ViewConventionsTests` fails on a view that does either (`NoViewAsksWhichKindOfWindowItBuilds`, `NoViewReachesAUguiObject`) and on a new test for headless in KodeKit (`OnlyRenderTestsForHeadless`) |
| No IMGUI drawing (`OnGUI`, `GUILayout`) for a MechJeb window, item or operation | A view, an info item builder or an operation panel in `MechJeb2.UI/src/` |
| A view holds no logic on module or game state. A getter, setter, `w.Visible` condition, button action or `BeforeSync` that combines members, calculates, clamps, checks a setting or does what a button does is that logic, even one line, even where the view beside it already does so. What stays in the view (formatting, null guards, rebuild checks, view state, tones, confirm dialogs, undo wiring) is listed in build-window.md, "Place each piece first" | An `internal` member on the module, which the view reads, writes or calls |
| A widget's behaviour (what a field accepts: step, validity, a new kind of check; what a key, a click or a hold does; when something opens or closes) is never on MechJeb's value types (`Editable*` in `GuiUtils.cs`) or in a view | A headless model in `KodeKit/Headless/`, which the view passes the setting to. A double setting's range value is only declared with it (`EditableRanges`), and the field's model checks it |

Only this table and the guides are grounds to refuse. For a doubt they don't cover, build what was asked and raise the doubt in the report.

## 3. Build and test

Follow "Building" in PORTING. **A plain build copies into the developer's KSP install**: when that wasn't asked for, use the build there that copies nothing.

```
dotnet test MechJebLibTest/MechJebLibTest.csproj --filter "FullyQualifiedName~KodeKitTests"
```

## 4. Report

End every UI change with these six lines, none left out:

- **Layer:** for each part, where it is (module, a setting's declaration, headless model, view) and why: the list made before the code, with anything that moved while writing.
- **Read:** the references and the guide sections.
- **Refused or changed:** each part of the request with its rule, or "none".
- **Agent:** how each new control is named and driven, and what makes no commit.
- **Verified:** the commands with their results, and the breaks the tests caught.
- **Not verified:** whichever of in game, other OS, looks, languages and performance weren't run.

## Keeping this skill true

A PR that renames or removes what this skill names, or changes one of its rules, changes the skill and the guide in the same PR.
