# Add a widget, or behaviour to one

Look for it first: the widget map in `MechJeb2.UI/PORTING.md`, then "Index of the models" in `MechJeb2.UI/KodeKit/LAYOUTS.md`. Extend what is there before adding a widget (CONTRIBUTING.md, "Duplication"): a held button is `RepeatButton` (`HoldRepeat`), a fold is `Section` (`FoldModel`), a row of actions is `ActionBar` (`ToolbarModel`).

Write down before the code: the gestures, each key and who owns it (check the settled table in SKILL.md), what is a commit and what is view state, and what an agent calls.

## The base a new model starts from

Copy the closest model of the same kind and keep its shape:

| The widget | Start from | Read in LAYOUTS |
|---|---|---|
| Edits one value (a toggle, a number, a text) | `ValueModel<T>` and a thin model on it (`ToggleModel`, `SliderModel`, `TextFieldModel`) | Input widgets on models |
| One choice of several, a list, a popup | `ChoiceModel`, `ComboModel`, `MenuModel`, built from `ListNav`, `OpenState`, `ListTypeahead`, `Disclosure<TKey>` | Composition: the shared primitives |
| A press, a click, a hold | `ButtonModel` (`Activate`, `Press`, `Pressed`), `PressFlash`, `HoldRepeat` (`Begin`, `Due`, `Repeat`, `Release`) | Buttons (Button, IconButton, …) |
| Shows or hides something | `FoldModel` over a `Disclosure<string>`, `TooltipModel` | Folding sections; Hover cards |
| A uGUI object keeps the value (a ScrollRect, a button's label) | `ScrollAreaModel`, `ToolbarModel`, `StatusModel`: delegates read the object, the model holds the rules and the parts | The model and its view |

Every model has the common shape (LAYOUTS, "The common shape"), where it has the concept:

- `Value` and `Shown`; `event Action<ValueChange<T>> ValueChanged` (`Old`, `New`, `Source`, `Reason`), raised after the change, nothing raised when the setter keeps the value.
- `LastSource` and `LastReason` (`ChangeReason`: `ItemPress`, `ListNavigation`, `Enter`, `Step`, `Drag`, `Typing`, `FocusOut`, `Escape`, `Programmatic`…). Open `CommitPath.Because(reason)` around the setter call, so the commit carries it.
- `Enabled` (`EnabledWhen`), `ReadOnly`, `Invalid`; `Highlight` for the row the keys act on.
- `Key(PartKey key, ChangeSource source)` for any key it reads; `OpenChanged(OpenChange)` with a `CloseReason` for anything that opens.

Its parts are declared once (LAYOUTS, "Part props"): the model implements `IPartProps` (`SlotCount`, `Slot(s)` from a static `PartSlot[]`, `ItemCount`, `Flags`, `LabelOf`, the `Press`/`Hover`/`Key` intents, `PartsVersion` and `PartsChanged` through a `PartsClock`), and `Describe(into) => PartProps.Describe(this, into)`. `Flags`, `ItemCount` and `LabelOf` must not allocate. Where a member name clashes with the interface's, implement it explicitly. The view paints the parts with a `PartBinder` (`Bind(slot, item, styledPart, selectable)`, `BindRows`), never with flags of its own.

## The parts of a new widget

Paths under `MechJeb2.UI/KodeKit/`, the tests' from the repository root:

| Part | Where | Must |
|---|---|---|
| Model | `Headless/<Name>Model.cs` | C# 8 with no default interface members (no runtime support on net48) or `Index`/`Range` (no such types on net48); opens with `#nullable disable`; `namespace KodeKit.Headless`; no Unity, TMPro, KSP or MuMech type; delegates to the real value; events for notifications (`+=`); time handed in by the host (`Tick(now)`), never read; a `<summary>` with a bullet list of its rules |
| Description | the model | `IPartProps` as above, or `[NotAWidget("why")]` on a class that is no widget |
| Recorder | `Headless/SpecRecorders.cs`, the kind in `SpecKinds` (`Headless/WindowSpec.cs`) | makes the widget's node: its kind, model, commit target and per-frame sync, the same in a drawn and a headless window |
| Factory | `KodeWindow.Parts.cs` | takes and returns an `IPart`: `Render(SpecRecorders.X(parent, …), new SpecArgs { … })`, with no test for headless; an overload with `out <Name>Model` hands the model out |
| Renderer | `SpecRenderers.cs` (`Own(kind, …)`) | draws the node's model, its parts' flags through a `PartBinder`, events forwarded with `KodeWindow.Pointer` or `KodeWindow.Source(...)`, never a literal source; `KodeWindow.NoSelect` on every Selectable made by hand |
| Look | `Headless/Skins.cs`; what a view sets: `KodeWindow.Looks.cs`, `SpecLooks.cs` | a `StyledPart` with a `StyleParts` name, and its rules for every skin in `Skins.Common`. What a view sets on a part is a setter on its `SpecNode`, which `SpecLooks` puts on the object |
| Gesture | `Headless/NodeBehaviours.cs`, `SpecGestures.cs` | a `NodeBehaviour` on the node (`SpecNode.Behave`), which `SpecGestures` attaches to the object; what it does is also on a control |
| Commit | the window's `CommitPath` | only an edit of module state. A plain action is a press (`AnyAction`), and view state is neither |
| Agent | the model: `IAgentControl` | verbs that call the model's public methods (below) |
| Tests | `MechJebLibTest/KodeKitTests/<Name>ModelTests.cs` and the registrations below | one fact per rule, named as the rule; a `ShouldNotAllocate` fact per per-frame path |
| Docs | `LAYOUTS.md` | a section, a row in "Index of the models", a row in "Part props"' table; a row in PORTING's widget map when views use it |

The registrations (each test names the model it misses):

- `PatternChecksTests.Samples`: a sample of the model. It describes at least its root part; a Tab or Radio group needs exactly one item on.
- `PartPropsTests.HandWritten`: the golden description of the sample, a `[TypeName n]` block in type-name order.
- `ModelShapeTests.ValueModels` when it has a changeable value; the `keyed` list in `EveryModelThatReadsKeysTakesAPartKeyAndASource` when it reads keys.
- `HeadlessConventionsTests.OwnerCallbacks` for each delegate an owner sets once (a public delegate field not listed fails).
- `SpecKinds.Drawn` for a new kind; `AgentControlTests.EveryModelTheBridgeListsDeclaresItsAgentSurface` when the bridge lists the model.

## How the agent reaches it

- **It edits a value:** it has a commit target with the model on it (`target.Model`). Its kind and verbs are the model's (`IAgentControl`: `Kind`, `Read`, `Run`).
- **It runs an action** (button-like): it has no commit target, so don't invent a counter to make one. The bridge lists it as a uGUI `Button` (`UiAgent.FromButton`) and presses it through uGUI's event system. A verb beyond the press is the `Run` of the model on the button's node, which `UiAgent.Run` calls.

A widget that takes the keyboard opens a `KeyboardScope`. A popup opens a layer with `Popups.Push` and is placed by `PopupPlacer`. An overlay takes a free order in `Overlay.cs`.
