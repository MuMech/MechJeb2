# Review a UI change

Read the diff of `MechJeb2.UI/` and of the modules it touches. For each hunk, check:

1. **Logic in a view.** A new or changed getter, setter, `w.Visible` condition, button action or `BeforeSync` in `MechJeb2.UI/src/` that works on module or game state: combines members, calculates, clamps, checks a setting, or does what a button does. Name where each belongs ([build-window.md](build-window.md), "Place each piece first"): a module member or a headless model. The view's own work listed there (null guards, rebuild checks, view state, display caches, tones, confirm dialogs, undo wiring) is not a finding.
2. **Behaviour outside a model.** What a field accepts, a key, a click, a hold, or an open or close handled in a view, on an `Editable*` type or in `GuiUtils.cs`, rather than in `MechJeb2.UI/KodeKit/Headless/`. A new or changed model follows [new-widget.md](new-widget.md): its registrations, tests and docs.
3. **The settled table** (SKILL.md, section 2): each row against the diff.
4. **Commits.** A setter passed to a widget writes module state, or view state through its model (a selection box, a fold), and nothing else. A button's effect is a press: it is not in undo or the commit feed.
5. **The report.** The six lines of SKILL.md, section 4, are there, and the Layer line matches the code.

Give each finding its file and line, the rule it meets, and where the code belongs. Code the change didn't touch gets one line, not a fix request.
