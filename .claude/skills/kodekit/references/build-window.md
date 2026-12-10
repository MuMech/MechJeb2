# Build a window, or add to one

Paths are from the repository root.

## Place each piece first

Before the first edit, state each piece of the change and its layer in your reply or plan. The list becomes the report's **Layer** line.

For each control the change adds or changes, first find the behaviour model it already has: PORTING's widget map, then "Index of the models" in LAYOUTS. Use it. When the behaviour asked for isn't in one, add it to that model, or make a new one, by [new-widget.md](new-widget.md).

| The piece | Its layer |
|---|---|
| Builds rows and widgets, lays them out, formats a value for display, names a control | the view |
| The view's own work: a null guard that only keeps a binding from throwing (PORTING, "Rules"); a rebuild check against what the view built (`RebuildRequested`); view state (zoom, selection, folds), display caches (`Memo.Of`, `CharText`) and polling throttles; mapping module state to a KodeKit type (a `Tone`); a confirm dialog before a module call (`Dialogs.Confirm`); undo wiring (`w.Undo.Guard`, `IUndoState`) | the view |
| Works on module or game state: computes a value, combines members to decide when a row shows or a control is enabled, checks or clamps a setting, does what a button does, refreshes a module's cache | the module: an `internal` member, where kOS and other views reach it too |
| How a control behaves: what a field accepts (step, validity, a new kind of check), what a key, a click or a hold does, when something opens or closes | a headless model: [new-widget.md](new-widget.md), even for one field of an existing widget |
| A double setting's range value | declared with the setting (`EditableRanges.Min`, `EditableRanges.Of`, which take an `EditableDoubleMult`); the field's `NumberModel` checks it. An int setting has no declared range: a range on one is new-widget work |

A getter, setter or condition in a view reads or writes module members as they are. Comparing one member with a constant, or negating it (`() => Settings.AscentType == AscentType.CLASSIC`), is binding and stays. Once it combines members, calls into game state, clamps, checks or calculates, it belongs to the module or a model, even for one line. A view that still computes in place is not the pattern: copy how it builds, not that logic.

## Add to an existing window

| What | Where |
|---|---|
| A row, setting or button in a window | that window's `MechJeb2.UI/src/<Name>View.cs`; `OptionRows.cs` for a block several windows share |
| An info item (`[GeneralInfoItem]`) | a builder in `MechJeb2.UI/src/InfoItems/`, registered in `GeneralItemBuilders` by id |
| A maneuver operation's settings | a panel in `MechJeb2.UI/src/Operations/OperationPanels.cs`, in its `builders` |
| Logic that isn't drawing | an `internal` method on the module, where kOS and other views reach it |

## A new window

1. **Module** (`MechJeb2/`): a `DisplayModule` with `GetName()`, `IconName()` and the window's state. No drawing code.
2. **View** (`MechJeb2.UI/src/<Name>View.cs`): found by its attribute, nothing to register.
3. **Menu:** add the module to `MenuView.Group`, which matches type names and puts any it doesn't know in the last group.
4. **Tech:** a window that tech should lock also needs its lines in the `Parts/` cfgs.

## Texts

Every new `#MechJeb_NewUI_*` key goes in **all five** language files: `Localization/en-us.cfg`, `es-es.cfg`, `fr-fr.cfg`, `ru.cfg` and `zh-cn.cfg`, each with a real translation, never the English copied over. A new KodeKit key goes the same way in `Localization/KodeKit-<language>.cfg`: make the es-es, fr-fr and ru files when the first one needs them. The keys added before this rule are in en-us and zh-cn only, and the other three fall back to English for them; don't fill those in unless asked.

## The shape of a view

```csharp
using KodeKit;
using KodeUI;

namespace MuMech.UI
{
    [KodeViewFor(typeof(MechJebModuleExampleWindow))]
    public class ExampleView : KodeView
    {
        readonly MechJebModuleExampleWindow window;

        public ExampleView(MechJebModuleExampleWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 240;

        protected override void BuildContents(KodeWindow w)
        {
            UIObject r = w.Root;

            w.SwitchRow(r, "#MechJeb_NewUI_ExampleOn", () => window.On, v => window.On = v);
            EditUi.Row(w, r, "#MechJeb_NewUI_ExampleLimit", () => window.Limit, "m/s²", 60);

            // no label before it in its row, so it gets a name
            new ComboBox(w, KodeWindow.Row(r), () => window.Choice, i => window.Choice = i, () => window.Choices,
                name: "#MechJeb_NewUI_Label_ExampleChoice") { Filter = true };

            Layout live = KodeWindow.Row(r);
            KodeWindow.Label(live, "#MechJeb_NewUI_ExampleNow", true);
            var now = new CharText(KodeWindow.LiveLabel(live, "000.00", false).tmpText);
            w.AddSync(() =>
            {
                now.Clear().Append(window.Now(), 2); // runs every frame, shown or not: it must not throw or allocate
                now.Commit();
            });

            UIButton reset = null;
            reset = KodeWindow.Button(r, "#MechJeb_NewUI_ExampleReset", () => Dialogs.Confirm(reset.gameObject,
                "#MechJeb_NewUI_ExampleReset", "#MechJeb_NewUI_ExampleResetAsk", "#MechJeb_NewUI_ExampleReset", window.Reset));
        }
    }
}
```

## Easy to get wrong

- A change to how a control behaves, even one field's (a step, a new kind of check, what it accepts), is new-widget work: a headless model, never a check on the `Editable*` value or in the view's setter. A double setting's range value is only declared (`EditableRanges`).
- A setter given to a widget is a commit. A button's action and `BeforeSync` are not: agents and undo see the press, not the values it wrote. The module sets `Dirty = true` when a button changes saved settings.
- `w.Toggle` is a switch with its label. A checkbox is `w.CheckBox`.
- A label whose text changes is a `BoundLabel` or a `LiveLabel` with a realistic template, never "".
- A string shown every frame comes from `Memo.Of` or a `CharText`. Cast an enum key to int in `Memo.Of`.
- A list that can be long is a `ComboBox` with `Filter = true`, or a `VirtualList`.
- Rows that come and go use `w.Visible`. A change of structure sets `RebuildRequested`. Nothing is created in a sync outside a pool.
