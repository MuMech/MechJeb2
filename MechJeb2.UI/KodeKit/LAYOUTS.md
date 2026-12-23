# KodeKit layouts and widgets

KodeKit's basic widgets are rows, panels, scroll lists, labels, buttons and fields. The views build their windows with them
and with the widgets and layouts below. Everything is built in code (no asset bundle), follows the theme, and makes no
garbage per frame once built.

This guide has three parts: the reference (Settings to Conventions, then the agent bridge: what each widget is, its API and
its rules), the guide to writing a widget's model ("The headless pattern", with the index of the models), and the design
notes (why some rules are what they are). Each widget's behaviour lives in a Unity-free model in `KodeKit/Headless/`; the
reference names the model a widget draws.

Screenshots: KSP 1.12.5 at 1920×1080 on the development player, UI scale 1, Compact spacing, opacity 0.85, taken by a
test mod. The widgets are shown each in its own small window
over a plain dark backdrop; the three MechJeb windows in the Segmented section are shot in flight, on the launch pad. The
widget sections show the Flat skin; the Skins section shows all four skins, the Segmented section Classic, Flat and Glass.
The images of the opt-in widgets (Numbers, Choices, Panels, Trees, Time field, Multi-line text, Forms, Menus and Feedback) are
shot the same way on the launch pad, in English, each widget in a state worth seeing: a menu or a drop-down open, a sorted table, a
checked tree, a form showing its errors. A popup is cropped with the window it opens from.

Generated from the code: [REFERENCE.md](REFERENCE.md) (each model's slots, flags and agent surface, each style part's flags).

## Another mod's copy (KodeKitHost)

KodeKit and KodeUI are shared as source, not as a DLL: a mod that uses them copies `KodeKit/` and `KodeUI/` into its own project
and compiles them into its own assembly, so no player install has to match two mods' DLL versions. Two copies in one game are two
sets of types (an assembly's types are its own, whatever their names) and run side by side (Spike 225 of MechJeb2_UI). The
other mod's author follows [USING.md](USING.md), step by step. The copies meet only where the game is shared, and each of those
places is settled:

- **The copy's settings:** a class `KodeKit.KodeKitHost`, which each mod writes outside the shared folders (MechJeb's:
  `MechJeb2.UI/src/KodeKitHost.cs`). KodeKit reads it and has no default, so a copy without it doesn't build. Each constant must
  differ between copies:
  - `LocPrefix`: the start of KodeKit's own text keys (`#MechJeb_NewUI_` for MechJeb: a dialog's OK and Cancel, a list's
    states, the meters' words `Meter_*`, the modifier names `Key*`): 80 keys, in files of their own beside MechJeb's,
    `Localization/KodeKit-<language>.cfg` (en-us, es-es, fr-fr, ru, zh-cn). KSP keeps one text per key, so another mod ships those files with
    its own prefix in place of `#MechJeb_NewUI_`. A few MechJeb views reuse some of them (the palette's name, Undo and Redo).
  - `LogTag`: the start of every line KodeKit writes to KSP's log (`[MechJeb2.UI]`), so a log says which copy wrote it.
    `KodeLog.Info`, `Warning` and `Error` (`Error(message, exception)` logs the exception after it) add it: KodeKit logs only
    through them, never with `Debug.Log` or a bare `Debug.LogException`.
  - `AgentArgument`, `AgentPortVariable`, `AgentTokenVariable`: what starts the agent bridge and gives it its token, so the
    bridge of one mod never takes the other's port.
  - `OverlayOrderOffset`: added to every overlay's order (Overlays), so two copies' overlays never share an order. Keep the
    copies 20 apart (MechJeb: 0).
- **KSP's control locks:** each lock id holds its object's instance id, so no copy lets go of another's lock; a copy's
  shortcuts stay quiet while another copy's field holds KSP's keyboard lock.
- **uGUI's navigation** (Keyboard scopes): the copies share the value to put back through a record under the event system.
- **KodeUI's resources** load on first use in each copy (KodeUI's `ResourceLoader`): no KSPAddon, no step on the loading screen.
- **Left to each copy:** Escape closes the open menus of both copies' windows, and a shortcut can be bound in both.

## Settings

The Settings window (`SettingsView`) has these settings for the windows. All are saved globally (`MechJebModuleSettings`).

| Group | Setting | Field | Values | Effect |
|---|---|---|---|---|
| Appearance | UI Scale | `UIScale` | 0.75, 1, 1.25, 1.5, 2 (`UiScalePresets`, buttons) or a typed value | The canvas scale of every window, applied when the typed value's edit ends. |
| Appearance | Skin | `UiSkin` | Classic, Flat (default), Glass, ZTheme | The look (see Skins). It applies to every window at once, without a rebuild. |
| Appearance | Opacity | `UiOpacity` | 0.3 to 1 (0.85 by default), a slider | The window backgrounds' alpha. |
| Appearance | Compact | `UiCompact` | on (default) / off | Tighter margins and rows, in every skin (`Theme.Compact`). A custom window's own Compact switch can follow it, or override it on or off. |
| Appearance | Section headers | `UiSectionHeaders` | on (default) / off | The headers the views add to long windows (`KodeWindow.Header`). Changing it rebuilds the open windows. |
| Windows | Replace drop-down menus with arrow selectors | `DontUseDropDownMenu` | off (default) / on | Every `ComboBox` is drawn as `[<] entry [>]`. |
| Windows | Show refresh-rate settings | `ShowAdvancedWindowSettings` | off (default) / on | The custom windows' refresh rate fields. |
| Windows | Snap windows to edges | `UiSnapWindows` | on (default) / off | A dragged window's edge snaps to the screen's or another window's ("Moving and resizing windows"). |
| Windows | Preview maneuvers on the map | `UiPlannerPreview` | off (default) / on | The Maneuver Planner's hover preview ("Previews"). |
| Windows | Show throttle and acceleration meters | `UiMeters` | off (default) / on | Utilities' meters ("Meter"). |
| Menu | Menu animation time | `MenuAnimationTime` | 0 to 1 s (1 by default), a slider | How long the menu takes to slide in or out. |
| Keyboard shortcuts | a chord per window | `UiShortcuts` node | none bound by default | "Keyboard shortcuts". |

`KodeHost` passes the headers setting to `KodeWindow.ShowHeaders` before it builds the windows. `KodeHost.ThemeFor(skin, compact, opacity)` builds a skin's theme. Tests use the same call.

The choice style is not a setting: each choice picks its own, by the rule under Segmented.

## Skins

`Theme.Classic`, `Theme.Flat`, `Theme.Glass` and `Theme.ZTheme` derive from KSP's stock theme (`Theme.KspStock`: KSP's
sprites, its TMP font at 13 px, MechJeb's row heights). Each sets the accent colour, the header colour, the hairline (`Rule`) colour,
and the `Primary` / `Danger` / `Selected` button styles. Flat, Glass and ZTheme also replace every sprite with rounded boxes
drawn in code (`Sprites.RoundedBox`, 9-sliced at the corner radius, cached per parameters). The window opacity setting goes
into the window tint's alpha.

**Sizes and metric tokens.** A theme's sizes are `FontSize`, `RowHeight`, `LineHeight`, `Padding` and `Spacing` (the window's
margins), `HeaderScale`, and its metric tokens, `Theme.Metrics` (`Headless.ThemeMetrics`):

| Token | Default | Read by |
|---|---|---|
| `ButtonPadding` | 6, 6, 1, 1 (left, right, top, bottom) | `Button`, at build |
| `PillPadding` | 9, 9, 1, 1 | a Pills `Segmented`, a Chips `ToggleGroup`, `Chip` (left 3 less with a dot), at build |
| `TabPadding`, `TabGap` | 1, 1, 2, 4; 14 | a Tabs `Segmented`: each tab, and the gap between tabs, at build |
| `FieldPadding` | 6, 18, 1, 1 | `ComboBox`'s button (the right is the caret's room), at build |
| `ListRowPadding` | 8, 8, 2, 2 | `ListRow`, at build |
| `SwitchAspect`, `Switch3Aspect` | 1.8, 2.7 | `Switch`, `Switch3`: width over height, at each restyle |
| `CaretScale` | 0.7 | `ComboBox`'s caret, over the font size, at each restyle |

`ThemeMetrics.Default` is what every skin and a new `Theme` have; the skins keep their base theme's (`Copy`), and Compact keeps
its skin's (`ThemeMetrics.Compact`: Compact tightens the window, not the widgets). Paddings are read when a widget is built (a
restyle would undo a view's own padding over the factory's), so a theme with other paddings is set before the windows are built;
proportions follow a restyle. Never per frame, and never in a rule: a rule sets state looks only, so a state change never
resizes a part. Other sizes in the factories are geometry (a knob 2 px inside its track, a scrollbar's room, an icon's
fraction of the font size) and stay literals.

**Classic**

![](doc/Classic_all.jpg)

**Flat**

![](doc/Flat_all.jpg)

**Glass**

![](doc/Glass_all.jpg)

**ZTheme**

![](doc/ZTheme_all.jpg)

- **Classic**: KSP's sprites, with its own accent colour. Main buttons are tinted blue, destructive ones red, and selected
  choices green.
- **Flat**: solid dark panels with 4 to 7 px corners and one green accent.
- **Glass**: translucent panels with cyan outlines, close to KSP's navball and map HUD.
- **ZTheme**: purple-tinted dark greys and a green accent, the colours of the ZTheme mod (github.com/zapSNH/ZTheme). It
  doesn't need that mod.

### State looks from rule tables (StyleSheet, StyledPart)

The widgets whose look changes with their state (a chosen segment, a switch that is on, hover and press, disabled, the
keyboard focus) paint from their skin's rule sheet, not from a closure of their own. Each skin is a rule set
(`Headless.Skins`, no Unity type, tested in MechJebLibTest): rules keyed by a part name (`Headless.StyleParts`) and state
flags (`StyleFlags`: Hover, Press, Focus, On, Disabled, Invalid, Highlighted, Busy), compiled once into a table of the 256 flag
combinations per part.

- **Parts:** `button.normal|primary|danger|selected` (role buttons and `BindRole`), `switch` and `switch-knob` (Switch,
  Switch3), `segmented`, `segmented-tab` and `segmented-tab-line`, `segmented-pill`, `stepper-field`, `stepper-button`, `chip`,
  `title-icon` and `title-icon.close`, `title-box` (a title-bar button framed as a small box around its text: a thin frame,
  dimmed at rest and full under the pointer; a view sets it on a `TitleButton`'s part and gives the button its width), `list-row`, `list-row.header` and `list-row.branch` (ListRow, HeaderButton, the virtual list's and tree's
  rows; a tree's branch row in the header colour), `focus-frame` (a field's and a dialog button's keyboard focus), `combo-row` (a drop-down's entry: its fill mixed
  toward the accent: 30 % on the entry that is the value now (On), 60 % while Highlighted, 85 % while both; On also has the selected row's text, and Highlighted the plain button's hover sprite; the skin's button keeps its pointer states), `list-row.palette` and
  `palette-bar` (a palette's result: Highlighted as a selected row with its bar, at 45 % with all it holds while Disabled),
  `check-box` and `field` (a check box's box and a text field: their fade only, below), `field-text` (a text field's text: the
  theme's field text, the bad tone while Invalid), `fold-header` (a folding section's chevron: right folded, down open, in the
  header colour), `combo-caret` (a drop-down button's caret: the
  text colour, the bad tone while Invalid, its list failed). A
  '.' refines a part (`button.primary` takes `button`'s rules first); a '-' names a part of its own. `segmented`,
  `segmented-pill`, `chip` and `crumb` have a Highlighted look of their own (a stronger wash on a clear cell, a grey one step
  from rest on an outlined one, the chosen segment or pill a step darker; a chip's outline and text in the text colour, a chosen
  chip's pill denser). Tabs, segments, pills, chips, the stepper's field and buttons,
  title icons and crumbs fade to `Skins.UnavailableAlpha` while Disabled (`Skins.Fades`; a tab's underline fades with its tab);
  such a part keeps its tint at rest while Disabled (`Skins.FadedTints`), so the fade alone dims it.
- **Highlighted** is the active option of a list, the row the keys act on (`PartFlags.Highlighted`), apart from the pointer's
  Hover: a row can be hovered, highlighted, or both, and each looks its own.
- **Specificity:** of the rules that match, the deeper part wins, then the rule with more needed flags, then the theme's layer
  over the library's, then the later one, value by value (sprite id, fill, tint, text colour, bold, hidden). The tints follow
  uGUI's order: disabled over pressed over focused (uGUI's selected: a button just clicked shows its normal tint) over hovered.
- **Two layers:** the library's (`Skins.Common`, every skin rule) and the theme's (`Theme.Rules`, each an `Action<StyleSheet>`
  run after the library's with `StyleSheet.Layer = StyleLayer.Theme`; `Headless.AuthorRules` holds them and the built sheet).
  The layer is only the tie-break between rules equally specific, so a flagless theme rule changes the look at rest but not
  the library's state looks (hover, on, highlighted, disabled): an author rule that should beat a state rule names the state.
  `Theme.AddRule` adds one to a live theme: it drops the sheet (shared with the theme's Compact copy) and raises
  `Theme.Changed`, and the windows repaint from the sheet built again; nothing else rebuilds it. A skin made from a theme
  copies its rules; a window's `ThemeOverride` theme has its own. USING.md, "Restyle one part".
- **Values:** the fill is the graphic's colour; the tint is the state colour on its canvas renderer, so hover and press
  rebuild no mesh. Sprites are ids (`Headless.SpriteIds`): `Styling.SpriteOf` maps them to the theme's sprites (a role's
  sprite is `Theme.Role(role).Normal`, `role.normal-hover` the plain button's `Highlight`, or its `Normal` when it has none). An opacity (`Alpha`) fades the part with everything inside it, through a CanvasGroup
  the part adds at its first alpha (its texts, icons and overlays, which the part's other values don't reach).
- **Palettes:** a skin's rules take the theme's colours (`SkinPalette`: text, dim, accent, the buttons by role), read from
  the live theme by `Styling.PaletteOf`; `SkinPalette.Classic()` and the others are the same values for the tests (they must
  match). Compact shares its skin's sheet and rules: it is a spacing, not a look.
- **`StyledPart`** draws a part on one graphic: the model's part props set On, Highlighted, Invalid (and Focus for a frame)
  through a `PartBinder` ("Part props" below; `SetWidgetFlags`), the pointer sets Hover and Press, uGUI's selection Focus,
  and the Selectable's `interactable` (CanvasGroups included) Disabled, caught by one
  shared check a frame. Every change is an array index into the table, with no allocation; fill, sprite and text are written
  only when they change, so a click's flash isn't cut by a hover. Followers (a switch's knob, a tab's underline) take their
  owner's flags. A part registers with its window in the restyles' order, so a skin switch repaints it after its widget's own
  restyle and before a tone text added later.
- **A part with no Selectable can follow its CanvasGroups:** `FollowGroups()` (a range slider's root, a split's handles, a
  canvas's nodes, whose ports fade with them) paints Disabled while a group above refuses interaction, read by `StyledPart.GroupsAllow(Transform)`,
  the walk a Selectable makes (the agent bridge uses it too). It is read on the groups' change events (`OnCanvasGroupChanged`), on
  enable and on a new parent: no check a frame. The view ANDs the cached answer, `GroupsAllowed`, into its model's enabled
  function, so a drag or a key under a group that is off is refused; such a part's rules set the opacity at rest and when
  Disabled. A canvas's nodes are also Disabled while its model is (`CanvasModel.Flags`), so a canvas its caller disables dims
  the same way. A canvas drawn from a host's own model reads `NodeCanvasView.GroupsAllowed` in that model's enabled function.
- **A plain button fades from the rules too:** every `KodeWindow.Button` (icon and repeat buttons included) gets a fade-only part
  (`StyledPart.Fade`, part `button`): it paints only the opacity, `Skins.UnavailableAlpha` while disabled, and leaves the theme's
  look, its transition and its tint alone. Its CanvasGroup is made the first time it fades; a group already on the button is its
  owner's (the `Dim` look option of a property grid's cell) and is left alone. A role (`Role`, `BindRole`) makes the same part whole.
  A check box (part `check-box`, on its box: the tick fades with it, its label doesn't) and a text field (part `field`, its text
  with it, so a refused value's bad tone shows under the fade) get the same fade-only part; a widget that draws the field as a
  part of its own (a stepper's `stepper-field`) makes it whole.
- **Role buttons under the pointer:** `button.normal` and `button.danger` take the skin's own hover and press sprites
  (`SpriteIds.RoleNormalHover` and the like: `Theme.Role(role).Highlight`, and `Active` for a press, each falling back to the
  sprite before it), as uGUI's sprite swap shows them, besides the tints; none while disabled or focused.
- **A slider's handle** is painted from the slider's root by its `slider` part (the whole slider takes the pointer; a part on the
  handle would take the press from it): the text colour, a step darker under the pointer and pressed. While the slider is
  disabled the part fades the whole slider (handle, track and fill) to the skin's unavailable alpha, once: the handle keeps its tint.
- **Still on closures:** the plain skin elements (`ElementStyle`: buttons, check boxes and fields apart from their fade, boxes with the skin's sprite swap,
  or `InstantTint` where a skin gives no state sprites), sizes and fonts (layout tokens, not looks: `Theme.Metrics`, "Skins"), tone texts, badges and
  status bars (their colour is a state the view gives, not a skin's), graphs, the timeline, and the inline edit's look (a
  state machine of its own, drawn on a field).

```csharp
// a widget's part: the skin's rules paint it; the widget only says what its model holds
StyledPart part = StyledPart.Add(b.gameObject, Headless.StyleParts.Chip, b.GetComponent<Image>(), b.GetComponent<Button>(), new[] { label });
part.Set(Headless.StyleFlags.On, get());
// a part of a model with part props: the binder sets its flags from the model's, on every change
new Headless.PartBinder(choice).Bind(Headless.ChoiceModel.ItemSlot, i, part, button);
```

## Layouts

Three uGUI layout groups, in KodeUI's `LayoutGroups.cs` (`MechJeb2.UI/KodeUI/`):

| Group | What it does |
|---|---|
| `UniformGridLayout` | Rows of N cells, all the same size: the widest child's width and the tallest child's height. Spare room is shared equally. |
| `FlowLayout` | Children left to right at their preferred size, wrapping to a new line. It asks only for its widest child's width (or `LineWidth`), so it never widens a window to fit everything on one line. |
| `TableLayout` + `TableRow` | Rows of cells in shared columns. Each column is as wide as its widest cell, and `FlexibleColumn` takes the room left over. A row of one cell spans the table. A hidden cell keeps its column. |

They reuse their lists from one layout pass to the next and make no garbage when a window lays itself out again.

### UniformGrid

![](doc/Flat_Uniform_grid.jpg)

Every cell has the same size, whatever its label. Used by the SmartASS targets (OFF / KILL ROT / NODE, the SURF and TGT
targets), the SmartRcs targets and the joined choice bar.

```csharp
IPart grid = KodeWindow.UniformGrid(parent, columns: 3);
IPart b = KodeWindow.Button(grid, "PRO", () => ss.target = Target.PROGRADE, true);
w.BindRole(b, () => ss.target == Target.PROGRADE ? ButtonRole.Selected : ButtonRole.Normal);
```

### Compass

![](doc/Flat_Compass.jpg)

Up to eight cells around a centre, in a 3×3 uniform grid. Used by the SmartASS navball cross (normal up, anti-normal down,
radial in and out at the sides, prograde in the centre, retrograde in a corner, each with its navball marker), and by the
Landing Guidance 10 m nudge pad.

```csharp
KodeWindow.CompassGrid c = KodeWindow.Compass(parent, cell: 20);
KodeWindow.IconButton(c[Dir.N], Sprites.Arrow(Sprites.Direction.Up), () => Move(true, 10));
KodeWindow.Label(c[Dir.C], "10m");
```

`Sprites.NavballMarker(marker)` draws KSP's six orbital markers in white. `Sprites.MarkerColor(marker)` gives each one's
navball colour.

### FlowWrap

![](doc/Flat_Flow_wrap_and_chips.jpg)

Children wrap to the window's width. Used by the Flight Recorder legend (16 series chips), the PSG Solution graph's legend
and option rows, the Delta-V stats options, and the pill style of choices.

```csharp
IPart chips = KodeWindow.FlowWrap(parent, spacing: 4);
w.Chip(chips, "Altitude", () => g.displayed[i], v => g.displayed[i] = v, seriesColor);
```

`w.IconChip(parent, sprite, "#key", get, set)` is the same chip with a sprite in place of its label, for a toolbar over a picture
(the Map window's buttons): the key still names it for agents and is its tooltip.

### PropertyGrid

![](doc/Flat_Property_grid.jpg)

Option rows in shared columns, `[switch] label [field] unit`, so the fields of a block line up. A row whose switch is off
dims its field and unit. Used by Utilities, Ascent Settings (thrust limits, steering, autostage, PSG's settings), PSG Stages,
Landing Guidance (autopilot options), Docking Autopilot, Rendezvous Autopilot, Attitude Adjustment (and its controller
panels), the Node Editor (with steppers in the field column) and the custom info windows' items (inline edits, the electric
limit).

```csharp
KodeWindow.PropertyGrid g = w.Properties(parent);
g.Switch("#MechJeb_Ascent_checkbox11", () => t.LimitDynamicPressure, v => t.LimitDynamicPressure = v,
    () => t.MaxDynamicPressure.Text, s => t.MaxDynamicPressure.Text = s, 70, "Pa", () => t.MaxDynamicPressure.IsParsed,
    LimiterTones.For(t, LimitMode.DYNAMIC_PRESSURE));  // the label turns green while limiting
g.Field("Min Coast", () => p.MinCoast.Text, s => p.MinCoast.Text = s, 50, "s");
g.Switch("Electric limit", get, set, suffix: "Lo");    // a word at the label cell's right end, next to the field
g.Value("Apoapsis", ApoapsisText);
g.Note("Stage fairings when:");                    // one cell across the grid
IPart row = g.RowPart();                           // any cells, in column order
g.Dim(field, unit, () => !enabled);                // fade cells while a condition holds (a field or button through its own part)
g.FlexibleColumn = 0;                              // for label | control | unit rows, without a switch
```

`MuMech.UI.OptionRows` builds the thrust limiter and autostage blocks that several windows share. On MechJeb's editables,
`EditUi.Grid(g, label, () => editable, unit, width)` is the field row (red while the text does not parse).

### MasterDetail

![](doc/Flat_Master_detail.jpg)

A scroll list on the left, the selected item's details on the right. Consecutive items of the same group are listed under
its header. No MechJeb window uses it (the planner picks its operation with the grouped dropdown); it stays as API.

```csharp
IPart detail = w.MasterDetail(parent, listWidth: 160, height: 150, ops.Length, i => ops[i].GetName(), i => GroupName(i),
    () => planner.OperationId, i => planner.OperationId = i);
```

An overload with `out Headless.SplitModel` puts the list and the details in a resizable split ("Panels" below).

The list is a `Headless.ChoiceModel` with `ItemRole = PartRole.Option` (a list box: nothing chosen is allowed, Up and Down move,
the pattern checks allow at most one option on): a click picks through `choice.Select(i, Pointer)`, and the model's shown entry
marks the row (`ValueChanged`), so a pick, the agent's or a change from outside marks it at once. The overload with
`out Headless.ChoiceModel` hands the model to a test or the agent bridge.

### Scroll lists (ScrollAreaModel, ScrollAreaView)

`KodeWindow.ScrollList(parent, height, out content)` (also MasterDetail's list and the drop-down's list) is a uGUI `ScrollRect`
that keeps the drag, the wheel, the scrollbar and the drawing (clamped, no inertia, a scrollbar that hides when the content
fits). Each carries a `Headless.ScrollAreaModel` (no Unity, tested in MechJebLibTest `ScrollAreaModelTests`) in a
`ScrollAreaView` component on the scroll view: `ScrollAreaView.ModelOf(scrollView)`. The model holds the content's and the
viewport's heights, the offset (from the content's top, down, clamped), the overflow rule (`Overflows`, `ScrollbarVisible`), the
wheel step (25 per notch) and `ScrollBy`, `SetOffset`, `SetFraction`, `Wheel` and `ScrollIntoView(top, height, ScrollAlign)`; its
parts are the viewport (a `Region`) and, while the content overflows, the scrollbar (a `Slider`). The view follows the ScrollRect
on its `onValueChanged` (which uGUI raises when the position or a size changes, never every frame) and moves the content when the
model's offset changes from outside; `ScrollAreaView.ScrollTo(rectTransform, align, source)` scrolls a row of the content into
view. Who made a change: a move in the frame the wheel turned over the list is the pointer's `Wheel`, one while the content is
dragged or the scrollbar is held (the view's begin/end drag handlers, and a watch on the scrollbar) is the pointer's `Drag`, and
any other, a layout's or a program's, is `Program`/`Programmatic`, even while the left button holds a slider elsewhere.
`VirtualList` keeps `VirtualListModel`, which shares the alignment rule (`ScrollAreaModel.AlignedOffset`).

A scroll list takes the width its window gives it: its rows' widths don't reach the window, so a long text in a row runs under the
next cell. `ScrollList(…, fitWidth: true)` makes the list ask for its rows' preferred width and the scrollbar's room (a
`ScrollFitWidth` layout element on the scroll view, read at each layout of the window), so the window widens to the rows. Give the
rows a width that stays the same whatever is shown (the Shortcuts window sets every name cell to the widest name, up to a cap,
past which a name ends in an ellipsis with its whole text in a tooltip), or the window's width follows a filter.

The agent bridge lists a scroll list only once the view names it: `ScrollAreaView.Expose(scrollView, "#key or text")` makes it a
`scroll` control that the agent scrolls (`scroll 40`, `scroll bottom`, see The agent bridge). Name a list the agent needs to
scroll (a long list whose rows it reads); the others stay out of the snapshot.

### Tabs

![](doc/Flat_Tabs.jpg)

One window, several pages: underlined tabs over one panel per page, with only the selected panel shown. Without get/set,
the window keeps the selection itself.

```csharp
IPart[] pages = w.Tabs(parent, new[] { "Guidance", "Settings", "Path" });
```

The tabs are `Segmented`'s `ChoiceModel` with `ItemRole = PartRole.Tab` (a tab list: exactly one tab on), and the pages follow
its shown entry (`ValueChanged`): a pick shows its page in the same frame, a change from outside at the next sync. The overload
with `out Headless.ChoiceModel` hands out the model.

The tab list and the page it shows are a `Headless.TabPanelModel` over that `ChoiceModel` (no Unity, tested in MechJebLibTest
`TabPanelModelTests`): `Page` is the shown page (-1 when the value is outside the pages), `PageChanged` says when it moved, and
the parts are the tab list's group and tabs plus the shown page's panel (a `Region` labelled by its tab). The window's own
selection, for tabs given no get/set, is a `Headless.TabIndex`. `Tabs(..., out Headless.TabPanelModel tabs, out Headless.ChoiceModel
model)` hands the model out; it is also the control's `CommitTarget.Model`, so the agent bridge reads the tabs' kind, items and
shown tab from it. Pages are made by the caller into the panels `Tabs` returns, all at once (a lazy page is a `LazyPanel`).

### Tables (TableModel, TableGrid)

A grid of rows × columns whose behaviour is `Headless.TableModel` (no Unity, tested in MechJebLibTest): Delta-V Stats'
stage stats and PSG Stages' columns. The owner gives the row count and a cell formatter, and optionally the source's version,
the highlighted row, each column's visibility and header by key, row keys and what hiding a column does:

```csharp
var model = new TableModel(() => h.Stages.Count, Format) { Label = "Stage stats", UnitMarkup = "<alpha=#80>" }
    .WithHighlight(CurrentRow)
    .WithColumnState(key => h.IsVisible((StageData)key), key => h.Header((StageData)key))
    .WithHide((key, source) => h.HideColumn((StageData)key));
model.AddColumn((int)StageData.VacDeltaV, h.Header(StageData.VacDeltaV));   // a content column: grows to its widest cell
var grid = new TableGrid(parent, model);
// in the window's refresh
model.Sync();   // pulls the shape, formats the visible cells into their buffers
grid.Draw();    // shows the shape, pushes changed cells, widens columns, paints the highlighted row

void Format(int row, int key, CharBuffer into, ref string unit)   // the value into the cell's buffer; the unit is a constant
{
    double v = h.Value((StageData)key, row, gee, out int decimals, out unit);
    into.Append(v, decimals);
}
```

- **Columns:** a key (the owner's id), a header, a unit, a tooltip, `Visible`, `Hideable`, and a width rule: `Fixed`
  (`Width`) or `Content` (as wide as its header and its widest cell so far, never narrower: it only grows, so changing values
  never lay the table out again; a new header fits it afresh).
- **Alignment:** `TableColumn.Alignment` places a column's header and cells: `Right` unless set (numbers, whose digits line
  up), `Left` for names and other text (leading spaces then show as an indent), or `Center`. Set it while the table is made:
  the grid reads it when it is built. A sortable left-aligned column shows its ▲ or ▼ at the header's right end.
- **Shape and values:** `ShapeVersion` changes with the row count, a column shown or hidden, or a header's text; the grid
  then shows or makes cells (a pool that only grows). Without a source version every sync formats the visible cells (live
  values); with one (`WithVersion`), only when it changes.
- **Cells:** each keeps its `Headless.CharBuffer` (CharText's formatting without Unity), so formatting allocates nothing;
  `TableGrid` pushes it with a `CharText` over the same buffer (`new CharText(tmp, buffer)`), only when it changed. A cell is
  its value, then, for a non-empty unit, `UnitMarkup` and the unit. A cell the formatter leaves empty shows nothing: TMP's
  `SetCharArray` ignores a length of 0, so `CharText.Commit` (every live label's, not only a table's) pushes an empty text as
  one zero-width space.
- **Highlighted row:** the owner's (the stage that burns now), drawn in the theme's accent.
- **Emphasised rows:** `WithEmphasis(row => …)` marks the owner's rows that are headings or totals; `TableGrid` draws them bold,
  and sizes the columns of such a table for bold text. The model reads them with the cells (`IsEmphasised(row)`, by shown row,
  so they follow a sort), and the copies write them as plain text. Don't write `<b>` into a cell instead: the copies would
  keep the tag and the column would be sized for its characters.
- **Hiding a column:** `TableGrid`'s header buttons call `model.Hide(column, Pointer)`, which asks the owner (`WithHide`); a
  column that isn't `Hideable` (the stage column) refuses.
- **Selection** (no modifier key): `model.Selection` toggles rows (kept by row key, `WithRowKeys`: a row that goes leaves it),
  selects a range of rows in the table's order or a cell range (anchor and focus cell). No table draws it (Delta-V Stats has
  no row check boxes): a host or an agent sets it, and the copies honour it.
- **Copies:** `model.CopyText(sb, headers)` writes the selected cells as shown, tab and newline separated; `model.CopyRows(sb)`
  the same, or every row when nothing is selected (the Copy button, which copies every row); `model.CopyMarkdown(sb)` those rows as a GitHub Markdown
  table (`Headless.MarkdownTable`: the headers, an alignment row from each column's `Alignment`, `---:`, `:---` or `:---:`, `|` written `\|`, a
  line break a space, units kept). A column with `Copied = false` (PSG Stages' buttons) and a hidden column are left out,
  and the rows are written in the model's order. `StageStatsTable.CopyButtons(parent,
  () => model)` adds Copy and Copy table as Markdown, each with a toast of the row count. The rule: a copy writes what the table draws, so
  a host whose lines are not its data's rows makes the model's rows its drawn lines (PSG Stages).
- **Sorting and column resize:** opt-in per column and per table ("Panels: resizable splits, sorting and column resize").
- **Hover cards and widths:** `TableGrid.RowCards((row, card) => …)` gives each row a hover card shared by its cells (Delta-V
  Stats' stage card), `RowHover` reports the row under the pointer, and `ResetWidths` lets the content columns shrink again.
  `TableModel.AnyHidden` is raised for every column hidden in any table (the agent bridge's feed).
- **Finding a grid:** `window.Root.GetComponentInChildren<TableGridHandle>().Grid` (a test, the agent bridge).

PSG Stages draws its own rows (stage rows with check boxes and buttons, a coast row, skipped stages): its headers, widths,
tooltips and the Spin and Min alt columns' visibility come from a `TableModel` with fixed columns, and its stage cells (name, Δv, time,
TWR) are that model's formatted cells. The model's rows are the table's lines top-down as drawn (`PsgTableRows.TopDown`, tested
in MechJebLibTest): the stage rows, the coast as its own line above its burn (after, during) or below it (before), a dedicated
coast in place of its engine-less row, and no other engine-less row. Guided, Full and Spin are formatted "yes"/"no" for the
copies (the table draws switches), and its Copy and Copy table as Markdown buttons write every line (it draws no row check
boxes).

### Several rows selected (SelectionSet, SelectionColumn)

`KodeKit/Headless/SelectionSet.cs` is a multi-selection of a list's rows without Unity (`SelectionSetTests`), drawn by
`KodeKit/SelectionColumn.cs` as a toggle column: a check box at the start of each row of a `VirtualList` of `ListRow`s.

```csharp
var selection = new SelectionSet<ItemKey>(() => items.Count, i => KeyOf(i));   // kept on the module: the host builds a new view on a rebuild
SelectionColumn.Add(w, list, selection, "#MechJeb_NewUI_SelectItem",            // a box per row, rows made later too,
    i => items[i].Name, "#MechJeb_NewUI_SelectRow");                           // each named after its row: "Select Apoapsis"
SelectionColumn.AllBox(w, row, selection, "#MechJeb_NewUI_SelectAll");          // every shown row, or none
// a button acting on the checked rows, as one commit of the list
target.Apply(direction, d => selection.MoveSelected(d, module.MoveItem), KodeWindow.Pointer);
target.Apply(n, _ => selection.RemoveSelected(module.RemoveItem, source), source);
```

- **Names:** each box is named after the row it is bound to (`rowName` through `rowFormat`), so an agent and the pattern
  checks tell the boxes apart; nothing is drawn for it. The name is made again only when the box's row
  changes, the list's data does (`VirtualList.BindVersion`: a reorder, a remove, a rename rebind rows that keep their index)
  or a language switch relabelled it: no garbage on a frame with no change.
- **Keys, not indexes:** a row keeps its check when rows above it come, go or move, on a rebind, a scroll of the virtual list and a
  rebuilt view; `Prune()` drops the keys of rows that are gone (the host calls it when its rows change). A list that can hold the
  same item twice keys a row by the item and its place among the equal rows (the window editor's `ItemKey`); `RemoveSelected`
  drops each key as it removes its row, so a check never passes to the other copy.
- **No key, no modifier:** a click toggles a box (`Toggle`, `Set`); there is no Shift range or Ctrl toggle (Design notes).
  `SelectRange` exists for a host or an agent.
- **A filter** (`ShowOnly(i => shown)`) hides rows without unchecking them; `SelectAll`, `SelectRange` and the actions take only
  shown rows, so a hidden row is never removed or moved unseen (`HiddenCount` counts them).
- **Actions:** `SelectedIndexes` (list order, not click order); `MoveSelected(±1, move)` moves the checked rows one place as blocks
  (a block at the end, or behind a checked row that stays, stays); `RemoveSelected(removeAt, source)` from the last row up. The
  host wraps each call in one commit of its list, so its undo stack takes the whole action back.
- **The box** is `w.SelectBox(parent, get, set, name, text)`: a check box that ticks at once (no fade) and whose commits are view state (no settings save, no
  undo entry), in a row that doesn't stretch, with no label unless given one; `VirtualList.ListRows` measures a row's wrapped
  text beside it.
- **Uses:** the custom window editor's contents list: a box per row and an All box over it; with rows checked, Remove, Move up and
  Move down act on them and say how many ("Remove (3)"), each one commit of the item list (its undo puts the items back);
  with none checked they act on the selected row. The checks live on the editor module (`itemChecks`: the host builds a new view on a rebuild), kept across rebuilds of the same window and emptied
  when another window is edited.
- **Per frame:** each box pulls its state once a frame (`IsSelected`: the row's key and a look-up in the few checked keys), no
  garbage; with nothing checked it returns at once.


### ActionBar

![](doc/Flat_Action_bar.jpg)

The bottom of a window, under a hairline: destructive actions on the left, the others on the right, the primary action
last. Used by the Maneuver Planner.

```csharp
KodeWindow.ActionBarRow bar = KodeWindow.ActionBar(parent);
bar.DangerPart("#MechJeb_Maneu_button3", RemoveAllNodes);
bar.NormalPart("#MechJeb_Maneu_button2", () => CreateNodes(true));
bar.PrimaryPart("#MechJeb_Maneu_button1", () => CreateNodes(false));
```

`bar.Model` is a `Headless.ToolbarModel` (no Unity, tested in MechJebLibTest `ToolbarModelTests`): the bar as a group, and
its buttons in the slots `danger`, `normal` and `primary` (`danger.0`, `primary.0`). Each button's label, enabled state
and visibility are read from the button itself, so whatever enables, hides or relabels it stays the truth; a hidden button
is not a part and a disabled one is Disabled. `Press` clicks a button through its own click path. The bar takes no key.
The buttons change outside the model, so `bar.Model.Sync()` reads them and moves `PartsVersion` (raising `PartsChanged`) when
one was added, shown, hidden, enabled, disabled or relabelled. `ActionBar(parent, window)` adds that `Sync` to the window's
syncs (one a frame: three delegate reads and a label hash per button, no allocation); with `ActionBar(parent)` the owner calls
it. A press syncs too. Reading `PartsVersion` reads nothing.

## Widgets

### Segmented (one choice out of several)

Each window shows the three styles, top to bottom: joined bar, underline tabs, wrapping pills.

| Classic | Flat | Glass |
|---|---|---|
| ![](doc/Classic_Segmented.jpg) | ![](doc/Flat_Segmented.jpg) | ![](doc/Glass_Segmented.jpg) |

One control for "exactly one of these", where a row of buttons or a set of check boxes would act as one choice.

**Which style:**

- **Tabs for navigation.** A navigation choice only changes what the window shows; picking one does nothing to the
  vessel or the settings.
- **Joined for the rest:** modes, settings and values.
- **Pills** stay in KodeKit but no MechJeb window uses them.

```csharp
w.Segmented(parent, modeKeys, () => (int)ss.mode, i => ss.mode = (Mode)i, ChoiceStyle.Tabs);   // navigation
w.Segmented(parent, labels, get, set);                                                          // Joined, the default
```

In the windows (Flat):

| SmartASS: mode as tabs | Waypoint Help: topics as tabs | Translatron: mode as a joined bar |
|---|---|---|
| ![](doc/Flat_window_SmartASS.jpg) | ![](doc/Flat_window_WaypointHelp.jpg) | ![](doc/Flat_window_Translatron.jpg) |

| Tabs (navigation) | Joined |
|---|---|
| SmartASS mode (OBT, SURF, TGT, ADV: it only switches which targets are shown), Waypoint Help topics, `Tabs()` pages | Translatron modes, attitude controller, Node Editor conics mode and step, Flight Recorder Downrange / Time, Maneuver Planner create / change, PSG coast location, Landing N/S and E/W, Delta-V display set (a saved column preset) |

The behaviour is `Headless.ChoiceModel` (tested in MechJebLibTest): what is selected, what a click or a key does, and
`ValueChanged`, which fires whenever the shown entry changes, by a pick or by the once-a-frame `Sync`, with the pick's source and reason. The bar repaints
on that event, so a click shows at once; a pick syncs the model itself, so `Sync` alone would never see it.

`SelectionGrid` (a row of buttons, the picked one tinted green) and `ArrowSelector` (`[<] entry [>]`, over a list whose count may
change) are `ChoiceModel`s too. The arrow selector's two buttons are `ChoiceModel.Step(-1 or 1, wrap, source)`: the held value is
clamped into the entries first, the step wraps past either end, and the setter runs even when the target is the entry already
picked. Built with a count function (`new ChoiceModel(() => count, get, set)`), its `Count` and parts follow the list. Its entries
are not drawn one by one, so `ItemLabel` names them by their number (`#2`). The names are asked once and kept while the count
stays; a sync that sees the count change asks them all again. The arrow selector's model syncs every frame, so its count and
value functions are read every frame (and at the build), not only on a click. A host still sees both as `grid` and `cycle` with no items (select by `#n`).

### Switch and SwitchRow

![](doc/Flat_Buttons_by_role.jpg)

An on/off switch: a pill track in the accent colour, with a knob that moves. `SwitchRow` puts the switch on the **left**
of its label, and a click on the label flips it too.

```csharp
w.SwitchRow(parent, "#MechJeb_NodeEd_checkbox1", () => core.Node.Autowarp, v => core.Node.Autowarp = v);
```

Its behaviour is a `Headless.ToggleModel` (see "Input widgets on models" below), as is the `CheckBox`'s.

### Switch3 (three positions)

A switch with a knob at the left, middle or right, for a setting that can follow something else: off, follow, on. The position's
name sits beside it, and a click on a third of the track moves the knob there. The right position takes the accent colour.
No MechJeb window uses it (the custom window's Compact choice is a `Segmented`); it stays as API.

```csharp
w.Switch3(row, new[] { "Off", "Follow", "On" }, () => mode, v => mode = v);
```

Its behaviour is a `Headless.Switch3Model`: a click on the knob's own third calls nothing.

### Stepper

![](doc/Flat_Stepper.jpg)

A value and its nudges as one control: `[−][value][+]`. − and + add ∓step(), ×10 with Right Shift or Left Alt held. With `repeat`, they
repeat while held. The step is a separate choice, made once (a "Step" segmented row) instead of a step field on every
axis. The buttons are at least a row high and wide.

Left Shift gives no ×10 on − and +. In the focused field, Up/Down are ×10 with either Shift or Alt, since the field's lock
keeps the keyboard from KSP; PageUp/PageDown are ×10 always. Either Alt gives ×10, but the texts name Left Alt (Design
notes). `Headless.StepperModel` holds that rule (`BigOnButton`, `BigOnKey`, `PressButton`, `Key` with `StepperModifiers`): the
widget reports the modifiers held and the model decides.

```csharp
w.Stepper(row, () => ed.prograde.Text, s => ed.prograde.Text = s, d => { ed.prograde = ed.prograde + d; ed.UpdateNodeFromFields(); },
    () => ed.progradeDelta, 70, () => ed.prograde.IsParsed, repeat: true);
```

Where: Node Editor axes and time shift, Rover heading and speed, Translatron speed, planner lead time, the Custom Window
Editor. Its field is
`FieldKind.Centred`: the value sits in the middle, between - and +, and in the middle of the box's height.

### Numbers: log sliders, range sliders and a stepper's scrub, wheel and percent (ValueScale, RangeSliderModel)

Item 39's group `numbers`. Every extension is opt-in: a slider or stepper that asks for none of them behaves as before, and no
MechJeb window uses them yet (Spike 199 draws them in a gallery).

![](doc/Flat_Numbers.jpg)

A linear and a log slider, a range slider (20 to 60, the gap 5) and a stepper with `.Scrub().Wheel().Percent()` (0.125 shown as 12.5%).

- **`ValueScale`** (`Headless/ValueScale.cs`): a value type that maps a value to a position 0..1 on a track and back
  (`ToUnit`, `FromUnit`), `Linear` or `Log` (equal ratio per distance; a log scale needs min above 0 and throws otherwise).
  It clamps, maps the ends exactly (a scale with equal ends gives 0 at or below them and 1 above), and allocates nothing.
  `Snap(v, step)` puts a value on a grid, `Move(v, amount)` moves it
  by an amount in the scale's own space: on a log scale a `Step`, a key amount and a `MinGap` are fractions of the track, so a
  key moves by an equal ratio (a log `Step` or `MinGap` above 1 throws at construction).
- **`SliderModel`** gains `Scale` (made with `ScaleKind.Log`), `LargeStep` (what PageUp/PageDown move by; 0 is ten keys' worth,
  as it was) and `Vertical` (its keys are Up/Down only). `w.Slider(p, get, set, min, max, label, ScaleKind.Log)` draws a log
  scale (the uGUI slider runs 0 to 1 along the track and the model maps it; the overload without a scale keeps its signature);
  another overload gives the model (`out SliderModel`).
- **`RangeSliderModel`** (`ValueModel<FloatRange>`, `FloatRange` is a `Low` and a `High`): the thumbs never cross and stay
  `MinGap` apart, a thumb that is moved stops at the other and never pushes it. `SetThumb(i, v, source)` moves one thumb,
  `Set(range, source)` both. `PickThumb(v)` names the thumb a press on the track moves (the nearer by position on the track;
  equal thumbs: the low one if the press is left of them, else the high one, except at `Max` (the low one) and at `Min` (the
  high one), where only that thumb has room to move; midway: the low one), `PressTrack` moves it. A thumb the gap stops lands on
  the step grid, rounded inward. A drag is `BeginDrag(thumb)` (refused while disabled or read-only), `SetThumb` (reason Drag), `EndDrag`: one commit. `ActiveThumb` is the thumb last dragged or keyed: `Key`
  (model only, as the slider's) moves it by a step (arrows; Up/Down when `Vertical`), `LargeStep` (PageUp/PageDown), to its limit
  (Home/End), and Tab hands the keys to the other thumb.
  `w.RangeSlider(p, get, set, min, max, step, minGap, label, scale, enabled)` (`enabled`: an optional `Func<bool>`) returns a `RangeSliderView` (its `Model`): one track, an
  indicator between two round thumbs. A press on the track picks the nearer thumb, a press on a thumb takes it (the pointer's
  offset from its centre is kept; when the two overlap on screen, the first move of the drag picks: left the low one, right the
  high one), one drag is one commit. The thumbs' `Highlighted` (the active one) and the pointer's press
  and hover come from the `range-thumb` style part (rules in every skin); the whole slider's `Disabled` dimming (alpha 0.5) from
  the root's `range-slider` part.
- **`StepperModel`** gains four opt-in extras and `w.Stepper(..., out StepperModel)` gives the model:
  `Scrub` (`BeginScrub`, `ScrubBy(pixels, modifiers, source)`, `EndScrub`: a step per `PixelsPerStep` (8) dragged, the leftover
  carried, one commit, reason Drag; ×10 with the big modifier of a button, Right Shift or Left Alt), `WheelSteps` (`WheelBy`: a
  step per whole tick (a touchpad's fractions add up; the leftover is dropped on a change of direction or of focus), only while `FocusedWhen` says the field has the keyboard, reason Step; off by default since the wheel over a
  window belongs to its scroll area), `SmallStep` (a tenth of a step with **Right Ctrl** held during a scrub or a wheel; Left Ctrl
  is KSP's throttle down and Left Alt is already the ×10 key) and `Percent` (the field shows and parses `value × 100` with a "%",
  typed text read by MechJebLib's comma rule ("12,5" is 12.5%); the model's value and step stay fractions). The view's `StepperViews` extensions turn them on: `.Scrub()` makes the label
  before the stepper a drag area (underlined under the pointer: KSP has no horizontal resize cursor), `.Wheel()` and `.Percent()`.
  The scrub area is the stepper's `scrub` part (Slider role, present only while `Scrub` is on, Grabbed while scrubbing).

```csharp
w.Slider(row, () => s.freq, v => s.freq = v, 1, 1000000, "Frequency", ScaleKind.Log);
RangeSliderView band = w.RangeSlider(row, () => new FloatRange(s.lo, s.hi), r => { s.lo = r.Low; s.hi = r.High; }, 0, 100, step: 1, minGap: 5, label: "Band");
w.Label(row, "Gain");
w.Stepper(row, () => s.gain.Text, t => s.gain.Text = t, d => s.gain.Add(d), () => 0.01, 70, null, false, null, out StepperModel gain).Scrub().Wheel().Percent();
```

The keys of both sliders are the models' only (a slider has no field or popup to give it a keyboard scope), as `SliderModel`'s are.
Later use: a log scale for MechJeb's thrust or distance sliders.

### Filter and type-to-jump (FuzzyFilter, TypeaheadModel)

Two Unity-free models in `KodeKit/Headless/` for long lists, tested in MechJebLibTest:

- **`FuzzyMatcher` / `FuzzyFilter`**: type letters, keep the items that hold them in order (ignoring case and the query's spaces),
  best first. Bonuses for a prefix, a word start (after a space or symbol, or at a lower-to-upper case change as in
  `TimeToApoapsis`) and consecutive letters; a gap costs. Each item has a label (the localized text shown) and a key (its
  English name, from the info item's token), and matches by either. The order is stable: score, then the shorter text, then the
  item's own position. An empty query lists every item in its own order. `Apply(query)` reuses its lists, but on Mono (KSP's
  runtime) a ranked query allocates in `List.Sort`, which makes a delegate from the comparer on each call (128 B on CI's
  Mono): a filter runs on a keystroke, never per frame. `Highlight` gives the matched ranges of a label.
- **`TypeaheadModel`**: `Type(char, now, count, label, current, key)` returns the index to focus: the first entry starting with
  what was typed, a repeated letter stepping through those with that letter, a pause longer than `Timeout` starting over. The time
  is the caller's. The drop-down draws it (`ComboModel`, below), through `ListTypeahead` ("Composition: the shared
  primitives"), which joins it and a `FuzzyFilter` to a list's highlight.

The first use is the Custom Window Editor's item list: a filter field above it, over a virtual list (below) whose rows are the
filter's results by rank. A keystroke calls `FuzzyFilter.Apply`, sets the list's count to the results', scrolls it to the top and
binds the rows in view again; no row is made. The field is `EditFields.Field` like any other. An item's English key is
`FuzzyKeys.FromToken(item.name)` (`#MechJeb_Altitude_ASL` gives `Altitude_ASL`).

```csharp
registryFilter = new FuzzyFilter(labels, englishKeys);
registryList = VirtualList.ListRows(w, r, 160, registryFilter.Results.Count,
    rank => items[registryFilter.Results[rank].Index].localizedDescription, rank => ed.AddItem(items[registryFilter.Results[rank].Index]));
EditFields.Field(w, row, () => text, s =>
{
    text = s;
    if (!registryFilter.Apply(text)) return;
    registryList.SetCount(registryFilter.Results.Count);
    registryList.ScrollTo(0, ScrollAlign.Start);
    registryList.Rebind();
}, 150);
```

### VirtualList (long lists build only their visible rows)

`VirtualListModel` (`KodeKit/Headless/`, tested in MechJebLibTest) holds a list's geometry without Unity: the count, one row
height (or, after `SetRowHeights(i => h)`, each row's own, asked again only when the count changes or on `RefreshHeights`), the
spacing, the viewport's height and the scroll offset. From them it gives the visible rows, the rendered ones (the
visible plus `Overscan`, 2, on each side), the content's height, `IndexAt(y)`, `RowTop(i)` and `PoolSize`, the rows enough for
any offset (those that fit, one more, and the overscan). `ScrollTo(index, Start | Center | End | Nearest)` clamps to the list. One
row can be taller (`SetExpanded(index, extra)`): an editor under the selected row. A change of the count, a height, the spacing,
the viewport or the expanded row keeps the first visible row where it was in the view; `Inserted`/`Removed` move that anchor with
its row.

`VirtualList<TRow>` (`KodeKit/VirtualList.cs`) draws it: a scroll list that looks like `KodeWindow.ScrollList` (same backdrop,
scrollbar, wheel speed, height), whose content has no layout group. It makes `PoolSize` rows with the host's `create`, places
each by hand at `RowTop(i)` (anchored to the content's top, full width, `HeightOf(i)` high) and calls the host's `bind(row, i)`
when a scroll brings index `i` into that row (row `i` lives in slot `i % PoolSize`, so no two rendered rows share one).

- Each row is a layout root: its own text change relayouts that row only, and nothing in the list relayouts the window.
- The row height is the preferred height of a row bound to index 0, measured once the list has a width (its window's first
  layout, in the build's own frame) and again after a restyle or a width change; the UI scale only scales the canvas. With
  `SetRowHeights((i, width) => h)` each row gets its own height at that width instead.
- A row's index changes as it scrolls: a click handler asks `list.IndexOf(row)`, never captures an index.
- A host with live rows (the waypoints' distances) writes only `RenderFirst..RenderLast`, through `list.RowAt(i)`.
- `VirtualList.ListRows(w, parent, height, count, text, click)` is the common case: `KodeWindow.ListRow`s whose text wraps as
  in a `ScrollList`, each row as high as its text at the list's width (`TextMeasure` once per text, cached until a restyle or a
  width change): a long label takes two lines, a label with a fallback-font glyph (Δ) its taller line.
  `EmptyLabel("#key")` shows a note while the list is empty.
- `SetCount`, `Rebind` (same count, other data), `ScrollTo`, `SetOffset` and `SetExpanded` are public, for the program, keys
  and the agent bridge.

Where: the Custom Window Editor's item list (63 rows for the Vessel category: about 13 built), the Waypoints window's list (any
number of waypoints: about 14 rows built and written each frame; the selected waypoint's edit panel is the expanded row's
extra height, placed under its button).

```csharp
wpList = new VirtualList<WpRow>(w, page, 300, 0, CreateRow, row => row.Item.rectTransform, BindRow, 2);
// per frame: wpList.SetCount(n); for (int i = wpList.Model.RenderFirst; i <= wpList.Model.RenderLast; i++) Fill(wpList.RowAt(i), i);
```

### Toasts

Short notices in a corner of the windows' canvas (`Toasts.Corner`, bottom right by default): `Toasts.Show("#key or text", ToastSeverity.Success)`, from any
UI code on the main thread. For feedback that a click leaves nowhere else to show: a copy done, a window deleted, defaults
restored. Their behaviour is in `Headless/ToastQueue.cs` (tested in `ToastQueueTests`); `KodeKit/Toasts.cs` draws it:
- at most four are visible, the rest wait in order (at most 32: past that the oldest waiting one is dropped); the same text and severity shown again is counted (a "×3" badge), not
  stacked, and gets its full time again;
- each severity has its own duration (Info 4 s, Success 3 s, Warning 6 s, Error 8 s; `Toasts.Queue.SetDuration`, 0 keeps
  the toast until a click), and the time starts when
  the toast becomes visible; `Toasts.Show(text, severity, sticky: true)` keeps that one toast until it is clicked, whatever its
  severity, and shows the windows' close cross on it (a sticky repeat counts only a sticky toast). A text the player must read or act on, or one too
  long for a few seconds, is a message dialog instead (Dialogs, below);
- the pointer over any toast stops all timers; a click dismisses the toast, and the host counts the pointer over a toast as
  over a window (`Toasts.PointerOver`), so MechJeb's click-through lock keeps that click from the part or map under it;
- the stack's update runs only while a toast is on screen or waiting; a scene change dismisses every toast; the toasts draw
  under a dialog (Overlays, below);
- the colour strip is the theme's Good, Warn and Bad (Info: Dim), the panel is the theme's Tooltip look, and the
  stack follows the canvas scale;
- each toast is logged (`[MechJeb2.UI] toast (Success): ...`), and `Toasts.Queue.Posted` / `Closed` are there for the agent
  bridge.

The rows are made once and reused: a frame with no change allocates nothing. KSP's `ScreenMessages` are not replaced by this:
the in-flight notices keep using them.

### Drag to reorder and transfer (ReorderModel, TransferModel, AutoScrollModel, ListDrag)

Three Unity-free models in `KodeKit/Headless/`, tested in MechJebLibTest, work on a `VirtualListModel`'s geometry:

- `ListDrop.GapAt(list, y)`: the gap under the pointer, 0 (above the first row) to `Count` (below the last); a row's upper half is
  the gap above it, its lower half (and the spacing under it) the gap below. `ListDrop.IndicatorY(list, gap)` places the line.
- `ReorderModel(() => count, (from, to) => move)`: `Begin(row)`, `Over(gap)` / `OverAt(list, y)` / `Outside()`, then `Drop()` or
  `Cancel()`. Nothing moves before the drop; the two gaps around the dragged row are no move (no indicator); a release outside
  the list drops nothing. `IsFixed(i)` marks rows that can't be dragged and keep their index (the gap stops beside them).
  `Move(from, to, source)` and `MoveBy(row, ±1, source)` are the same move without a drag: the Move up/down buttons and the
  agent bridge call them.
- `TransferModel(() => sourceCount, () => targetCount, (row, at) => insert, mode, row => remove)`: a drag from one list into
  another, `Allow(row)` refusing rows, `Copy` (the source keeps the row) or `Move` (insert, then remove from the source).
  `Transfer(row, at, source)` is the same without a drag (a click adds at the end).
- `AutoScrollModel`: the pointer within `Edge` (24) of the viewport's top or bottom, or past it, scrolls at 60 to 600 units a
  second (with the square of the depth into the zone), after `Delay` (0.15 s) in the zone, each step capped at `MaxStep` (0.1 s).

`KodeWindow.ReorderRows(list, reorder, i => label)` and `KodeWindow.TransferRows(source, target, transfer, i => label)`, called on
the lists' parts, have a `ListDrag` (`KodeKit/ListDrag.cs`) draw them on `VirtualList`s (any row type, through `IVirtualList`): a drag handler on each row of the
source (rows made later get one too, `RowCreated`), an accent line in the target's content at the gap, a label of the dragged
row by the pointer, and auto-scroll while the pointer is over the target's column near or past (40 units) its ends.

- A row is the nearest `IDragHandler` under the pointer (a drag goes to the nearest handler up from the hit), so a drag
  from a row moves neither the window nor the list (the source list included: a drag on it doesn't scroll it); the wheel
  and the scrollbar still scroll it. Only the left button drags, and a drag isn't a click (`eligibleForClick` is cleared when
  it starts).
- Once it starts, the drag's `pointerDrag` is an empty object of the list (`ListDragCatcher`), so a row recycled out of the
  pool mid-drag doesn't lose its events. Only the end event drops; a drag uGUI lets go of without one, the game losing the
  focus, or the list changing under the drag (the host calls `Cancel`) ends it without a drop.
- The pointer is read every frame (uGUI sends `OnDrag` only on movement), so the indicator follows an auto-scroll.
- No keys (Design notes): keyboard moves are left to the bridge's calls on the models, and a release outside the list
  cancels.
- A host applies a drop in one call (its `move`/`insert`), then tells the list: `list.Removed(from, 1); list.Inserted(to, 1)` or
  `list.Inserted(at, 1)`, which keep the view where it was and bind the rows again.

Where: the Custom Window Editor. The window's items are a `VirtualList` with drag to reorder (the Move up/Move down buttons
stay, through `ReorderModel.MoveBy`), and the registry's rows drag into it (a copy; a click still adds at the end). Each drop is
one call of `MechJebModuleCustomWindowEditor.MoveItem` or `AddItem(item, at)`, the step an undo stack takes back.

```csharp
reorder = new ReorderModel(() => edited.items.Count, (from, to) => { ed.MoveItem(from, to); list.Removed(from, 1); list.Inserted(to, 1); });
KodeWindow.ReorderRows(node, reorder, i => edited.items[i].ListName);       // node: the list's part, from VirtualList.ListRows(…, out node)
KodeWindow.TransferRows(registryNode, node, transfer, i => names[i]);       // rows of one list dropped in another
KodeWindow.CardsOnRows(node, (i, card) => FillCard(card, items[i])); // a hover card on each row, of what it holds then
```

A view declares these on the list's part, the same in every window: the call puts a `NodeBehaviour` (`ReorderDrag`,
`TransferDrag`, `RowCards`; `KodeKit/Headless/NodeBehaviours.cs`) on the list's node, and the renderer attaches the pointer's side
(`SpecGestures`). The `ReorderDrag` or `TransferDrag` returned tells `Dragging` and takes `Cancel()`; `ListDrag.Of(drag)` is what draws
it (null in a headless window). `ListDrag.ForReorder` and `ForTransfer` attach one to a list drawn by hand (a `TreeList`'s).

### Trees (TreeCollection, TreeReorder, TreeList)

`TreeCollection<T>` (`KodeKit/Headless/TreeCollection.cs`, Unity-free, tested in MechJebLibTest) holds nodes with a key, a label,
an optional search key (an English name) and a value, added parent first (`Add`, `AddBranch` for a branch that may stay empty).
Its state (open branches, checks, the branches open before a search) is kept by key in a `TreeState`, so a tree built again with
the same keys and state (a view rebuilt) keeps it.

- `VisibleRows`: the roots and, under each open branch, its children, depth first; each `TreeRow` has its node, depth, whether it
  can fold (`Expandable`: a branch with a visible child) and whether it is open. A closed ancestor hides its descendants. Its
  count is the virtual list's count; it is rebuilt only after a change (`Version`).
- `Open`, `Close`, `Toggle` (one branch), `OpenAll`, `CloseAll`, `Reveal(key)` (its ancestors).
- `Find(query)`: the leaves are matched (label, then search key, with `FuzzyMatcher`); only matching leaves stay visible, every
  branch with a match opens and every other branch closes (still listed, nothing to open). `Find("")` ends the search: every
  leaf back, the branches open before it open again. `MatchCount` per node after `UpdateCounts`.
- `Check(key, on)` sets a node and its descendants; `StateOf(key)` is `All`, `Some` or `None` for a branch from its leaves.
- `MoveChild(parent, from, to)` reorders siblings (a branch with its subtree). `TreeReorder<T>` wraps a `ReorderModel` over the
  visible rows that moves a row among its siblings only (the rows of other parents are fixed rows; no reorder during a search):
  hand its `Model` to `ListDrag.ForReorder`. No MechJeb window uses the check API or the reorder. `TreeList` draws neither
  unless asked: `.Checks()` and `.Reorder()` (see "Trees: checks, drag, breadcrumb, file picker and node canvas").
- The common shape. `TreeCollection` is `IPartProps`: a `tree` and a `node.<key>` tree item per visible row (Expanded while open,
  On or Mixed by its check); `Press` on a row that can fold folds it (`ItemPress`). Folds and checks have overloads taking a
  source (and a reason): `Open`, `Close`, `Toggle`, `Check`, `ToggleCheck`; the ones without are the program's. `OpenChanged`
  (key, `OpenChange`), `CheckChanged` (key, `ValueChange<CheckState>` of the node asked), `LastSource`, `LastReason`,
  `PartsChanged`/`PartsVersion` (= `Version`). It has no `Value` or `Enabled`, so it is not in `ValueModels`. `TreeReorder`
  has `ValueChanged` (node, `ValueChange<int>` of its sibling index), `LastSource`, `LastReason` beside `Moved`, and
  `Move(row, to, source, reason)`; a drop's reason is `Drag`, a direct `Model.Move` or `MoveBy` has `ChangeReasons.Of(source)`
  (`ReorderModel.LastReason`). It describes no part (a gesture).
- Order of a tree change: the state first (open set, `Version`, row list, `LastSource`, `LastReason`), then `OpenChanged` (one per
  branch) or `CheckChanged`, then `PartsChanged`: a handler of any of them reads the final tree. `OpenChanged` reports every
  branch whose open state changed, through `CloseAll` and a search's folding too (the program's: a search opens the branches with
  a match and closes the others, and its end opens again those open before it), so a mirror of the open branches stays exact. `CloseAll` sets `LastSource` and
  `LastReason` (the program's); a search does not, it is neither a fold nor a check. `TreeList.Fold` reports `Pointer`.

`new TreeList<T>(w, parent, height, tree, row => text, (node, row) => leafClick)` (`KodeKit/TreeList.cs`) draws the visible rows
on a `VirtualList<UIButton>` of ListRows (`List`): each indented by its depth, a branch with a fold chevron (down: open, right:
closed) and its label in the header colour, a leaf lined up with its parent's text. A click on a branch folds it (`Fold(row)`:
the rows under it inserted or removed below it, the rows in view stay put); a click on a leaf calls `leafClick`. `Find(query)`
or the model's `Find` then `Refresh(true)` shows a search from the top; while a search matches nothing the list has no row
(its `EmptyLabel` shows). The list follows the model's `Version` once a frame, so an agent's `Toggle` shows. No keys fold or
move rows (Design notes). Rows are measured at the width their indent leaves. KodeUI has no tree widget (Design notes).

Where: the Custom Window Editor's registry. Its category drop-down has "All" first: every info item as a tree by category
(`MechJebModuleCustomWindowEditor.itemCategoryAll`, saved; the open branches in `itemTreeState`, kept across the view's
rebuilds); a branch's label holds its item count (its matches during a search). The filter field searches the tree. A click on
an item adds it at the end and a drag transfers it into the window's list (`TransferModel.Allow` refuses branch rows). The
other categories are the flat filtered list.

```csharp
var tree = new TreeCollection<InfoItem>(state);
tree.AddBranch("category:Orbit", "Orbit");
tree.Add(item.id, item.localizedDescription, item, "category:Orbit", FuzzyKeys.FromToken(item.name));
var view = new TreeList<InfoItem>(w, r, 160, tree, row => row.Node.Label, (node, row) => transfer.Transfer(row, count, ChangeSource.Pointer));
filterChanged = q => view.Find(q);
```

### Chip

An on/off pill with an optional colour dot: filled when on, outlined and dim when off. Used by the Flight Recorder's and
the PSG Solution graph's legends. Shown in the Flow wrap screenshot. Its behaviour is a `Headless.ToggleModel` of kind `Chip` (one part, a button that is On while on): a click flips the value as it is now, the pill's On look and the dot follow the model the same frame.

### Badge and StatusBar

![](doc/Flat_Status_bars_and_badges.jpg)

A badge (`w.Badge(parent, text, tone)`) is a small upper-case pill of text in a fixed tone's colour, as tall as its text and a
pixel above and below, the text centred: a layout element of a higher priority sets its height over the pill image's (a sliced
sprite asks for its two ends, 20 px), and the pill's ends are drawn at half that height (`pixelsPerUnitMultiplier`), so a row of
badges is no taller than a line of text. A status bar is a strip
across the window, with a coloured edge, a tint of the same colour, and any rows inside it; it reads its tone every frame.

- **At the bottom**, it says who is in control. SmartASS, SmartRcs and Translatron keep their body in view, greyed and
  inert, with an "AUTO" badge and the controlling module's name (`GuidanceUi.AutoBar`). Also used for the landing,
  docking, ascent and autostage status.
- **At the top**, it lists what is wrong. The Docking Autopilot's three setup problems go in one bar at the top.
- Warnings: PSG Qα limit, planner operation errors, differential throttle, "CONTROL DISABLED".

```csharp
IPart bar = w.StatusBar(parent, () => KodeWindow.Tone.Warn);
w.Visible(GuidanceUi.Wrapped(bar, "#MechJeb_Docking_label2"), () => noDockingPortControl);
```

The tone and its change rule are in a Unity-free `Headless.StatusModel` (tests: `StatusModelTests`), also used by `ToneText`.
The bar's `KodeWindow.StatusBarView` component holds it (`.Model`, for tests; the agent bridge does not read it). The window's sync calls
`Sync(tone)` every frame with the tone it reads, and only when it differs does the model keep it, raise `Changed` (the view draws the edge and tint again) and move
`PartsVersion`; otherwise it does nothing and allocates nothing. Its one part is a `Status` (labelled with `Label`, null for a
bar made by `StatusBar`; Invalid while the tone is `Bad`). `KodeWindow.Tone`'s members are defined from `StatusTone`'s, so the two cannot drift.

### Meter (a value on a scale: GaugeModel)

A value against a scale and optional low, high and optimum points, drawn as a filled bar: ui-sdk's `gauge`, with HTML's
`meter` rules in a Unity-free `Headless.GaugeModel`. `w.Meter(parent, label, model, template)` draws label, bar and value.

- **The model** reads the value and each bound through a delegate at each `Sync` (a setting moves them): min 0 and max 1
  without one; a scale that isn't finite or whose max isn't above its min has no scale; a value that isn't finite draws empty
  and the text says "n/a" (`Available` false). A value off the scale is clamped for the bar and kept in the text. A missing low
  or high bound is the min or the max (no mark drawn); a low bound above the high bound degrades to a plain bar (no zones). The
  zone is Low under the low bound, High over the high bound, Mid between (bounds included). The optimum rates the zones as HTML
  does: inside the bounds, Mid is good and the ends fair; under the low bound, Low good, Mid fair, High poor; over the high
  bound, the reverse; no optimum, no rating (plain).
- **The bar:** the fill's colour is the rating's (good, warn, bad; a plain bar the accent), marks at the bounds given, and the
  value as text in the model's `Format` (MechJeb's formatters on a `CharBuffer`). A fair or poor value also says its zone in
  words ("95 % high"), so colour is never the only sign. The tooltip is the model's sentence (`Describe`).
- **Per frame:** a hidden meter isn't read at all (one `activeInHierarchy` check); a shown one calls `model.Sync()` and writes
  the fill, the marks and the text (`CharText`, no string) only when they changed: no garbage. The meter owns the model's
  `Sync`; the bridge and tests read the model as drawn.
- **The words** (`KodeWindow.MeterWords`) are the `#MechJeb_NewUI_Meter_*` keys, read raw (their `<<1>>` kept) and again after
  a language switch; `Headless.GaugeWords.Fill` puts the numbers in.
- **The bridge** lists a shown meter as kind `meter` (ref `w3.m<n>`): its label, its sentence as the value ("Throttle: 95 % on
  0 % to 100 %, low under 40 %, high over 80 %: high, fair"), the scale as `range`, `invalid` with no value, and no action.
- **In MechJeb:** Utilities' throttle and acceleration, under the throttle limits, only with Settings > Windows > "Show throttle
  and acceleration meters" on (off by default). They only draw: nothing feeds back into the limiter. Utilities puts them in a
  property grid, `PropertyGrid.Meter(label, model, template)`, so the bars of several meters line up.

```csharp
var throttle = new Headless.GaugeModel(() => vessel.ctrlState.mainThrottle, null, null, MinThrottle, MaxThrottle, Optimum,
    (b, v) => b.Append(v * 100, 0).Append(" %"));
w.Meter(box, "#MechJeb_NewUI_MeterThrottle", throttle, "100 % high");
```

### Buttons by role

`ButtonRole.Normal`, `Primary` (the main action), `Danger` (destructive) and `Selected` (a chosen option). Each role has
its own style in Flat, Glass and ZTheme. Classic tints the stock button for each role. Use `w.BindRole(button, () => role)`
for a role that follows a state, such as a state button that turns Selected while its mode is on.

A fixed role is `Button(..., role)` or `KodeWindow.Role(button, role)`.

```csharp
KodeWindow.Button(parent, "#MechJeb_NodeEd_button6", () => core.Node.Abort(), ButtonRole.Danger, true);
```

### Text colours (tones)

`KodeWindow.Tone` is Normal, Good (green), Warn (yellow), Bad (red), Dim or Caution (orange). The skin paints it: a toned text is the
style part `tone-text` (`button-tone-text` for a button's label, whose Normal is the button's text colour), a status bar `status` and
`status-edge`, a badge `badge`, and each tone is that part's variant (`StyleParts.Toned`: `tone-text.good`…), coloured from the
theme's `Good`, `Warn`, `Bad`, `Dim` and `Caution`. All in the window's own theme. `KodeWindow.TonePart(text, tone)` gives a text of
your own its part; its `OwnText` is a colour of the text's own (data) over the tone's.

```csharp
w.ToneText(label, () => engaged ? Tone.Good : Tone.Normal);        // follows a state, set when it changes
w.ToneText(buttonLabel, () => tone(), true);                        // Normal is the button's text colour
KodeWindow.ToneText(note, Tone.Dim);                                // fixed: restyled with the theme, no binding
w.Toggle(parent, "#key", get, set, () => tone());                   // a toggle whose label follows a state
```

### Live text and visibility

`w.BoundLabel(parent, template, () => text)` is a label that changes, in a cell sized from the template, so the text
never moves the layout. `w.Visible(label, ...)` and `w.Visible(toggle, ...)` show or hide a live label's cell or a toggle's
whole row (`KodeWindow.CellOf`, `KodeWindow.RowOf`).

A live text with no fixed length (an autopilot's status) ends in an ellipsis when it is wider than its cell.
`w.Wrap(w.BoundLabel(parent, () => status, true))` wraps it instead, and the cell grows to the lines it needs. The text
is measured only when it or the cell's width changes, and the layout moves only when the line count does.

### Header and Rule

`KodeWindow.Header(parent, text)` is a small, upper-case, bold header in the theme's header colour. A trailing colon is
dropped ("Mode:" becomes "MODE"). Headers are hidden when the **Section headers** setting is off, unless `always`.
`KodeWindow.Rule(parent)` is a hairline in the theme's rule colour.

### Buttons (Button, IconButton, HeaderButton, RepeatButton, ListRow: ButtonModel, PressFlash, HoldRepeat)

Every `Button`, `IconButton`, `HeaderButton`, `RepeatButton` and `ListRow` has a `Headless.ButtonModel` (the overloads with an
`out` model give it; a `ListRow`'s is also on its `ButtonPart`). The button's `onClick` calls `ButtonModel.Activate(Pointer)`,
which raises `Pressed` (the view reports the press to the window's action observers, with the source) and then runs the action;
`ClickFlash` is a second `onClick` listener, so the order is report, action, flash. `Press` (the part's intent) does the
same under its source (`CommitPath.As`, so what the action commits reports that source) but refuses while the button is
disabled and starts no flash; on a repeat button it is one press and release of the hold (the hold's action once, in its
group, the hold ended even when the action throws), refused while a player holds the button. The flash's timing is `PressFlash` (0.35 s, a re-trigger restarts it and keeps
the captured colour; `ClickFlash` keeps the colours). A repeat button's `RepeatTrigger` runs a `HoldRepeat`: the press runs the
action at once, repeats come every 0.2 s measured from the frame that ran the last one, under the press's source, and the hold
is one commit when it has a `Group`; its part is `Pressed` while held. `ListRow`'s selected state is `ButtonModel.SetSelected`
(the bar and the row's `On` follow it; the part is `On`); the command palette draws its own rows' bars. A button's `Disabled`
part flag is read from its Selectable when the parts are read, not every frame.

### Folding sections (Section, Group, LazyPanel: FoldModel, LazyBuild)

`w.Section(parent, title, open, key)` and `w.Group(parent, title, open)` draw a chevron header over a panel they show or hide
(a `Group` with the Section headers setting off is a plain panel, with no header).
The open state is a `Headless.FoldModel` per section, over the session's `Disclosure<string>` (`remembersClosed`: a section
folded or opened once keeps that in a window made again, whatever its default; the key is the title, or the window and title
for `Group`). A click on the header, the bridge's `Disclosure.Flip` and an agent's press all call `FoldModel.Toggle`; the view
follows the model's `Changed` (it shows or hides the panel and turns the chevron) and never reads its own objects to learn the
state; every change through the model is reported to the window's action observers as a "fold" with the change's source.
`KodeWindow.Disclosure.Model` is the model (its `Open` reads it).

The parts (`IPartProps`): the header (a button, Expanded while open; its press toggles) and the panel (a `Region`, there only
while open). `Describe` is derived from them.

A section made with a build callback (`w.Section(parent, title, open, build)`) and a `w.LazyPanel(parent, visible, build)` make
their contents the first time they are shown, once: `Headless.LazyBuild.Take(shown)` is that rule (the view asks it in the
window's first sync, and at once when the panel is already on screen).

A summary (`w.Section(parent, title, open, build, key, summary)`) ends the header in one line of what the section holds, read
while it is folded (the payload fairings chosen, in the autostage settings). It is a bound label after the title: the title
keeps its width, the line takes the rest of the header's and never widens the window, and a longer text is cut with "…". A
click on it folds or unfolds, as on the title. Its getter is called every frame: return cached strings. The fold's model and
parts are unchanged.

### Title bar icons

![](doc/Flat_Title_bar_icons.jpg)

The title sits on the left and the close button is an X icon. `w.TitleIcon(sprite, tooltip, onClick)`
adds a flat icon before it. The custom info windows use `Sprites.Edit` and `Sprites.Copy` instead of their "E" and "C"
letters. Each icon with a tooltip is also an entry of the title's context menu (a right-click on the title), named by
its tooltip, with Close last (Context menus, below).

`w.TitleButton(text, onClick)` is the same flat button with a short text ("?"). Setting its `StyledPart.Part` to
`StyleParts.TitleBox` frames the text in a thin box (MechJeb's place button: the screen's number, or W, in a 16:9 box, as tall as the
close button, its width set by the view in a `KodeWindow.Styled` restyle after the button's own).

### Graphs: pan and zoom (`LineGraph.View`)

A `LineGraph`'s X axis is a `KodeKit.Headless.ViewportModel` (`graph.View`): the window of the data the plot shows, with
no Unity type, tested in MechJebLibTest (`ViewportModelTests`). One model is one axis; the graphs zoom X only, since each
of their series has its own Y range and unit.

- The host gives it the data's range, `View.SetData(min, max)`, and the span its own scale controls pick,
  `View.SetDefaultSpan(span)` (the Flight Recorder: the plot's width times its scale per pixel; the PSG Solution window:
  the plan over 2^Zoom). Until the user zooms, the span follows that default.
- Over the plot, the wheel zooms about the pointer (1.25 a notch), a left drag pans (the value grabbed stays under the
  pointer, and the drag doesn't move the window), a double-click resets to the default span. `ViewportInput`, an
  invisible raycast area under the series, takes these events.
- The scrollbar and the follow toggle under the plot are views of the same model (`ScrollValue`, `ScrollSize`, `Follow`).
- Refresh the graph when `graph.ViewMoved` (a pan, zoom or reset: `View.MoveVersion`): after such a move every series mesh
  is rebuilt in the next frame; when only the data grew (`View.Version`), one series a frame. `Follow` alone bumps neither.
- Series added with `AddSeries` are read through a `WindowedSource`, which adds a point interpolated on each edge of the
  window, so a zoomed line reaches the plot's edges.
- A view that is rebuilt (a new plot height, a skin, a language) keeps the zoom by passing the same model to the new
  `LineGraph` (`LineGraph.On(..., view: view)`; the two windows keep theirs per module).
- Keys: the model has `Key(ViewportKey)` (pan, zoom, Home/End, reset) for the agent bridge and tests; no key is routed
  from the game (Design notes).
- `ToFraction`/`FromFraction` map data to the plot's 0..1, and `Show(from, to)` zooms to a range (a burn): the range picker
  and the timeline below use them.

### 3D figures: turn, tilt and zoom (`OrbitModel`, `OrbitInput`)

A figure drawn by a camera that orbits a target (the Topographic Map) keeps the camera's place in a
`KodeKit.Headless.OrbitModel`: an `OrbitView` (yaw, pitch, zoom factor), with no Unity type, tested in MechJebLibTest
(`OrbitModelTests`). Its rules are in its summary: the yaw wraps, the pitch and zoom are held to the limits given to its
constructor, and the wheel and zoom keys also to the host's `ZoomLimits` at the view.

- `OrbitInput.Add(figure, model)` puts the pointer on the figure's raycast target: a left drag turns and tilts (the ground
  follows the pointer), the wheel zooms, a double-click goes back to `Home`. It takes the drag, so the window doesn't move.
- A click (a press and release with no drag, not the second of a double-click) raises `Clicked(u, v, source)`, (u, v) the
  point as fractions of the figure from its bottom-left corner, and changes no view: what it does is the host's (the Map
  window picks a position there). `OrbitInput.PointerOver` says whether the pointer is over the figure, for a host that follows it.
- View state, as a graph's pan and zoom: no commit. A host that keeps the view (a module's settings, as the window's size)
  does so in `ValueChanged`, and sets a view read again with `Set(view, ChangeSource.Program)`.
- Keys: `Key(PartKey)` turns (Left, Right), tilts (Up, Down), zooms (PageUp, PageDown) and goes home (Home) for the agent
  bridge and tests; no key is routed from the game (Design notes).
- The figure is a node of its window's description: a canvas, as a graph's plot, with the model on it.
  `OrbitInput.On(parent, model, draw, out figure)` records it, has `draw` build the figure and puts the pointer on it. What is drawn
  in a canvas is no node, so buttons laid over it are drawn beside it, then their object is moved over it (the Map window's).
- The agent bridge lists each `OrbitInput` as an "orbit" control, its value "yaw pitch zoom", with the verbs `set`, `drag`,
  `wheel`, `key`, `reset` and `click <u> <v>`: the model's own agent surface (`IAgentControl`).

### A figure's size in steps (`ZoomStepsModel`)

A size chosen among steps, automatically by the host or by hand (the Topographic Map's 25 to 800 km maps): a
`KodeKit.Headless.ZoomStepsModel`, no Unity type, tested in MechJebLibTest (`ZoomStepsModelTests`). Its value is a `ZoomSteps`
(automatic or not, and the hand's step); the host tells it the step its automatic rule shows (`Shown`).

- Drawn as three buttons in a row: "+" (`In`: one step smaller), a circle (`ToggleAuto`: filled while automatic, empty by hand)
  and "−" (`Out`: one step larger). "+" and "−" start from the step shown and switch to by hand; the view sets their buttons'
  interactable from `CanIn` and `CanOut`, so they grey out at the ends. Back to automatic takes the host's step at once.
- The buttons are ordinary KodeKit buttons named by their '#key', so the agent bridge presses them; the circle's button keeps its
  hidden text for its key and tooltip.
- View state, as the camera: no commit; the host keeps the value in its settings through `ValueChanged`.

### Graphs: a range and points (`LineGraph.Ranges`)

`graph.EnableRanges(model)` adds a range selection and marked points on the X axis: a `KodeKit.Headless.RangeModel` on the
graph's `View`, with no Unity type, tested in MechJebLibTest (`RangeModelTests`). Its rules are in its summary: start ≤ end,
a minimum width (the viewport's `MinSpan` by default, so a range can always be zoomed to), clamped to the data, ends that
stop short of each other, a move that keeps the width, points (at most 8, the oldest dropped) with an active one, the
nearest point within a pick distance. A host keeps the model across rebuilds as it keeps the view.

- Over the plot (`ViewportInput`): a **right drag** draws a range, or moves it when it starts inside it, or moves an end
  when it starts on one; a **left drag** on an end or a point moves it, and pans anywhere else (the viewport's drag);
  a **right click** marks a point, or removes the one under it; the double-click resets the view. The ends and points
  are grabbed within `RangeOverlay.PickPixels` (6 px).
- The right button draws ranges (Design notes). KSP orbits its camera on a right drag even over a window (the hover lock
  leaves the cameras alone), so `ViewportInput` locks `CAMERACONTROLS` while the right button is held on the plot. The lock and a right-button drag also end in the first frame the button is found up, or when the
  game loses focus: a release outside the game (Alt-Tab mid-drag) sends uGUI no pointer-up.
- `RangeOverlay` draws the band (under the series), its two ends and a line per point (the active one brighter), placed by
  anchors from the view each frame they change (no allocation otherwise); a pan or zoom moves them with the data.
- `RangeModel.ZoomToRange` calls `View.Show(start, end)`.
- `SampleStats.ValueAt` and `SampleStats.Over` read a series' value at a point and its ends, change, min and max over a
  range (`ISamples`: the same members as `IGraphSource`), interpolated linearly, without allocation.
- The Flight Recorder shows, under the plot, the range's ends and width (Zoom to range, Clear), the active point's time
  (Clear points), and a table of the displayed graphs: the value at the point, and the change, minimum and maximum over the
  range, in each graph's unit. A hint replaces them while nothing is picked. A Mark or a switch between Time and Downrange
  clears them. The table is recomputed when something changes; during a drag, when one readout costs more than 0.5 ms (a long
  history, many graphs), ten times a second. The PSG Solution window doesn't enable ranges.

### Graphs: the values under the pointer (`LineGraph.Readout`)

`graph.EnableReadout()` adds a hover read-out: while the pointer rests or moves over the plot with no button held, a thin
vertical cursor line at it and, beside the pointer, the hover card with the X there (as the axis gives it: a time, a distance,
a MET) and each shown series' value there, with its name, its unit and a swatch of its colour. The behaviour is a
`KodeKit.Headless.GraphReadoutModel` on the graph's `View`, with no Unity type, tested in MechJebLibTest
(`GraphReadoutModelTests`); `GraphReadout` (KodeKit) draws it.

- **Rows:** `readout.Model.SetX(name, format)` names and writes the X (`format` writes into a `CharBuffer`, with the unit), and
  `readout.AddRow(samples, name, format, shown, colour)` adds a series (`ISamples`, the members of `IGraphSource`): its name as
  shown (localized), how its value is written, whether it is shown now (a hidden series leaves the card), its colour. Add them
  when the graph is built.
- **Values:** the pointer's fraction of the plot is read through the viewport (`FromFraction`), so a zoomed or panned view reads
  its own window; each value is interpolated linearly between the two samples around the X, the way the line is drawn, so the
  value is the height of the line under the cursor; on a sample it is that sample. Outside a series' samples, or next to a NaN
  sample (a gap), it has none and shows "—". `SampleStats.ValueAtSorted` finds the samples by bisection (a few reads per move,
  however long the history), and falls back to the scan of `ValueAt` where the series' ends don't bracket the X (a distance that
  steps back).
- **Pointer:** `ViewportInput` reports enter, exit, down and up. Unity 2019's uGUI sends no pointer move, so while the pointer
  is over the plot a small component reads it each frame (enabled only then: a graph not hovered runs nothing). A press hides the
  read-out until the release, so a pan, a range drag, a point and a double-click work under it; leaving the plot
  hides it. With a still pointer the model reads again when the view moves under it (the wheel, the scrollbar, the view
  following new data) and four times a second for new samples.
- **Drawing:** the card is the hover card's panel shown by `Tooltips.FollowCard(owner, scaleOf, build, screen)`: placed by
  `PopupPlacer` right of the pointer (16 units off, its top at the pointer), flipped left where the screen has no room, clamped
  on screen, at the window's scale and in its theme. Meanwhile no tooltip or hover card opens. The owner moves it and rewrites
  its values (`MoveFollowCard`) only when the model's `Version` moved or the pointer moved, and rebuilds it only when the rows
  shown change (`ShapeVersion`), so a still pointer redraws nothing. While it follows, the card never narrows (it keeps the
  widest width it had), so a shorter value doesn't make it jump. `HoverCard.Value(label, fill, swatch)` puts the colour square.
- **No garbage:** a move reads the model (no allocation, `Text` rewritten into one `CharBuffer`), places the cursor, writes the
  card's values with `SetCharArray` and lays the card out.
- **Uses:** the Flight Recorder (the time or distance, each displayed graph in its unit, as its range readout writes them) and the
  PSG Solution window (the MET, and for each displayed quantity the current Solution, the pad one and the flown track while those
  lines are shown).
- **For tests and the agent bridge:** `graph.Readout.Model` (`Active`, `X`, `Value(row)`, `Text`), `GraphReadout.PointerAt(screen)`
  (the pointer path a move takes), `Builds`, `Writes`, `CardShown`, `Tooltips.FollowCardOwner`.

### Timeline (`Timeline`, `TimelineModel`)

`Timeline.On(w, parent, model, width, labelText, itemColor, drawn)` draws a `KodeKit.Headless.TimelineModel` as a horizontal strip: items along one axis
(time or distance) on lanes, with no Unity type in the model, tested in MechJebLibTest (`TimelineModelTests`). The axis is a
`ViewportModel` (the one a `LineGraph` uses), so a strip made on a graph's `View` pans and zooms with the graph.

- **Items:** `model.Set(id, start, end, lane, kind, labelKey, value, tag)`: a span (`end` after or before `start`, put in
  order) or an instant (`end` NaN), on a lane the host picks; `kind` picks the colour (`Timeline.ItemColor`, or
  `Timeline.KindColors`), `labelKey` and `value` the text (`Timeline.LabelText`, or the key localized). Between
  `model.BeginUpdate()` and `EndUpdate()` the items not set again are removed; an id keeps its item object while it stays
  (no allocation, and `Version` moves only when a value changed): build them again when the source changes, not every frame.
- **Layout:** each lane is split into rows so that no two items of a row overlap (a span that starts where another ends, or
  an instant at a span's end, shares its row; two instants at the same time don't). The layout is in data units, so a zoom
  never moves an item to another row. `LaneCount` keeps empty lanes (one row each, while `KeepEmptyLanes`): the strip's height
  is the rows' (`Timeline.RowHeight` each, from the theme), set on its `LayoutElement` only when the row count changes.
- **Grouping:** at the current zoom, small items of a row closer than `Timeline.GroupPixels` (8 px) are one grey box with
  their count. A click on it zooms in about it until its two closest items are drawn apart; items that can't be (the same
  time, or closer than the view's `MinSpan` allows) are selected in turn instead.
- **Selection:** one item, kept by its **id** across rebuilds of the items. `model.Picked(item, source)` is called on every
  pick (the item already selected too, and null for a clear): the host acts there (the Flight Recorder moves its point
  marker). `SelectNext`/`SelectPrevious`/`Key(TimelineKey…)` go in time order; a selection by key, agent or program outside
  the window pans the view to it. The selected item is framed in white.
- **Pointer (`TimelineInput`):** the wheel zooms about the pointer, a left drag pans (anchored to the press), a click
  selects (an empty place clears), a double-click resets the view. Keys are not routed (flight keys); the right button does
  nothing. Items are picked within `Timeline.PickPixels` (6 px).
- **Now:** `model.SetNow(x)` draws a green line; it bumps `NowVersion` only, so a moving "now" recolours (past items fade)
  and moves the line without placing the items again. `IsPast`, `IsCurrent` and `NextAfter` read it.
- `Timeline.Sync` runs every frame (registered on the window) and places nothing until the items, the selection, the view,
  "now" or the width changed; a zoom or a pan places every mark again, with no allocation. Labels sit inside a span with room,
  else after the item when the next item of its row (or the strip's end) leaves room, else before it, else they are hidden.
  `FadePast` (on by default) draws the items before "now" faded; the Flight Recorder turns it off (all it shows is past).
- **Uses:** the Flight Recorder's events strip under its plot (`FlightRecorderGraphView.Timeline.cs`: the mark and the stage
  changes, the graph's range and points; a click on an event moves the point marker there), and the "Maneuver timeline" info
  item (`ManeuverTimelinePanel`: the nodes ahead with their Δv, their burns as spans from the node executor's
  `BurnDuration`, "now" moving).

### Grouped dropdown

![](doc/Flat_Grouped_dropdown_open.jpg)

`ComboBox.Group = i => groupName` lists consecutive entries of a group under its header. The Maneuver Planner's 18
operations are sorted into Orbit shape, Target, and Planets and moons. The Node Editor's node and snap selectors, the
Custom Window Editor's window and preset selectors are dropdowns too, instead of arrow selectors.

### Typeable drop-down (ComboModel)

`ComboBox` draws a Unity-free `Headless.ComboModel` (MechJebLibTest `ComboModelTests`): the open list's rows, the highlighted row,
the filter text, the typeahead and the pick; the selected value stays the host's (`get`/`set`).

- **Opt in:** `new ComboBox(...) { Filter = true, Keys = () => englishNames }`. With at least `ComboBox.FilterMinEntries` (12)
  entries the popup gets a filter field at its top and its rows are a `VirtualList`: only the rows in view are built (a planet
  pack's bodies). A shorter list, or a drop-down without `Filter`, builds every row and has no filter field.
- **Typing** goes into the filter field (a TMP field: caret, Backspace, IME) while the popup's keyboard scope holds KSP's lock;
  the field has no scope of its own, so Up/Down/PageUp/PageDown/Enter/Escape stay the list's: Up/Down move the highlight, Enter
  picks it, Escape closes without a pick (and without a pause), Home/End are the field's caret. The entries are ranked by
  `FuzzyFilter` (label and key) best first; the best match is highlighted; clearing the filter brings the list back in its order
  with the selected entry highlighted. Nothing matching shows "No item matches." and Enter picks nothing; the field keeps the
  keyboard (Enter or a click on the scrollbar end its edit: the popup takes it back), with its caret kept at the end (TMP moves
  it to the start on Up). The popup is as tall as the rows shown, up to the room on screen, and shrinks with the matches.
- **Groups** (`ComboBox.Group`) are header rows while the filter is empty; a ranked list has none. The highlight skips headers.
- **Typeahead** on a plain drop-down is `TypeaheadModel`'s: letters typed within a second make a prefix ("ad" finds ADV), one
  letter steps through the entries starting with it.
- **Arrow selector** (`ComboBox.UseArrowSelector`, MechJeb's "Replace drop down menu with arrow selector"): `[<]` and `[>]` are
  `ComboModel.Step(-1 or 1, source)`: the value is clamped into the entries, then wraps past either end, through the commit
  target with reason `Step`. No entries, a disabled drop-down, chips or a free text: nothing is called. The arrows are not
  nodes of their own: the view sets `ComboModel.Arrows`, and the agent bridge then lists `next` and `previous` on the combo,
  which step it the same way.
- **Uses:** the Maneuver planner's operations (keys from the operation's type name, `OperationCourseCorrection` gives
  `CourseCorrection`), Delta-V Stats' TWR body (editor), Landing Guidance's sites once a pack makes them 12 or more.
- **Tests:** `ComboBox.Model`, `FilterField`, `VirtualRows` (rows by `RowAt`, picks through a row's `Entry` button).

A virtual list outside a window (the popup) passes its sync host: `new VirtualList<TRow>(addSync, parent, ...)`; a window's
`AddSync` keeps syncs for the window's life, so a popup runs its list's sync from a component destroyed with it.

### Choices: toggle group, grid, chips, free text, list states (ToggleGroupModel, GridNav, ComboModel, ListStatus)

Opt-in widgets and extras (ui-sdk roadmap item 39, group `choices`). No MechJeb window uses them; the defaults of `Segmented`,
`SelectionGrid`, `ComboBox` and `VirtualList` are as they were. Tests: `ToggleGroupModelTests`, `GridNavTests`, `ChoiceExtrasTests`.

- **Toggle group** (`w.ToggleGroup(p, items, out ToggleGroupModel model, multiple, deselectable, style, columns, loop, label)`): a
  group of toggle buttons over a `SelectionSet<int>` of item numbers (`model.Selection`). Single (default): a press turns the item
  on and the one that was on off, as one change; with `deselectable` a press on the item that is on turns it off. `multiple`: a press
  turns that item over. `style`: `ToggleGroupStyle.Joined` (the cells of a bar, a grid with `columns`: the `Segment` look) or
  `Chips` (the `Chip` look in a `FlowWrap`). The state is the model's: a host mirrors it by listening to `model.ValueChanged` (once per
  press, inside the press's `CommitPath.Because` scope); `model.Set(items, source)` replaces the selection in one change. Pointer
  only in game. The model's keys (Left/Right, Up/Down with `Columns`, Home/End move the highlight, Space/Enter toggle it; `Loop`
  wraps a row) are for the agent bridge and the tests, and no view routes a key to them: the arrows stay KSP's camera keys, and the
  group opens no keyboard scope. Agent: kind `toggles`, `select item` (a press), `set "a, #2"` (the items that are on).

  ![](doc/Flat_Toggle_group.jpg)

  A single group, `Joined` (Mid on), and a multiple one, `Chips` (Alpha, Gamma and Delta on).
- **Selection grid** (`w.SelectionGrid(p, items, get, set, columns, out ChoiceModel model, ...)`): the existing grid in
  `columns` columns (a `UniformGrid`); `ChoiceModel.Columns` makes the model's Left/Right/Up/Down move to the neighbouring cell
  with no wrap and pick it (Home/End: the row's ends). Model only, as above. The one-row grid gives its model too
  (`w.SelectionGrid(p, items, get, set, out ChoiceModel model, ...)`), for its `EnabledWhen`.

  ![](doc/Flat_Selection_grid.jpg)
- **`GridNav`** (`GridNav.cs`): the 2-D sibling of `ListNav`: a highlight over `count` cells in `columns` columns, the four arrows
  and Home/End per row, no wrap, a skip delegate, a short last row (Down into a column it lacks goes to its last cell).
  `ChoiceModel` and `ToggleGroupModel` use it on a grid.
- **Chips** (`new ComboBox(...).MultiSelect()`; `ComboModel.MultiSelect`): the value is `Model.Selection` (a set of the entries'
  keys, `SetItems`' keys else the labels, in the order they were chosen: a list given again in another order keeps the same entries
  chosen, `ChipItem` gives a chip's item now, and a key no entry has is dropped by an array given while the list is `Loaded`. An
  array given while it is Loading, Failed or Empty keeps them, and so does the change of state: such a chip shows its key
  (`ChipText`; `ChipItem` is -1, its x still removes it) until an array comes while loaded, so a host that sets `State = Loaded`
  before its entries reach the model loses no choice. Localized labels need `ComboBox.Keys`, or a language switch drops every
  choice; the view logs a warning once when that happens) and the host listens to `Model.SelectionChanged`; the constructor's `get`/`set` are not used. The button
  shows a chip per entry chosen (each with an x: a press removes it; `ComboModel.ChipSlot`), or "None chosen". The typeable list
  keeps a check mark per chosen row (`combo-check`), and stays open while entries are picked (Enter or a click turns an entry over).
  Backspace in the empty filter removes the last chip: the drop-down's scope routes it (`ScopeKeys.Backspace`, `PartKey.Backspace`,
  in no other scope), so it holds the lock; the view ignores a Backspace that emptied the field that very frame.

  ![](doc/Flat_Chips_open.jpg)

  Three entries chosen: a chip each in the button, a check mark each in the open list.
- **Free text** (`new ComboBox(...).FreeText(getText, setText, match)` (`setText` takes the text); `ComboModel.FreeText`, `UseText`): the typed text is the value
  whether it matches an entry or not. The button shows the host's text; a press opens the typeable list with the field holding that
  text selected and every entry as a suggestion. Typing filters the suggestions (`ComboModel.Match`: `Contains` here, `StartsWith`,
  or `Fuzzy` as before; `FuzzyFilter.Mode`), none highlighted until an arrow moves to one. Enter commits the typed text, or the
  suggestion the arrows moved to; a click on a suggestion commits its label; a press outside commits what was typed; Escape drops
  it. Text that matches nothing is valid (no "no match" state, and no "No item matches." line). Agent: `set text`. The model's `FreeText` and `MultiSelect` exclude
  each other.

  ![](doc/Flat_Free_text_open.jpg)

  "al" typed over the host's text: the suggestions that contain it (`FilterMatch.Contains`).
- **List states** (`ComboModel.State`, `VirtualListModel.State`, `ListStatus`): `Loaded` (default), `Loading`, `Failed`, `Empty`.
  Any other state replaces the rows by one status row with `StatusText` (the host's; else the view's text: `#MechJeb_NewUI_ListLoading`,
  `ListFailed`, `ListEmpty`), muted, red for Failed. The drop-down
  needs `.ListStates()` (its typeable list is the one that shows the row); `VirtualList.StatusLabel()` makes the virtual list's. A
  pick does nothing while a status row shows; the offset and anchor of a virtual list are kept, so it comes back where it was.
  **The closed drop-down shows it too:** its button part is Busy while `Loading` and Invalid while `Failed`; `.ListStates()` puts a
  spinner (`spinner`, painted from Busy) on the button, left of the caret, and the caret is a `combo-caret` part (the text colour; the
  bad tone while Invalid). Both are overlays, so the button keeps its width (a drop-down that is not flexible is pinned to the
  width it had); while the spinner shows the button's right padding is raised to clear it and a long entry ends in an ellipsis.
  **Handing the rows over:** the host's entries function returns the new array and the host sets `State = Loaded`, in either
  order (the same frame or not). An open drop-down that showed its status row since it opened (`ComboModel.FillsInPlace`) takes the
  new array in place: it stays open, filtered again by what was typed (a free text keeps its draft), with the selected entry
  highlighted once the rows show. Any other new array closes an open list, as before.

  ![](doc/Flat_List_states_open.jpg)

  A virtual list `Loading` and an open drop-down whose list `Failed`.
- **Commits:** a free text's text goes through `ComboBox.TextTarget` (a `CommitTarget<string>`: one commit, undo, the bridge's feed);
  a toggle group's and a multi-select's chosen set are the model's `SelectionSet` (the host mirrors it into its module from
  `ValueChanged` / `SelectionChanged`, as it would from a view's state), so a player's press makes no commit of its own.
- **Parts:** `ToggleGroupModel`: `group`, `item.i` (a toggle button: a button that is On or Highlighted; a single group may have none on). `ComboModel` adds
  `chip.i` (a button each, none without MultiSelect) and `status` (none while loaded; Invalid when Failed); a multi-select's rows
  are check boxes. `VirtualListModel` stays `[NotAWidget]` (no parts yet): its status row is named by the model that owns the list.
- **Looks:** `combo-chip` (a light pill), `combo-check` (the accent tick) and `list-status` (the status line: muted, the bad tone
  while Invalid) in `Skins.Common`; the toggle group uses `segmented`
  and `chip`.

### Panels: resizable splits, sorting and column resize (SplitModel, TableModel)

Opt-in widgets and extras (ui-sdk roadmap item 39, group `panels`). No MechJeb window uses them; a table with no option and a
`MasterDetail` called as before are as they were. Tests: `SplitModelTests`, `TableSortTests`.

- **Split** (`w.Split(p, panels, horizontal, height, out SplitModel model, label, id, load, save, enabled)`, a `SplitView`; `enabled` an optional `Func<bool>`): two or more
  panels side by side or one above the other with a handle between each pair, `view.PanelOf(i)` the panels' content roots.
  The model holds the sizes as fractions of `Available` (the split's length less its handles, which the view reads each sync and
  hands in with `SetExtent`), so a window resize scales the panels with no work. Each panel gets its fraction as a layout weight
  (no preferred size) and a `RectMask2D`: a drag changes a number on a `LayoutElement`, nothing is built again (FINDINGS rule 1).
  `model.Limit(panel, least, most, collapsible)` gives a panel its limits in canvas units, `model.Initial(panel, units)` the size
  it starts at when nothing was saved. The clamp is `ResizeModel`'s, on the pair a handle sits between; a pair whose limits can't
  both hold takes the middle of them. Nothing is clamped, collapsed or saved before the first extent is known.
- **A drag** is measured from the press (`BeginDrag(handle)`, `DragBy(offset since the press)`, `EndDrag()`), so the same offset
  always gives the same sizes and a collapse in the middle of a drag undoes itself when the pointer goes back. A collapsible
  panel dragged strictly below half its least collapses (exactly half does not); dragged back past half it opens at its least or more. A double-click on the handle
  (`ToggleCollapse`) collapses the first collapsible neighbour, or restores the collapsed one to the size it had (never below
  its least).
- **Saving:** the host gives an id, `load(id)` (a `float[]` of fractions; one of the wrong count, a negative or non-number
  entry or a zero sum is ignored, and a panel loaded at 0 is collapsed) and `save(id, fractions, source, reason)`. One drag is
  one save, at the release and only when the sizes differ from those at the press (reason Drag; a drag out and back saves nothing); a double-click, a key and `SetSize` are one save each.
  A split is view state, so nothing goes through a commit target; the save runs inside `CommitPath.Because(reason)`, so a setting
  it writes carries the reason. A window resize or a new limit clamps again and saves nothing.
- **Keys** are the model's (`Key(PartKey, source)`: the arrows of its axis by `KeyStep`, Home and End to the first panel's least
  and most, Enter collapses or restores, Tab hands the keys to the next handle): the handle has no scope, so in game a split is
  pointer-only (design notes, "Keys"); the bridge and the tests use them. The agent bridge lists a split as kind `split` with
  `size <panel> <units>` and `collapse <handle>`.

  ![](doc/Flat_Splits.jpg)

  A horizontal split whose list was dragged narrower, and a vertical one with a table in its lower panel, clipped at the bottom.
- **Parts:** `split` (a group), `panel.i` (regions), `handle.i` (separators, focusable for the bridge: Grabbed while dragged,
  Expanded while neither neighbour is collapsed). The handle is drawn by the `split-handle` style part (faint, stronger under the
  pointer, the accent while pressed).
- **MasterDetail with a split** (`w.MasterDetail(p, listWidth, height, count, name, group, get, set, out ChoiceModel model, out
  SplitModel split, minList, minDetail, id, load, save)`): the list and the details in a two-panel split, the list starting
  `listWidth` wide and collapsible. The overload without `out SplitModel` builds what it always built.
- **Sorting** (`TableColumn.SortWith(Comparison<int>)` or `SortWithKey(Func<int, double>)`, on the owner's row numbers; a
  NaN sorts last): a press on a sortable header calls `model.SortBy(column, source)`, which cycles that column ascending,
  descending, none (another column starts ascending); `SetSort`, `ClearSort`, `SortColumn`, `SortKey`, `SortDescending`,
  `IsSorted`. A sortable header sorts instead of hiding (`Hide` stays on the model). The rows then show in a permutation the
  model keeps: **everything the table hands out is in the shown order** (`Cell`, `Highlight`, the selection, the copies, the
  description, `RowCards`' row) and **everything the owner gives or is given as a row is its own** (the formatter's row, the
  row keys, the highlight source, the comparison); `SourceRow(shown)` and `DisplayRow(owner's)` convert, and a selection follows its
  row through a sort because its key is the owner's. Ties keep the owner's order, descending too (a merge sort with ties to the
  left, not the ascending order reversed). The order is made again with the cells, so a table without a source version sorts at
  every sync, and a sort change forces a reformat. The sort allocates nothing once its arrays are big enough (a table that
  grows allocates when it does). `TableChange.Order` and `OrderVersion` tell a host the order moved.
- **Column resize** (`table.WithResizableColumns(minWidth)`; `TableColumn.Resizable = false` for a column of buttons): a drag zone
  on each header's right edge (6 units, invisible) sets `TableColumn.UserWidth`, never below `MinColumnWidth`; it overrides the
  width rule until `ResetWidths()` (`ResetWidths(false)` keeps the user's). `BeginColumnDrag(column, currentWidth)`,
  `DragColumnBy(offset since the press)`, `EndColumnDrag()` (one `ColumnResized` per drag, none when the edge never moved) or
  `ResizeColumn(column, width, source)`. A double-click on the edge is `FitColumn(column, measuredWidth, source)`: a content column
  drops its user width and follows its widest cell again, a fixed one takes the width the view measured. A resized column's cells
  end in an ellipsis. A resizable table's columns are not flexible: each is drawn at exactly its own width (the grid can be
  narrower or wider than its parent), so a resize never moves the columns before it. `UserWidthVersion` and `TableChange.Widths` tell a host the widths moved.

  ![](doc/Flat_Table_sort_and_resize.jpg)

  Sorted by Mass, descending (the ▼ at the header's left end), the Name column resized below its content (its texts end in an
  ellipsis), the highlighted row in the accent.
- **TableGrid:** a sortable header shows a ▲ or ▼ sprite (KSP's fonts have none) at its left end while it is the sorted column,
  and keeps room for it; the edge is a child of the header button that takes the press itself (so a resize never sorts or hides).
  Sorting and resizing are read when the grid is made: set them on the model first. The grid's per-frame path is unchanged
  (a version compare and an int compare per sortable column). The grid has no scroll: its least height is its rows' (a
  `KeepPreferredHeight` on its root), so in a shorter parent, such as a split's panel, it keeps its header and rows at their height
  and the parent clips it, rather than squashing the rows.
- **Parts of a table:** `column.<key>` keeps its name and gains `SortedAscending` or `SortedDescending` while it is the sorted
  column; `resize.<key>` (a separator, Grabbed while its edge is dragged) is there only for a table that is resizable.

### Trees: checks, drag, breadcrumb, file picker and node canvas (TreeList, BreadcrumbModel, FilePickerModel, CanvasModel)

Opt-in widgets (ui-sdk roadmap item 39, group `trees`). No MechJeb window uses them; a `TreeList` without `.Checks()` or `.Reorder()`
is the tree of "Trees" above, as it was (the Custom Window Editor's). Tests: `TreeChecksTests`, `BreadcrumbModelTests`,
`FilePickerModelTests`, `CanvasModelTests`, the facts of `DialogModelTests` on `ConfirmWhen`.

- **Checks** (`new TreeList<T>(...).Checks()`): a check box before each row, painted from the tree's own part flags through a
  `PartBinder` whose look is `StyleStates.FromCheck` (On: all the leaves checked; Mixed becomes the Highlighted look: some). The skin
  draws it from three style parts: `tree-check` (the box), `tree-check-tick` and `tree-check-dash` (followers: shown for On and for
  Highlighted). A press is `tree.ToggleCheck(key, Pointer)`: a node all checked unchecks, any other checks, with everything under it
  (the model's cascade). The checks are the tree's state by key (`TreeState.Checked`), kept across a rebuilt view; `CheckChanged`
  tells the host. The boxes are made when a row first shows them; the binder repaints once per change of the tree and stops listening
  when the view is destroyed (`DestroyHook`, a component on the list: `PartBinder.Detach`; the breadcrumb's and the canvas's
  binders do the same). A box's bridge id is `check.<row key>`, renamed as its pooled row shows another node.

  ![](doc/Flat_Tree_checks.jpg)

  Duna and Jool checked, then Laythe unchecked and Farside Crater checked: Jool, Mun, Kerbin and Bodies show the dash (some).
- **Row looks:** a tree row's label colour is the row's `StyledPart`, never painted by hand: `list-row` (the text colour, On the
  selection look a binder gives it, as in the file picker) and `list-row.branch` (`StyleParts.TreeBranch`, the theme's header colour
  on a branch, whatever its flags; `SkinPalette.Header`). The tree switches the part's name as a pooled row changes from a leaf to a
  branch.
- **Reorder** (`.Reorder()`): a drag on a row moves it, with its subtree, among its siblings only (`TreeReorder` through
  `ListDrag.ForReorder`: the rows of other parents are walls; no reorder during a search); a fold cancels a drag in progress.
  `list.Reorderer.Moved` and `ValueChanged` report a drop (reason Drag), `list.Drag` is the drag's view.
- **Breadcrumb** (`w.Breadcrumb(p, out BreadcrumbModel model, maxShown, label, enabled)` (`enabled`: an optional `Func<bool>`), or `w.Breadcrumb(p, model)` for a model the host
  made): a row of links to the places of a path, the last one the place now. `model.SetPath(keys, labels)` or
  `model.SetPath(tree, key)` (a node's ancestors, then itself); a press is `Go(index, source)`: the path is cut after that crumb and
  `ValueChanged` (reason ItemPress) reports the place before and after. A path longer than `MaxShown` (4) keeps its first crumb and
  its last two and folds the middle into a "…" entry: it raises `MoreRequested`, and the view opens the shared context menu with
  `FoldedEntries` (each is a `Go`) and tells the model while it is open (`SetMoreOpen`: the entry is Expanded). The crumbs, the
  separators and the fold are pooled (shown and hidden, never rebuilt); a crumb is the `crumb` style part (the accent as a link, the
  place now plain and bold). Pointer-only: `Key` (Left goes up one place) is for the bridge and the tests. The "…" entry's menu opens
  above its owner's canvas when the breadcrumb is in a dialog (`ContextMenus.OrderFor`: `MenuPopup.Order`, one above the owner's
  canvas when that is over the menus' own `Overlay.MenuOrder`, so a file picker's folded path is not under its dialog); its bridge id is
  `#MechJeb_NewUI_BreadcrumbMore`.

  ![](doc/Flat_Breadcrumb_folded_open.jpg)

  Bodies › Kerbin › Mun › Munar Arch with `MaxShown` 3: the middle folded into "…", whose menu is open.
- **File picker** (`FilePicker.Open(w, root, filter, onPick)`, which returns the `DialogModel` or null when the same question is
  open; the overload with `out FilePickerModel`, a host's `list` and a title; `FilePicker.Build` puts the content in a window of the
  host's own): a dialog with the breadcrumb of the folder in use, the tree of folders and files, OK (Disabled until a file is
  selected) and Cancel. `FilePickerModel(root, list, filter)`: `list(folderKey)` is the host's, the disk read is nothing of the model's
  (the view's default, `FilePicker.Disk`, reads names with `System.IO` and writes nothing). A folder is listed when it first
  opens (`Listings` counts the host's calls), holding a stand-in entry until then so it shows a chevron; an empty folder has none.
  A folder the tree's state already has open (a saved `TreeState`, `Tree.OpenAll()`) is listed when the tree is built, so it never
  shows its stand-in as a row.
  Folders first, then files by name without case; `Filter` (`".craft"`, several with `;`, empty for all) hides other files, never
  folders. `Select` (a press) on a file selects it and makes its folder current, on a folder opens or closes it, and refuses a row
  that isn't shown (`IsShown`: under a closed folder; the agent's `select` says to open it). `SelectFile` (the host's) opens the
  folders above the file and makes its folder current, so the row it selects shows; closing a folder that
  holds the selected file clears it. `Current` and the breadcrumb (`Path`) follow the last folder opened; going up by a crumb makes
  that folder current and closes the one below it. `Confirm(source)` works only with a file selected and raises `Picked`. It is a
  `DialogModel` with three opt-in additions: `Content` (what the view draws between the message and the buttons), `Width` and
  `ConfirmWhen` (the owner's say on whether Confirm works, with `Refresh()` when its answer changes).

  ![](doc/Flat_File_picker.jpg)

  The Ships folder of a save, VAB opened and a craft selected (OK enabled).
- **Node canvas** (`w.NodeCanvas(p, height, nodes, links, move, canConnect, connect, remove, out CanvasModel model, label, enabled)` (`enabled`: an optional `Func<bool>`), or
  `w.NodeCanvas(p, height, model)`): a clipped area with the nodes as panels (`canvas-node`), their ports as dots (`canvas-port`),
  the links as curves (`canvas-link`, a `LineSeriesGraphic` on a graphic larger than the area so a curve leaving the view keeps its
  shape; a hidden Image beside it takes the part's fill, which the line copies) and a × (the `title-icon.close` part) on the selected
  node or link. The nodes, ports and links are the host's data (`CanvasNode`, `CanvasPort`, `CanvasLink`), read live; the host calls
  `model.DataChanged()` after it changes them (which moves `PartsVersion` too: names and flags per index may change with the same
  counts), and writes them when the model asks (`move`, `connect`, `remove`). The pending link's port and the dragged node are kept as
  the host's objects (or their ids), not by index: a node removed or reordered moves neither to another node, and one that is gone
  ends the link or the drag with no commit. The bridge's control lists the ids its verbs take as its items (`node <id> "<label>" x,y`,
  `port <id> out|in`, `link <id> <from> -> <to>`). The canvas has a
  world (`SetWorld`) and a view (`SetView`, set by the view each sync: both axes take the new size as their default span, so a reset
  after a resize while zoomed is right); two `ViewportModel` hold the window on each axis, zoomed by
  one factor held to what the tighter allows (the scale stays alike), `MaxZoom` times the starting scale at most. The pointer: a press
  on a node selects it and a drag moves it (shown moved, kept inside the world, **one commit** at the release through `move`, none
  when it came back); a drag from a port makes a link and a click on a port starts or ends one; a drag on the empty canvas pans; the
  wheel zooms about the pointer; a click on a link (hit within `LinkSlop` of its curve) selects it, on the empty canvas clears
  the selection. A link goes from an output to an input, whichever is pressed first, never from a port to itself, never twice, and
  only when `canConnect` agrees (`LastRefusal` names the rule); a failed attempt ends the pending link. `RemoveSelected(source)` asks
  `remove` to delete the selected node or link (the host deletes a node's links too). **No key removes anything**: Delete is KSP's
  docking-mode key and the canvas has no keyboard scope, so removal is the × on the selected item (a pointer press). `Key` (arrows
  pan, Page Up and Page Down zoom, Home resets, Escape ends a pending link or clears the selection) is for the bridge and the tests.
  Hit tests (`NodeAt`, `PortAt`, `LinkAt`) are in view units and allocate nothing, as the drag does. While only the pending link's
  pointer moved (`LooseEndMoves` grew as much as `Version` did) the view draws just the loose end. A link without a label is named
  "from → to" in the model's own cache (rebuilt on `DataChanged`), never written to the host's `CanvasLink`. The × has the bridge id
  `#MechJeb_NewUI_CanvasRemove`.

  ![](doc/Flat_Node_canvas.jpg)

  Four nodes and three links, the Filter node selected (its × removes it).
- **Parts:** `BreadcrumbModel`: `breadcrumb` (a navigation), `crumb.<path index>` (a link: the last one On and Current), `more` (a
  button, Expanded while its menu is open, there only while folded). `FilePickerModel`: `tree`, `node.<key>` (tree items: Expanded
  while open, the selected file On), `path` (a navigation), `confirm` (Disabled until a file). `CanvasModel`: `canvas` (a region:
  Disabled), `node.<id>` (On selected, Grabbed while dragged), `link.<id>` (On selected), `port.<id>` (On while it starts the pending
  link), all buttons; a press on a port starts or ends a link as a click does. `PartRole` gains `Link` and `Navigation`.

## Edits and commits

Every widget that takes a setter (`Segmented`, `Stepper` and its field, `Field`, `Switch`, `Switch3`, `CheckBox`, `Chip`,
`Slider`, `ArrowSelector`, `SelectionGrid`, `ComboBox`, `MasterDetail`, `ColorPicker`) is a target on its window's commit
path, `w.Commits` (`Headless.CommitPath`, tested in MechJebLibTest). A user's edit runs the setter, then the window's
`Edited` (the owner saves its settings), then reports a `Commit`: the target (kind, key `Kind#n`, label, control), the value
before and after (read back from the getter: a field's normalised text), what was asked (a value, a typed text, a stepper's
delta), the source (`Pointer`, `Keyboard`, `Agent`, `Program`, `Undo`) and its actor (`ChangeActor`: a click and a key are the
same `User`; `Agent`; `Program` for the rest).

- **Keys belong to one window instance:** a lazily built panel (`LazyPanel`, `Section`) numbers its widgets in the order it is
  first shown, so a rebuilt window can give the same widget another `Kind#n` (focus recovery names fields by their place in
  the build instead, below). A target with a label also gets an `Id` from it
  (the label's key, or `label/Kind` when taken), which a rebuilt window gives the same control; a view can set `Id` itself.
- **Removing:** a view that destroys controls in a living window (a list's rows) calls `w.ForgetTargets(row.transform)` (or
  `w.Commits.Remove(target)`) first: the path lets the target go, its writes are refused, and `TargetRemoved` tells the undo
  stack to drop its entries. A view marks a group of its targets with `using (w.Commits.Tagging("executor"))` around their
  build, and a guard reads `target.Tag` (a lazily built panel inside the scope is built later, untagged).
- **Every setter call is a commit,** also one that changes nothing (`Changed` is false): the Translatron's OFF acts when picked again.
- **A gesture is one commit:** a slider's press and drag, a held repeat button, a field's edit session (focus to Enter, Escape,
  focus loss or the field hidden). The commit's `New` and `Count` follow it; observers see the same commit again.
- **Settled:** `w.Commits.Settled` fires once a commit is final: an ungrouped one right after `Committed`, a gesture's when it
  ends (the value a field's edit or a drag ended with). A settled commit never changes. A slider's track click, made before its
  drag's group opens, is its own settled commit; the drag's commit carries it on (`Replaces`, the same `Old`).
- **Who:** clicks report `Pointer`, typing and the drop-down's Enter `Keyboard`. A host that runs a widget's own handler for an
  agent wraps it in `using (CommitPath.As(ChangeSource.Agent))`, on the main thread; the outermost scope wins, and a host
  closes a scope left open (`CommitPath.ResetScopes`, once a frame in `KodeHost`). A held repeat button keeps its press's
  source. `target.Write(value, source)` sets a value through the path (an undo, an agent's write). Toggles and sliders changed
  by uGUI's own keys (Submit, arrows) report `Pointer`.
  Every Unity-side handler (graphs, timeline, lists, drags, toasts, dialogs, the editor's buttons) reports `KodeWindow.Pointer` or
  `KodeWindow.Source(ChangeSource.Keyboard)`, never the literal, so an outer `As(Agent)` wins there too:
  `HeadlessConventionsTests.EveryUnitySideHandlerReportsTheSourceAHostImposes` fails on a literal outside `Headless/`.
- **Observers** subscribe to `w.Commits.Committed` (and `Settled`), or to `KodeWindow.AnyCommit` for every window. They get the
  commits in order: one made by an observer waits until every observer has seen the current one; one made inside another
  target's setter is `Nested` and comes first. An observer that throws is logged and the others still run: the setter has run,
  so the widget goes on. An observer that keeps commits copies their fields (an open commit changes, and a kept one holds its
  window's controls) and unsubscribes from the static `AnyCommit` when it goes. `w.Commits.Log` keeps the last 32.
  `MasterDetail` and `ColorPicker` commit without calling `Edited`.
- **Costs:** each edit reads the getter before and after the setter (a getter that throws stops the edit before the setter
  runs), and boxes the old, new and asked values: about 100 B per setter call, also for each frame of a drag.
- `ChoiceModel` and `StepperModel` take setters with a source, so their `LastSource` and the commit agree.

### Names and descriptions (what an agent and the pattern checks read)

Every control a factory builds has a name and, where the UI has a tooltip for it, a description: the agent bridge, the
pattern checks (`Patterns.Check`) and an accessibility tree read them from the commit target and its model.

- **The name** is the target's `Label` (a `'#key'` or a text, as the factory got it) and its model's `IDescribeParts.Label`
  (the same label as shown: localized, without a trailing colon). A factory takes it from, in order: its own text (a
  `SwitchRow`, a `CheckBox`, a `Chip`); the optional label parameter (`label:` on `Segmented`, `Tabs`, `Stepper`, `Slider`,
  `Switch`, `Switch3`, `SelectionGrid`, `EditFields.Field`, `EditFields.InlineEdit`, `EditUi.Field`; `name:` on
  `ComboBox`, `ArrowSelector` and an empty `CheckBox`, whose `label`/`text` parameters mean something else); a labelled row
  (`PropertyGrid`, `w.Named(control, label)`); else the label right before it in its row (`KodeWindow.LabelBefore`: the last
  child of the parent when it is a label, as the `'#key'` it was set from where it had one). A control after a switch, a
  button, a cell or another field has no label before it: pass one.
- **Read-only models are named by what they show,** read when the label is asked for: a button or a list row by its text
  (`ButtonModel.Label`: the text when there is one, else the label set; a list row with no text yet, a virtual list's row not
  bound to an entry, is "Empty row", `#MechJeb_NewUI_Label_EmptyRow`); a `ToneText` by the text it colours and a `StatusBar`
  by the first text its rows show (`StatusModel`'s label function; "Status", `#MechJeb_NewUI_Label_Status`, while there is
  none: a hidden row never names it).
  A `ScrollList` has no label of its own: the view sets `ScrollAreaView.ModelOf(view).Label`, as `MasterDetail` does.
- **Keys follow the language:** a model named from a `'#key'` is named again on a language switch (the window's relocalize);
  so are `Segmented`'s items and a stepper's field. A name built from a shown text ("Latitude °") stays in the language the
  window was built in until it is rebuilt.
- **The id** comes from the label (`Id`: the key or text, or `label/Kind` when taken), after the lazy panel or section it was
  built in (`CommitPath.NameScope`, "p3/", numbered when the window makes the panel): each planner operation that has a time
  selector names it `p<n>/#MechJeb_Maneu_STB`, the same whichever operation the player opens first. A control with a label
  has one, for an observer (the agent bridge). Focus recovery doesn't use it: it names a field by the view's name or its place.
- **The description** is `CommitTarget.Description`, read when asked (nothing is looked up while a window is built): one a
  view sets (`target.Description = …`, the PSG Stages check boxes take their column's tooltip), else the path's `Describer`,
  which KodeKit sets to `KodeWindow.DescribeTarget`: the tooltip of the label's key (`TooltipFor(key)`, `key + "_tooltip"`
  in the language now), else the tooltip a view put on the control or next to it (`KodeWindow.TooltipNear`: on the control or
  inside it, else on its row and up to two levels more while that row holds no other control and the tooltip is on no other
  button).
- **`Headless.ControlInfo.Of(target)`** reads a control as an agent sees it: kind (`switch`, `checkbox`, `choice`, `tabs`,
  `list`, `switch3`, `stepper`, `text`, `inline`, `combo`, `slider`, `cycle`, `grid`, `chip`, `items`, `toggles`, `colour`, `form`), label,
  description, value, entries and actions (the model's verbs; a colour's are `set <#rrggbb[aa]>` and `channel <r|g|b|a|h|s|v>
  <0..1>`; a form's are `apply`, `revert` and `defaults`; a toggle group's (`toggles`) are `select item` (a press) and
  `set "a, #2"`; a multi-select drop-down's `select item` turns that entry over; a free-text drop-down's are `select item`
  (the entry's text becomes the text) and `set text`), the range and whether its text is invalid, all from the model it draws
  (`IAgentControl.Read`; "The agent bridge" below). It allocates: never per frame.
- New `'#key'` names for controls with no text on screen are `#MechJeb_NewUI_Label_*` in all five language files (en-us, es-es, fr-fr, ru, zh-cn).

### What goes through the commit path, and how models tell their host

- **In: a change of module state the player would call an edit.** A value set (every widget above), and a list of a module edited
  in place: the custom window editor's item list is one target (`ItemList`, the editor's `ItemsTarget`) whose moves (drag,
  Move up/down), adds (a registry drop or click) and removals (Remove) are commits with the source of the gesture, so
  `AnyCommit`, the bridge's change feed and `Settled` see them. Its `State` (the item list and the selection, restored only
  while the same window is edited) is what an undo stack would take back; the editor doesn't opt into undo (`UndoButtons()`).
- **Out: view state,** which no module stores and no undo should take back: a graph's pan and zoom (`ViewportModel`), a 3D figure's camera (`OrbitModel`), the range
  and points picked on it (`RangeModel`: a selection over recorded data, kept by the view across rebuilds), a timeline's
  selected item (`TimelineModel`), a drop-down's open list and highlight, a tree's folds, a list's scroll. These models keep a
  `Version` the view polls and a `LastSource` of their last change. An edit made from them (a timeline pick that selects a node,
  a range that a view turns into a setting) is the view's commit on a target of its own.
- **Out: actions that make or remove modules,** which no undo could put back in place: Delete window and Restore factory
  defaults run from a dialog's confirm action and post a toast. A dialog's answer is not a commit; the action it runs is the
  edit.
- **Notifications are events.** A model tells its host and any other observer (a test, the agent bridge) with C# events:
  `ValueChanged` on the value models ("The common shape" below); `ComboModel.RowsChanged`, `HighlightChanged`, `Closed`; `DialogModel.Closed`, `ActionFailed`;
  `DialogQueue.Opened`, `Hidden`; `KeyboardScopes.Changed`; `KeyScope.Key`, `Typed`, `Dismissed`, `LockChanged`;
  `TimelineModel.Picked`; `TreeReorder.Moved`; `ToastQueue.Posted`, `Closed`; `InputHistory.Changed`; `CommitPath.Committed`,
  `Settled`, `TargetRemoved`, `ObserverFailed`; `UndoStack.Failed`. A second subscriber never silences the view.
- **Owner callbacks stay single:** a delegate that decides or performs what the widget does belongs to its owner and is set once:
  `Allow` (Choice, Stepper, Transfer), `ReorderModel.IsFixed`, `UndoStack.Guard`, `DialogModel.OwnerAlive`, `OnConfirm`,
  `OnCancel`, `OnOther`, `ComboModel.Group`, `CommitPath.Edited` (the window's save), and the host's state of a control:
  `EnabledWhen` (Choice, Stepper, Combo) and `ValueModel.ReadOnlyWhen`.

## Undo and redo

Each window has an undo stack over its commits, `w.Undo` (`Headless.UndoStack`, tested in MechJebLibTest), and every
window's stack is in one history, `KodeWindow.History` (`Headless.UndoHistory`).

- **Opt-in:** a stack records nothing until its view calls `w.UndoButtons()` (or sets `w.Undo.Recording`), after setting its
  guard; a window whose setters engage a flight mode doesn't opt in, or marks those targets `Undoable = false` (PORTING.md).
- **An entry is a commit:** a gesture (a slider drag with its track click, a held repeat button, a field's edit session) is
  undone at once. A commit that changed nothing is not an entry, nor is a target that isn't `Undoable` (`MasterDetail`'s row,
  `ColorPicker`: the targets that don't persist), nor a `Nested` commit (an outer setter's side effect).
- **An undo writes through the target** (`target.Write(old, ChangeSource.Undo)`): the path records it with the source
  `Undo`, observers and the bridge see it, and the stack records no entry for it, so a redo stays possible.
- **A target's state:** when a control's value isn't the whole of its change, the view gives the target an `IUndoState`
  (`target.State`): the commit keeps the state before and after, and the undo restores it. An entry is then a change of the
  state: typing that hasn't reached it is no step. The node editor's Δv and time fields write texts; their state is the
  node's burn and time, so undoing a + moves the node back, and a typed Δv is a step once Enter applies it to the node.
- **Stale and guarded:** before writing, the stack checks the control still shows the entry's value, or for a state target
  that the state is still what the change (or the last redo) left: a gizmo drag since makes the entry stale. A state's
  `Restore` can refuse too (the node was executed). A stale entry writes nothing and is dropped. `w.Undo.Guard = target => …`
  holds an undo while the owner forbids it (the node executor flying a node): the entry waits (`Blocked`).
- **By actor:** `w.Undo.Undo(ChangeSource.Agent)` and `KodeWindow.History.Undo(ChangeSource.Agent)` revert an agent's (or a
  test's) own latest change; the filter goes by actor, so `Pointer` and `Keyboard` are both the player. An entry whose control
  someone else changed since is refused (`Conflict`). An undo's commit has the source `Undo` and, as its actor, who undid (the
  player's click on the icon, an agent through a host's scope).
- **Re-entrancy:** an undo or redo asked while another writes (from an observer or a setter) returns `Busy`; a write that throws
  keeps its entry and returns `Failed` (logged). The stack records each commit before `AnyCommit`'s observers see it.
- **Clearing:** a new edit drops the redo entries of its actor and those on the same control; a removed target (a destroyed
  row) takes its entries with it; 50 entries per window; a rebuilt window (a language switch, a layout change) starts empty,
  because its targets and keys are new (the old stack leaves the history when its view is destroyed). A field edit going on
  across the rebuild becomes the new stack's first entry, from the value before the edit, once it changes the value again
  in the rebuilt window (focus recovery, below); an edit ended there with nothing more typed makes no commit in the new window.
- **The UI:** `w.UndoButtons()` adds undo and redo icons to the title bar, greyed when there is nothing to do or the guard
  holds it. There are no undo keys (Design notes). The Maneuver Planner and the Node Editor have the icons.

## A field across a rebuild (focus recovery)

A field being edited keeps the keyboard when its window is rebuilt: `RebuildRequested`, a language switch, the section headers
setting (`Headless.FocusRecovery`, tested in MechJebLibTest; KodeKit's side is `FieldFocus` on every field and
`KodeWindow.Focus`).

- **When:** `KodeView.Destroy(rebuilding: true)` calls `w.RememberFocus(module)` before the window goes, and `KodeView.Build`
  calls `w.RecoverFocus(module)` once the new one is built. Only a destruction the host follows with a build of the same module
  remembers (`RebuildRequested`, a language switch, the section headers setting); a window closed for good (a vessel switch,
  "Restore factory default settings" recreating the modules, a destroyed core) ends its field's edit at once with
  `w.EndFocusedEdit()`, as a focus loss, while its view and module are still there. Any KodeKit host does the same with its own owner object. With no field
  focused, both cost one check and allocate nothing.
- **What:** the field's text as typed (also when the view keeps typed text apart from the model, as the Settings scale field
  does), its caret and selection, its text at focus (what Escape puts back), and its edit's open commit.
- **Which field:** by its stable name where it has one (`FocusKey` "Kind=name"): the name the view gave it
  (`field.Named("item:" + id)`: a custom window's editable items), also its target's `Id`. Otherwise by its kind and place in
  the build ("Kind:place"): the lazy panel or section it is in (`LazyPanel`, a lazy `Section`, numbered when the window makes
  it, not when it is first shown) and its order there. A target `Id` taken from its label is not used: two fields of one kind
  and label in one panel would share it (the second gets none), and a field found by its place is checked against its value
  (below), which an Id isn't.
- **Not another field:** a field found by its place must also show the same value (`FocusCheck`: its target's value
  text, which typing has already set, or the edit's text at focus: a view that keeps the typed text apart until the
  edit ends, as the Settings scale field, shows the model again once rebuilt): a rebuild that added or removed a field before it puts another value's field at that
  place, and that one is `Mismatched`: it gets no edit, and the old field's held actions run as at a focus loss. A field the
  view named is found by its name alone, wherever it moved.
- **The names of a control:** `CommitTarget.Key` ("Kind#n", the order of creation in one window instance) names it within the
  window for its undo entries and logs; `CommitTarget.Id` (its label's key, or the view's name) names it for an observer (the
  agent bridge); `FocusKey` (the view's name, else the place) names it across rebuilds. A view that names a field gives both the same name.
- **Input history:** a field opted into its input history records nothing while its edit is held: handed over, the rebuilt
  field records the edit's real end (not the text typed so far, which the old field's deselection settles); ended, the held
  commit is recorded then.
- **One edit, one commit:** the remembered field holds back its end-of-edit actions (its `onEndEdit` listeners: a view's
  typed value applied on focus loss, the node editor's apply). When the rebuilt field takes the edit over they are dropped, and
  the new field's run once, at Enter, Escape or focus loss. Its group carries on the old commit (`ContinueGroup`: `Old` from
  before the edit, `Replaces` the old commit), so the rebuilt window's undo stack has one entry for the whole edit.
- **Gone:** no field of that name, two of them, or one hidden (the planner showing another operation): no field gets the
  keyboard, and the old field's held actions run as at a focus loss. Focus never moves to a neighbour (Design notes).
- **The lock:** the new field takes its own lock when it is selected, the old one's goes with its field: the lock is held across
  an immediate rebuild (`RebuildRequested`, a language switch: the window is built again in the frame it is destroyed). A rebuild
  the settings ask for (the section headers) destroys the windows in that frame and builds them in the next: the lock is
  released for that one frame. An edit not recovered by the next frame is dropped (its window was closed).
- **Not a rebuild:** a skin change restyles the windows in place (the field stays, with its focus); a lazy panel hidden
  (the planner's operation switch, a folded section) hides its field, which ends its edit and releases the lock (no recovery when
  the panel shows again).

## Recent values in a field (input history)

A field can offer the values the player committed in it before: while it has the keyboard, Up shows an older value and Down a
newer one (`Headless.InputHistory` and `InputHistoryBrowser`, tested in MechJebLibTest; KodeKit's side is `FieldHistory` and
`KodeWindow.InputHistory`).

- **Opt in per field:** `EditFields.Field(...).History("planner.apoapsis")` (also `EditUi.Row`, `OpUi.LabeledField` and
  `AscentUi.SimpleBox` take a `history` key). Opted in: Ascent Guidance's target altitude (PSG periapsis and classic orbit
  altitude share `ascent.altitude`), apoapsis and inclination; the planner's New periapsis/apoapsis/semi-major axis/inclination
  and its burn time ("X from now", the altitude); the Warp Helper's time and lead time.
- **The key** names what the field holds and is chosen by the view: the same in every language, rebuild and MechJeb version,
  so the saved lists stay with their quantity. Not the target's `Id` (a localized label in places) nor the field's place in the
  build (focus recovery's name, which moves when a window's layout changes). Fields of one quantity share a key (Change
  apoapsis and Change both's New apoapsis).
- **The walk:** the first Up keeps the text in the field (the typed text) and shows the most recent value; values equal to the
  typed text or to the field's text are passed over. Down past the most recent brings the typed text back. Typing ends the walk.
  The value shown is typed into the field as a key would (the model has it at once, in the edit's commit), the caret at its end:
  Enter commits it, Escape puts back the text from before the edit, as for any edit.
- **What is recorded:** the field's settled commit of the player (Enter, or focus loss) that changed the value and parses. Not an
  agent's (the bridge's source scope), not the program's, not an undo's (`ChangeSource.Undo`, whoever asked), not one made inside
  another control's setter. A value already in the list moves to the front; a list keeps 8 values, the history 64 keys (the key
  recorded into least recently goes), values up to 40 characters.
- **Keys:** plain Up and Down only while the field has the keyboard, so KSP's keyboard lock is held and the arrows never reach
  the camera; with no focused field they are KSP's. Shift+Up/Down keep TMP's selection; with Ctrl or Alt nothing happens. Not
  on a stepper's field, whose Up and Down nudge, a time field's, whose Up and Down step its segment, or a multi-line field's, whose
  Up and Down move the caret (`History` leaves each unchanged; a field made multi-line after its `History` ignores the keys). A
  field's scope with several owners gives each only the keys it routed (`KeyScope.Route`). `FieldHistory.Step(older)` does what the keys do, for a host with no keys (the
  agent bridge, a test); it types as the player unless the host wraps it in its source scope (`CommitPath.As(Agent)`), so the
  bridge must, or the edit it commits is recorded as the player's.
- **The caret:** with a value to show, Up/Down show it with the caret at the end; with nothing to show (no list, or Down when not
  walking), TMP's own caret jump happens (Up to the start, Down to the end). Nothing on screen says Up/Down recall values.
- **Lifetime:** one history for the game (`KodeWindow.InputHistory`): a rebuilt window, another window and another scene offer
  the same lists. `KodeHost` saves it with MechJeb's global settings (`MechJebModuleSettings.InputHistory`, an `InputHistory`
  node in `mechjeb_settings_global.cfg`, one `FIELD` per key) and reads it from the first global settings loaded in a game
  session; Restore factory defaults clears it.
- **Cost:** the component is enabled only while its field has the keyboard (no per-frame cost otherwise); a step of the walk
  allocates nothing; a record that changes a list makes the settings node again (a few hundred bytes, once per edit).

## Input widgets on models (text field, switch, check box, Switch3, slider)

Each input widget draws a headless model, tested in MechJebLibTest: the model is the control's commit target's `Model` (and a
field's `FieldText.Model`), and a click, a key and an agent's call run the same model code. The value side is shared: a
`ValueModel<T>` holds the getter, the setter (the commit target's `Set`, which takes the source), the `enabled` check, an
`Allow` owner callback, what is shown (`Shown`, `Version`, the `ValueChanged` event the widget repaints on), `LastSource` and `LastReason`.
Each widget's model adds thin rules:

| Widget | Model | Rules |
|---|---|---|
| `EditFields.Field`, the stepper's field, a dialog's prompt | `TextFieldModel` (`TextCommit.AsTyped`) | the edit opens when the field is selected and is one commit (the session, focus to the end); each typed text is written at once and the field shows what the value kept; Enter and a focus loss end it; Escape writes the text the edit began with back (the model reverts: TMP's own restore is off); validity is the value's own check, read once a frame |
| `EditFields.InlineEdit` | `InlineEditModel` (`TextCommit.AtEnd`, a `TextFieldModel`) | typing changes a draft; Enter or a focus loss writes it once; Escape drops it; an invalid draft is refused at Enter (see below) |
| `Switch`, `SwitchRow`, `Toggle`, the property grid's switch rows; `CheckBox`; `Chip` | `ToggleModel` (`ToggleKind.Switch`, `CheckBox`, `Chip`) | one setter call and one commit per change; `Flip` turns the value as it is now; a refused change puts the toggle uGUI moved back |
| `Switch3` | `Switch3Model` | a click on another third sets it; the knob's own third calls nothing; a position outside is refused |
| `Slider` | `SliderModel` | clamped to its range (and a step grid when it has one); a press and its drag are one gesture and one commit (`BeginDrag`, `EndDrag`); its keys only through a keyboard scope |
| `RangeSlider` | `RangeSliderModel` | two thumbs that never cross and stay `MinGap` apart; a press on the track moves the nearer thumb; one drag is one gesture and one commit (`BeginDrag(thumb)`, `EndDrag`); its keys only through a keyboard scope (see "Numbers") |

- **For a host without a pointer or keys** (the agent bridge, a test): `ToggleModel.Flip(source)`, `Switch3Model.Pick(i, source)`,
  `SliderModel.BeginDrag()`, `Set(v, source)`, `EndDrag()`, and a field's `TextFieldModel.Begin()`, `Type(text, source)`,
  `Submit(source)` or `Cancel(source)`. The widget shows the result in the same frame (a toggle, a knob, a handle) or at the
  next sync (a field not focused shows the model's text). These calls take the source as an argument; `CommitPath.As` is only
  needed around a widget's own uGUI handler.
- **Keys:** the models handle Space and Enter (toggles), Left/Right/Home/End (Switch3) and the arrows, PageUp/PageDown,
  Home/End (slider), for a host that routes them through a keyboard scope. KodeKit routes none of them: a clicked toggle or
  slider doesn't take KSP's keyboard, and the slider's uGUI navigation is off, so the arrows (KSP's camera keys) never move it.
- **TMP's privates:** only `m_ShouldActivateNextUpdate` is touched, cleared when an edit ends in the frame it opened (TMP
  would select the field again in its next `LateUpdate`; no public member clears it). The text at focus is the model's
  (`Original`, `Resume` for focus recovery), not TMP's.
- **Cost:** each widget's sync is the model's getter call and a compare: nothing allocates.

### Time field (KspCalendar, TimeFieldModel, `EditFields.TimeField`)

A time in seconds, a duration or a date (UT), edited as segments in one text: `1y 23d 04:05:06`. The calendar is the host's
(`KspCalendar`: seconds per day and per year, `KspCalendar.FromLengths(day, year)` for a year that is not a whole number of days;
`EditFields.CurrentCalendar` calls the host's `EditFields.Calendar`, which MechJeb's `KodeHost` sets to KSP's date formatter's
`Day` and `Year`, so a calendar mod's lengths hold as in MechJeb's other times; Kerbin's without a host. The model never reads KSP). A date counts years and days from 1, a duration from 0. Not used by a MechJeb window yet (later: the maneuver planner's
"at time", the node editor's UT).

```csharp
EditFields.TimeField(w, row, "#MechJeb_Planner_Lead", () => ed.leadTime, v => ed.leadTime = v, TimeFieldMode.Duration);
EditFields.TimeField(w, row, "UT", () => ut, v => ut = v, KspCalendar.Earth, TimeFieldMode.Date, out TimeFieldModel model);
```

![](doc/Flat_Time_field.jpg)

A duration, and a date (Kerbin's calendar) with the keyboard in it: its day segment selected, the one Up and Down step.

`Headless.TimeFieldModel` (on a `ValueModel<double>`) holds the rules: the five segments (the focused one a `ListNav`: Left and
Right, no wrap, an edit starts on the year); Up/Down step the focused segment and write at once (reason `Step`: 59 s + 1 is 1 m 0 s,
a day past the year's last is the next year's first, nothing goes below 0); a digit fills the segment (the first replaces what it
showed) and moves on once it is full (3 digits for the day, 2 for hours, minutes and seconds, the year never); a unit letter or a
separator (space, `:`, `.`, `,`, `y d h m s`) ends the segment; Backspace empties it (0 at the commit); digits that arrive in one frame are typed one by one; a text typed or pasted over several characters parses as a whole
through the one `Parse` (`1y 23d 4:05:06`, `4:05:06`, `5:06`, `1h 30m`, `3600`, `-` for none with `AllowNone`), and a text that
doesn't parse stays as typed, `Invalid` (a total over a billion years doesn't parse; a date's year or day of 0 is the first, as an emptied segment is). Enter or leaving the field commits (`Enter`, `FocusOut`), Escape reverts (`Escape`), writing the original back only when a step of the edit changed the value. Enter on a text that doesn't parse keeps the edit open (`TextFieldModel.KeepInvalidOpen`).
`Format` writes into a `CharBuffer` and allocates nothing.

The view is one `TMP_InputField` on a `TextFieldModel` (written as typed) over the time model's text: the model's focused segment is
the field's selection, a click or a moved caret focuses the segment under it, and Up/Down/Left/Right come through the field's
`FieldKeyboardLock.Route` (the field's lock keeps them from KSP's camera). Typing and pasting go through `TimeFieldModel.Type`, which
reads the whole text TMP reports. The commit target's model is the `TimeFieldModel`: the bridge lists a `time` control (`set` with a
text, `nudge [+n|-n] [year|day|hour|minute|second]`).

### Number field with a range (NumberModel, NumberRange, `EditFields.Field(..., range:)`)

A field whose number must stay in [min, max]. A number out of the range is `Invalid` (red, as a text that doesn't parse) and is
**not written**: the value keeps its last good number. MechJeb declares a setting's range once, where the setting is declared
(`EditableRanges.Min(new EditableDouble(20), 0)`, `EditableRanges.Of(ed, -180, 180)`, in the stored unit), and `EditUi.Range(ed)`
hands it to every field on that editable (`EditUi.Field`, `Row`, `Grid`, `OptionRows.Field` and `Switch` draw the number model;
`EditUi.Inline`, written at the end, takes the range in its `parses` check and refuses such a text at Enter); views don't repeat it.
A whole number takes one too (`EditableRanges.Min(new EditableInt(10), 1)`: read by its own parse, which drops a point, so "1.5" is
15), and an angle's parts (`EditableRanges.Of(new EditableAngle(0), 90)`: degrees ±90, minutes and seconds ±60, each part checked
alone). The range is the instance's: code sets `.Val` (an angle `.Set(x)`), never a new editable.

```csharp
EditFields.Field(w, row, () => text, s => text = s, 50, range: new NumberRange { Min = 0, Parser = ed.TryParse });
g.Field(label, () => ed.Text, s => ed.Text = s, 50, "s", null, FieldKind.Number, new NumberRange { Min = 0, Max = 100 });
```

`Headless.NumberModel` (on a `ValueModel<string>` of the value's text) holds the rules: a typed text that parses (the host's
`NumberParser`; invariant culture by default) to a number in the range is written at once (reason `Typing`), any other text is held in
the draft with its `Problem` (`NotANumber`, `BelowMin`, `AboveMax`). Enter on a held text keeps the edit open
(`TextFieldModel.KeepInvalidOpen`), a focus loss drops it (the field shows the value again), Escape writes the original back when
typing changed the value (reason `Escape`: the view sends the text field's write-back to `NumberModel.Cancel`). With no edit open the value's own text is checked once per text, so a value out of the range set by code
or loaded is red too (MechJeb doesn't fix a saved value on load). Opt-in `Step`: Up/Down nudge on the grid of `Step` from `Min`,
stopping at the ends (reason `Step`). Opt-in `WriteAtEnd` (`NumberRange.WriteAtEnd`), for a value whose every write is costly
(the UI scale rescales every window): while the edit is open typing and nudges change only the draft, and Enter or a focus loss
writes a valid draft once; a refused text writes nothing, not even its last good prefix ("1" of "10"). Without a range,
`EditFields.Field` is the plain field, unchanged.

The view is the time field's: one `TMP_InputField` on a `TextFieldModel` (written as typed) over the number model's `Shown`. The
commit target's model is the `NumberModel`: the bridge lists a `number` control with its `range` and `invalid`, `set` types the text
into the field, and a number out of the range is refused with no commit ("below its minimum 0"). The bounds in `range` and in a
refusal are the formatter's text (`NumberModel.TextOf`), so they read in the unit typed: `EditUi.Range`'s formatter divides by the
editable's `Multiplier`, and a percent stored as 0..1 lists `0..100`.

**A stepper with a range:** `w.Stepper(...).Range(EditUi.Range(ed))` on the part `Stepper` returns, drawn or headless (`StepperModel.Range`, null by default). The range is in the
stepper model's unit: its text's, and `add`'s deltas (the editable's stored value, so `ed.Val += d`). A typed number out of it is not
handed to the model: the open edit shows it red until a good text, a nudge or the edit's end. A nudge, scrub or wheel stops at the end,
writing the end as the range's formatter's text (no `add` that lands a hair off), and does nothing there; with a range, a text that is
no number takes no step. The bridge's `stepper` lists the `range`, and a `set` out of it is refused naming the bound.

### Multi-line text (`EditFields.Field(...).MultiLine(lines)`)

`TextFieldModel.MultiLine` (opt-in, off by default: a field is one line unless asked) makes Enter insert a line and **Ctrl+Enter** (Cmd+Enter on
the Mac) commit; leaving the field commits, Escape reverts, as for one line. `MaxLines` (0: no limit) refuses a line past it. In a
focused field the field's lock keeps the keyboard, so any modifier is safe (Design notes); the field's `Route` for Enter reads Ctrl when
the key comes. Only the line break of Ctrl+Enter is dropped (Ctrl held and Enter down that frame): a paste (Ctrl+V, which TMP types a
character at a time with Ctrl held) keeps its line breaks. The agent's `set` with more lines than `MaxLines` is an error and writes
nothing.

```csharp
EditFields.Field(w, row, () => note.Text, s => note.Text = s, 300, kind: FieldKind.Text).MultiLine(4);
```

![](doc/Flat_Multi_line_text.jpg)

The view is the same field with `LineType.MultiLineNewline`, word wrap and its text from the top left, **`lines` rows high whatever its
text** (a field's text growing never resizes the window's layout, FINDINGS rule 1), the text scrolling inside it with TMP's own caret
scrolling. A stepper's field and an inline edit are returned unchanged.

### Forms (FormModel, `w.Form`)

A settings window that should write its values together, and only once they are valid: the fields edit **drafts**, and a footer's Apply
writes them all as one change. Opt-in: a value never given a form behaves exactly as before.

```csharp
KodeWindow.FormView form = w.Form(p, out FormModel model, "#MechJeb_Settings");
form.Field("#MechJeb_Name", () => s.Name, v => s.Name = v, 160, validate: t => t.Length == 0 ? "a name is required" : null);
form.Stepper("#MechJeb_Min", () => s.Min.ToString(), t => s.Min = int.Parse(t), () => 1, 60);
form.Switch("#MechJeb_On", () => s.On, v => s.On = v);
form.Slider("#MechJeb_Gain", () => s.Gain, v => s.Gain = v, 0, 1);
model.AddRule(() => model.ValueOf<int>("min") < model.ValueOf<int>("max") ? null : "min must be below max");   // reads the drafts
form.Footer();                                                         // the form-wide error, Defaults, Revert, Apply
// an existing widget joins with .InForm(w, model, "name"), or .InForm<TC, V>(w, model, "name", validate, defaults)
w.Switch(row, get, set, "#MechJeb_On").InForm(w, model, "on", errorParent: column);   // errorParent: where the error line goes
```

![](doc/Flat_Form.jpg)

The name emptied and min raised over max, then Apply pressed: the form is submitted, so every error shows (the field's under it,
the rule's above the footer), and Apply stays disabled.

- **The draft** is on `ValueModel<T>`: `Draft(form, name, validate, defaults)` makes it a field. Its `Set` checks the same refusals
  (disabled, read-only, `Allow`) and keeps the value in the form's buffer instead of calling the setter. `Value` and `Shown` are the draft
  while `Dirty`, else the getter's value, so a live change shows until the player edits that field (the next `Sync`). A set of the live value
  drops the draft; so does a live value that comes to equal it (`Sync`, the form's `Sync`, Apply), so a field is never dirty with nothing to
  write. `Revert()` drops it, `ApplyDraft()` writes this one. A draft makes no commit: the field's commit target records nothing until
  Apply.
- **`FormModel`:** `Dirty` (any draft), `Valid` (each field's validator on the value it shows, and each `AddRule`), `Apply(source)`,
  `Revert(source)`, `Defaults(source)` (each field's default as a draft; Apply is still needed; a field with none keeps its value),
  `Submitted`. Apply is refused with nothing written while invalid, clean or when a dirty field can't be written (read-only now), and its
  first attempt submits the form: every field is touched, so every error shows. Revert drops the drafts, the touches and the submit.
  `ValueOf<T>(name)` is the value a field shows (its draft while dirty), which a rule reads: a rule that read the module's value would
  not see a draft. A field whose commit target is removed (its control destroyed: `ForgetTargets`) leaves the form with its draft and error;
  a window rebuilt makes a new `FormModel`, and the old one's drafts go with it.
- **One commit, one undo step:** the form is a commit target of kind `Form` (`new FormModel(path)`; `w.Form` does it). Its value is a
  `FormSnapshot` of the fields' live values (value equality), so an Apply is **one** commit whose setter writes every changed field; the fields'
  own commits inside it are `Nested`, which the undo stack leaves out, and an undo writes the old snapshot back: one step puts every field
  back, a redo applies again. `FormModel()` with no path writes the fields at Apply and records nothing. An Apply writes only the
  fields that held a draft when it began, so a clean field that another field's setter changed (a preset that sets a gain) keeps
  that change whatever the fields' order; an undo or a redo writes every field that differs from its snapshot.
- **Errors:** `FieldError` per field: `Error` (the validator's text for the value shown), `Touched` and `Shown` (`Error` once touched).
  A text field is touched when the player leaves it (`onDeselect`; typing is no visit), a switch, a slider and the other no-focus
  widgets by their first change. `FormErrorShown` is the failing rule's text once any field is touched or the form submitted.
- **View:** `w.Form(parent, out model, label)` returns a `FormView`: `Field`, `Stepper`, `Switch`, `Slider` build the existing widget in a
  labelled row and give it an error line under it (a bad-toned text, there only while the error shows); `Footer()` adds the form-wide
  error line and an `ActionBar` (Defaults, Revert, Apply: Apply is disabled while clean or invalid, Revert while clean, Defaults while
  no field has a default). `.InForm` covers the widgets on a `ValueModel`: `Switch`, `Toggle`, `CheckBox`, `Switch3`, `Slider`,
  `EditFields.Field`, `RangeSlider`, `EditFields.TimeField`. `.InForm` draws no error line unless given `errorParent` (the layout the line goes
  in, as `FormView`'s rows have one); the field's `FieldError` is `model.ErrorOf(name)`. **A stepper has no value model** (its model is text and nudges that call the
  module's own add), so `FormView.Stepper` keeps the draft text itself and a nudge adds the step to the number in the draft
  (`parse`/`format`, invariant by default, 15 significant digits so `0.1 + 0.2` shows `0.3`); a draft makes no commit, so Apply is the
  one undo step. A nudge touches the field and reports the source of the button or key (Pointer, Keyboard); typing is reason Typing and
  touches nothing: the error shows when the field loses focus.
- **Parts and the bridge:** `form` (a group, Invalid while not valid), `error` (the form-wide error) and `error.<field>` (a status each,
  there only while shown), `apply`, `revert`, `defaults` (buttons). `ControlInfo.Error` is a field's shown error (`error` in the bridge's
  JSON, an optional property: protocol 2 holds) and, for the form (kind `form`, value `clean` or `dirty`), the form-wide or first field
  error; its actions are `apply` (says why when refused), `revert` and `defaults`. A refused `apply` says why: not valid (with the shown error), nothing to apply, or the dirty field that can't
  be written now (disabled or read-only; `FormModel.BlockedField`), which also keeps Apply's part Disabled.
- **Cost:** a draft set and a sync allocate nothing; the form's `Sync` (once a frame, from `Footer()`) runs the validators and rules:
  they must not allocate either. Apply, Revert, Defaults and an undo box the values (once per gesture).

## Where a field's text lines up (FieldKind)

A field says what it holds, and that sets its text's horizontal alignment; its vertical alignment stays as it is (top in a
plain field, middle in the stepper's box):

| Kind | Alignment | Fields |
|---|---|---|
| `FieldKind.Number` (the default) | right, like the read-outs of a value column, so the digits of fields under one another line up | every field on a MechJeb editable (`EditUi.Field`, `EditUi.Row`, `EditUi.Grid`, `EditUi.Inline`: an `IEditable` always holds a number, or `EditableIntList`'s numbers), `OptionRows`' limiter fields, and the views' own number fields on a `.Text` (refresh rates, inclination, Max AoA, UI scale, phasing altitude, docking distances, waypoint radius, speeds and coordinates, the flight recorder's history size) |
| `FieldKind.Text` | left | names and titles (Custom Window Editor title and header, waypoint route name), the editor's item filter, a dialog's prompt (the drop-down's filter and the command palette's query are TMP fields of their own, left-aligned, not `EditFields.Field`s) |
| `FieldKind.Centred` | centre | the stepper's field, between its - and + buttons |

- **Where it is decided:** at the factory. `EditFields.Field`, `EditFields.InlineEdit` and the property grid's `Field`,
  `Switch` and `InlineEdit` take `kind`, `FieldKind.Number` when left out, since most of MechJeb's fields hold numbers; a view passes
  `kind: FieldKind.Text` for a text field (a name, a title, a filter, a prompt). `Stepper` passes `Centred`.
- **A number wider than its field** (after the field widened to 1.6 times its width): out of an edit it shows its start, so
  its sign and leading digits stay visible (the field lines it up on the left while it overflows); in an edit TMP scrolls the
  text to the caret in either alignment, and the field goes back to its alignment once the value fits (a centred stepper value too). The check runs when the
  text changes and when focus changes, never per frame.
- The combo box's value on its closed button is on the left, like its list's rows; the `[<] entry [>]` form (MechJeb's "no
  drop-down menus" setting) keeps its entry centred between the arrows: it has no list to match.
- `EditFields.Align(input, kind)` sets it on a field made another way (it changes the text's and the placeholder's
  horizontal alignment only, once: a restyle sets the font, size and colour, not the alignment).

## A read-out edited in place (inline edit)

A value shown as text that turns into a field when clicked, in place (`Headless.InlineEditModel`, tested in MechJebLibTest;
KodeKit's side is `EditFields.InlineEdit` and its `InlineEdit` component; `PropertyGrid.InlineEdit` for a grid row). On a
MechJeb editable only: `EditUi.Inline(grid, label, editable, unit, width, colour)`, whose parse check is the editable's
`Parses(text)` (`EditableDoubleMult`, `EditableTime`, `EditableInt`).

- **Use:** a window that is mostly read-outs, where a field per value would make it read as a form: custom info windows draw
  their editable items with it (the Rover's Speed and Heading, the Hoverslam settings, the RCS balancer precision). Where a
  value is edited often and has − and +, keep the Stepper (the node editor's Δv and time shift).
- **The read-out is the field:** one `EditFields.Field` drawn as text (its box hidden, a thin rule under the value, the box
  shown on hover), so opening the edit changes no rect and the window doesn't move. Anything that gives the field the keyboard
  opens the edit: a click, focus recovery's take-over after a rebuild, a host's `InlineEdit.Open()`.
- **Typing goes to the draft only:** nothing reaches the value until the edit ends. Enter or a focus loss writes the draft once
  through the field's commit target (kind `InlineEdit`), one settled commit, unless it equals the value's text. Escape drops
  the draft: no write, no commit, nothing recorded. That differs from `EditFields.Field`, which writes every key. The draft is
  cleaned as the editable keeps its text (`normalise`; `EditUi` passes the editable's `Normalise(text)`, its junk strip): a
  letter typed shows nothing, as in a plain field ("1x5" shows 15). A double keeps `e` (scientific notation), so "15e" stays
  and doesn't parse.
- **What ends an edit as a focus loss (and writes the draft):** a click anywhere else, the 3D scene included; the window closed
  or anything else hiding the field during the edit (TMP ends the edit from its `OnDisable`). A field hidden before TMP gave it
  the keyboard (the frame after the click) drops the edit instead: nothing was typed yet.
- **Invalid text:** red while it doesn't parse (checked when the draft changes); Enter is refused and the edit stays open with
  the keyboard; a focus loss ends the edit with the value as it was.
- **The value changing during the edit:** a draft not typed in yet follows it (and Escape returns to the new value); once the
  player typed, the draft is kept and wins at Enter (`Stale` says the value moved).
- **Read-only:** the `enabled` check false dims the read-out and takes no click; becoming read-only during an edit ends it
  without writing.
- **With the other items:** the field's keyboard scope keeps KSP's keyboard lock until Enter or Escape is up (Escape opens no pause menu);
  `.History(key)` works on it (Up/Down walk the draft, the commit at Enter is recorded); the commit lands in the window's undo
  stack when the window opts in (`UndoButtons()`; custom windows don't: their toggles can engage an autopilot); focus recovery
  carries an open edit across a rebuild.
- **For a host without a pointer or keys** (the agent bridge, a test): `InlineEdit.Open()`, the field's text for typing,
  `Submit()` (as Enter) and `Cancel()` (as Escape).
- **Cost:** the read-out's per-frame sync allocates nothing (an enabled check and the look, restyled only on a change).

## Keyboard scopes (who has the keyboard)

Anything that takes the keyboard (a focused field, an open drop-down, a dialog, the command palette) opens a keyboard
scope: a `KeyboardScope` component on an object that lives as long as its owner, on one shared stack
(`Headless.KeyboardScopes`, tested in MechJebLibTest). A field's is `FieldKeyboardLock`, made by `EditFields.Field`; a
`ComboBox` has one on its button.

- **The lock:** an open scope holds KSP's `ControlTypes.KEYBOARDINPUT` under its own lock id (`KodeKitField_<id>` for a
  field, `KodeKitScope_<id>` otherwise), so a key typed there doesn't also fly the vessel. Closed, it keeps the lock until the
  frame after and until Escape and Enter are up (KSP opens its pause menu on Escape's key-up). Disabled or destroyed (its
  window hidden or closed), it lets the lock go at once; a scope whose owner is gone is removed from the stack.
- **The keys:** the top scope alone gets the keys it routes (`Configure(routes, takesNavigation)`, then the scope's `Key`,
  `Typed` and `Dismissed`): Up, Down, PageUp, PageDown, Home, End, Left, Right, Tab, Enter, Escape and typed letters and
  digits (a scope reads Shift itself). Escape closes
  the top scope only. A key held as the top changes reaches the new top only once it came up: the Escape or Enter that ended a
  field doesn't also close or pick in the drop-down under it. A field routes only the keys its helpers ask for
  (`FieldKeyboardLock.Route(keys, handler)`: a stepper's Up, Down, PageUp and PageDown, the input history's Up and Down, a
  prompt's Tab; TMP reads the text keys itself) and covers the scopes under it. Every key a KodeKit widget reads comes this way:
  a stepper under a dialog doesn't nudge, and no helper reads `Input` for its keys.
- **A drop-down's filter** is a field of the drop-down's scope, not a KodeKit field: no scope or lock of its own (the popup's
  holds the lock and routes every key; the field types its letters), no commit target, no focus recovery. It takes the keyboard
  back after Enter with no match or a click on the scrollbar only while the popup's scope is on top: a dialog opened over the
  open list keeps the keyboard, and letters typed then don't filter the list under it.
- **uGUI's navigation:** off while an open scope takes it (a drop-down: the arrows and Enter would move and submit an unseen
  EventSystem selection), put back when the last one closes. A field leaves it on. Another mod's copy of KodeKit turns the same
  event system's navigation off for its own scopes, so the value to put back is shared (`Headless.SharedOff`, tested in
  `SharedOffTests`): the first copy to turn it off saves the value it finds in an inactive object under the event system
  (`KodeKit.NavigationOff`, with a child `saved:<value>` and a child `claim:<assembly>` per copy that wants it off), and the last
  copy to close puts that value back and deletes the record, in either order. Each copy alone used to save the value it found,
  so a copy that turned it off after another saved "off" and, closing last, left it off.
- **API:** `Lock()` opens the scope on top, `UnlockAfterKeys()` closes it, `Unlock()` drops it at once; `Locked` and `LockId`
  for tests; `KeyboardScope.Scopes` is the stack (`Top`, `OpenScopes`, `LockWanted`, `NavigationOff`).
- **Cost:** nothing runs per frame while no scope holds a lock: one shared driver reads the keys and lets locks go, enabled only
  then. A field's scope has no update of its own.

## Keyboard shortcuts (opt-in, windows and flight commands: ShortcutMap, ActionRegistry, `Shortcuts`)

A chord (a key, alone or with Shift or Control held, either side: a bare F8 is a chord) bound by the player to an action of the shared registry
(`Shortcuts.Actions`, a `Headless.ActionRegistry`: id, label, kind, `Run`, `Available`; the command palette reuses it). An action
can also carry a group and an English search name (`InGroup`), a condition with the reason it can't run (`When`), the times it
has a meaning at all with the reason it hasn't (`ListedWhen`: Disengage while nothing is engaged), a preview of what it does
(`Previewing`: it changes the flight) and a tag (`Tagged`); `Available` is listed and both conditions, `Reason` the player's words
for why not. MechJeb registers every menu window as a toggle (`window:<module type>`, `window:custom:<name>`; `MuMech.UI.WindowShortcuts`)
and, once at the host's start, its flight commands (`MuMech.UI.MechJebCommands`, kind `Command` with a group: the ascent autopilot,
Smart A.S.S., Smart RCS, the nodes, Translatron, landing and PANIC, the same ids as the command palette's), which act on the core
of now (their modules found again on a vessel switch and on "Restore factory default settings"). A key pressed for a command that
can't run now says why in a toast (once per press; nothing while MechJeb's UI is hidden). MechJeb saves
the bindings in its global settings (`UiShortcuts { SHORTCUT { action, chord, twice, repeat } }`, the last two only when the
player set them; a custom window's name is saved with `%XX` for
`{ } = / %`, a newline, a tab and a space at either end, which ConfigNode would read as syntax or trim). Two custom windows with
one name share one id: the registry keeps the first, so the chord toggles it and the other can't be bound until it is renamed.
**None is bound by default.** A key for a flight command engages what the player bound it to (the user's decision of 2026-11-28,
which replaced item 17's "no action engages an autopilot").

- **The rules** (`Headless.ShortcutMap`, tested in MechJebLibTest): every key a chord presses, its modifiers included, is tested
  against the keys KSP reads at run time: every `KeyBinding` of `GameSettings` (its statics and the custom axes' keys) but
  MODIFIER_KEY, read by reflection, plus a table of keys KSP's code reads itself (`ShortcutMap.KspHardCoded`: Tab, the editor's Ctrl/Cmd+Z and +Y,
  Delete, Insert, BackQuote, the wheel keys, the menus' arrows, the space centre camera's 0-3, PageUp, PageDown and C, the Mission Builder's Backspace and Ctrl+C/V, MODIFIER_KEY+L, +X and +F12 with whatever MODIFIER_KEY is, and the system's Alt+F4). So Left
  Shift and Left Ctrl (KSP's throttle) are refused and Right Ctrl is not, unless the player bound it. **Left Alt chords are
  allowed** (user, 2026-11-28): MODIFIER_KEY (Left Alt and Right Alt by default) is read by KSP only with other keys, which are
  refused through their own bindings (the trim keys, warp, quicksave) or the table (L, X, F12), so Left Alt+O binds (K is
  KSP's RCS translation). EVA's walk/run toggle (`EVA_ToggleMovementMode`, Left Alt by default) reserves no modifier key: only a
  kerbal on EVA reads it, and every Left Alt press toggles it there anyway (a main key it is rebound to stays reserved). Right Alt and
  AltGr chords are refused (AltGr sends Left Ctrl too, KSP's throttle down), and Command or Windows chords (the system's); Escape,
  Enter and Tab are the windows' own keys. Two actions on one chord is refused at bind time. A refusal comes with its reason (`ChordCheck`: the
  problem, the binding's name or the code's file and line, the other action); `Shortcuts.Describe` says it in words for the player: KSP's own localized name of the binding where KSP has one ("W is KSP's \"Pitch Down\" key."), else "a key KSP uses"; the field names and file:line stay in the code and the log. A binding whose action is gone (a custom window renamed or deleted) shows as "missing window <name>" and has its own Clear in Settings, like every listed binding.
- **Live check:** the keys are read again on `GameEvents.OnGameSettingsApplied`: a KSP key rebound onto a bound chord leaves the
  binding in place, shows it as conflicting (the menu draws its chord in the Bad colour, the Settings row says why) and stops it
  firing until the key moves away. A saved chord that KSP reads now is kept the same way.
- **When nothing fires:** while a keyboard scope holds its lock (`KeyboardScope.Scopes.LockWanted`: a field, a drop-down, a
  capture), while the game is paused (`FlightDriver.Pause`: the pause menu, KSP's settings and key capture opened from it,
  the space centre's menu; the pause lock leaves `PAUSE` out of the full mask), while KSP's whole keyboard lock is taken (`(LockMask & KEYBOARDINPUT) == KEYBOARDINPUT`; never `IsLocked`, which any
  partial lock such as Alt+L's stage lock trips), while uGUI's selected object is a text field or an IMGUI control has the
  keyboard, under any popup layer (a drop-down's list, a context menu, a dialog), and when the action can't run (MechJeb's UI
  hidden, the window not in the menu). A chord fires with exactly its modifiers held.
- **A second press** (`UiAction.PressedTwice(byDefault)`, `SecondPress`; `ShortcutMap.AsksTwice`, `SetTwice`): a key for a
  command that engages an autopilot or can't be brought back runs it on a second press within `SecondPressWindow` (2 s); the first
  press arms it (`ShortcutOutcome.Armed`, `Map.Armed`) and MechJeb shows the command's preview in a toast ("… Press LAlt+K again
  to do it."). Another bound chord, the time running out and a vessel switch (`Disarm`) disarm it; the second press checks again
  that the command can run, and one that can't run never arms. MechJeb's defaults (`MechJebCommands.KeyRules`): a second press
  for Engage, Smart A.S.S.'s targets, Smart RCS's Zero relative velocity, Execute node(s), landing and PANIC; never for the stops
  (Disengage, Abort, the Off commands) or the windows; off for Translatron's modes and steps. The player turns it on or off per key.
  Remove all nodes has none: its key asks in a dialog (`UiAction.ByKey`), as what can't be undone does.
- **Repeat while held** (`UiAction.RepeatsWhileHeld`, `ShortcutMap.Repeats`, `SetRepeat`): a key the player set to repeat, for
  a repeatable command (Translatron's speed ±1 m/s), runs it again while held, first after `RepeatDelay` (0.4 s), then every
  `RepeatInterval` (a held button's 0.2 s) (`ShortcutOutcome.Repeated`). Letting go, another modifier, a keyboard scope, a layer,
  a capture or the command turning unavailable stops it; a key that asks for a second press doesn't repeat. Time is the host's
  `Map.Clock` (unscaled seconds).
- **Capture:** the Keyboard shortcuts window (`MuMech.UI.ShortcutsView`, `MechJebModuleShortcutsWindow`, in the menu's Tools and
  from the Settings group's "Keyboard shortcuts…" button): every action on a row, grouped (the flight commands by autopilot, "(in
  flight)", then the windows, then "Missing windows" for a binding whose window is gone), with a search field (the name, the
  English name, the key) and a "Bound only" switch. A row's key button starts the capture; its "…" button opens a popover
  (`w.Popover`) with the key, Change and Clear, "Press twice to run" where the command allows it, "Repeat while held" for a
  repeatable one, and why the command can't run now. A refused key and a conflict are said on a line under the row; "Clear all
  keys…" asks in a dialog. The rows are built again only when the actions change: a binding's change shows live (texts made once per
  binding version), so an open popover stays open. The capture holds a keyboard scope (KSP's keyboard lock) until every key is up,
  so the key pressed to try a chord doesn't also fly the vessel; a modifier alone waits for the key; Escape or a click cancels. The
  menu shows a bound chord after its window's entry, the command palette after its row's tag.
- **Names:** a key shows as KSP's settings screen names it (the keyboard layout file's KEY_MAP, else the KeyCode's name:
  `RightControl+Y`); a chord is saved by KeyCode names, the same on every layout.
- **Cost:** a shared driver (`KodeKitShortcuts`) runs only while a chord is bound or a capture is on; it calls `GetKeyDown` on
  the bound keys only, and reads the modifiers only when one went down (and each frame while a repeating key is held). A poll
  allocates nothing, a second press and a repeat neither. MechJeb's `WindowShortcuts.Follow` runs every frame from KodeHost: two compares, and the window list's signature once a second.

## Command palette (PaletteModel, `CommandPalette`, MechJeb's `PaletteCommands`)

Type to find a window, an autopilot or a maneuver node command and run it. It opens from the menu's "Command palette…" button,
or from a keyboard shortcut bound to its action (`palette:open`, kind `UiActionKind.Command`, in Settings > Keyboard shortcuts);
**no key is bound by default**.

- **The model** (`Headless.PaletteModel`, tested in MechJebLibTest, `PaletteModelTests`): the commands (`PaletteCommand`: id,
  label, English key, run with a `ChangeSource`; `.When(can, why)`, `.Confirm(whatItDoes)`, `.Tagged(text)`, `.ListedWhen(show)`),
  the query, the results (`FuzzyFilter`'s ranking over the label and the English key, every command that can run before every
  one that can't), the highlight, the armed command and the status line. Enter runs a command that doesn't change the flight and
  closes; on a command that changes the flight (`Confirm`) the first Enter arms it and shows what it will do, the second runs it
  (its availability checked again). A click on a row is an Enter on it, but a second pointer click on the armed row runs it only
  `ClickConfirmDelay` (0.5 s, by the model's `Clock`) or more after the first, so a double-click arms and runs nothing; Enter
  runs at once, and the agent's `pick` has no delay. Typing, moving the highlight, a click on another row, Escape and any close
  disarm. A command that can't run is listed greyed and Enter on it shows its reason; it never runs. A run happens after the
  palette closed, inside `CommitPath.As(source)`. A closed palette drops its commands (their delegates reach the modules and the
  vessel) and keeps only the last run's id and label (`LastRunId`, `LastRunLabel`).
- **KodeKit** (`CommandPalette`): a window on its own overlay (`PaletteOrder`) near the top of the screen, over a full-screen
  blocker (a click outside closes it), a layer of the popup stack (a scene change closes it; the shortcuts pause). It owns the
  keyboard through a `KeyboardScope` (KSP's keyboard lock, kept until Escape and Enter are up): letters typed there don't fly the
  vessel, Space doesn't stage, Escape doesn't pause. The scope routes Up, Down, Page Up, Page Down, Enter and Escape to the model;
  the TMP field types the query (any character, spaces and IME text included) and keeps the keyboard while the palette is open.
  The scopes give no typed text to a scope in the frame it became the top, so a chord that types a letter (P, Right Shift+P)
  opens it with an empty query. `MaxRows` (10) pooled rows show the results around the highlight; a click on a row is an Enter
  on it (with the click delay above). Its driver runs only while
  it is open: the window's syncs and a `Refresh` twice a second (no garbage when nothing changed); closed, it costs nothing.
- **MechJeb's commands** (`MuMech.UI.PaletteCommands`, the rows made from `Shortcuts.Actions`), listed flight commands first when the
  query is empty (the windows would fill the first rows otherwise): every window of the menu (its tag says Open or Close window),
  and in flight the flight commands of `MuMech.UI.MechJebCommands`: the ascent autopilot (Engage, with its target orbit in the
  preview; Disengage while engaged), Smart A.S.S. (Off, Kill rotation, Node, Prograde, Retrograde, Normal±, Radial±, Surface
  velocity±, Up; unavailable while another autopilot steers), Smart RCS (Off, Zero relative velocity; the second needs a target),
  the nodes (Execute next, Execute all, with Δv and time to the node in the preview; Abort while executing; Remove all), Translatron
  (Off, Keep vertical speed, Zero speed, Speed ±1 m/s, Kill horizontal speed; its modes unavailable while other autopilots have
  the throttle, as its action groups), landing (at KSC, somewhere; not while landed) and PANIC (Translatron's abort, or stopping
  it). All of these but the windows ask for the second Enter. Career tech locks are followed as the action groups and the
  toolbar's Execute Node do: the ascent commands need Ascent Guidance unlocked, Smart A.S.S.'s need Smart A.S.S., Smart RCS's need
  Smart RCS (the module and its window), Execute next, Execute all and Remove all need the Maneuver Planner, Translatron's and
  PANIC need Translatron, landing needs Landing Guidance; a locked command is listed greyed, "not unlocked yet". Abort is never
  locked. A row shows the key bound to its command, or to its window (`Shortcuts.HintOf`).
- **zh-cn and other languages:** the query matches the localized label character by character (the matcher has no word
  boundaries in Chinese, so a run of characters matches as a subsequence), and the English key too, so "ascent" finds 上升制导.

## Dialogs (confirmations, prompts and messages)

A modal dialog asks before a destructive action, or for a short text: `Dialogs.Confirm(owner, title, message, confirmText,
onConfirm, destructive = true)` and `Dialogs.Prompt(owner, title, message, initial, valid, confirmText, onConfirm)`. `owner` is
the button that opens it. `Dialogs.Message(styleFrom, title, message, okText = null, onClose = null)` tells the player something
they must see (an action refused, with the list of why): one OK button, no Cancel (`DialogModel.CancelText = null`); Enter, Escape and
OK close it, and `onClose` runs however it closed. It has no owner: `styleFrom` (any object of a window, or null) gives only its
scale and theme (`DialogModel.StyleFrom`), so the message stays when that window closes (a window that closes on commit can still
say why), at that window's last scale and theme. A message taller than `Dialogs.MaxMessageShare` (60 %) of the screen scrolls inside
the dialog (`DialogView.MessageScroll`). The behaviour is `Headless.DialogModel` and its `Headless.DialogQueue` (tested in MechJebLibTest);
`KodeKit.Dialogs` draws them.

- **Look:** a window centred on the screen, on its own canvas on `dialogCanvas` (sorting order +105, `Overlay.DialogOrder`: above the combo
  popups and the toasts, under the tooltips; see Overlays below), at the owner's scale (MechJeb's UI scale, followed while open) and in the owner's theme (a custom window's
  Compact). The confirm button is Danger for a destructive dialog, Primary otherwise. A dimmed full-screen blocker behind it
  takes every click meant for the windows, the toasts and the game; a click there does nothing. KodeHost's hover check counts an open dialog,
  so MechJeb's click-through lock is on.
- **Answer:** once: confirm (its action runs), cancel, the optional third button, or dismissed (no action). It has no close
  button: Cancel is the way out (a message's Escape dismisses it). Its owner hidden or destroyed (its window closed or rebuilt) dismisses it, and so does a scene change.
  A prompt's confirm is disabled while its text isn't valid.
- **Keyboard:** the dialogs' own `KeyboardScope` (Enter, Escape, Tab, Left, Right, navigation off), which outlives each dialog:
  KSP's keyboard lock while one is open (a digit doesn't fire an action group), released once Escape and Enter are up (Escape
  never pauses). Enter presses the focused button; the focus starts on the default one, which is Cancel for a destructive
  dialog (Tab, Shift+Tab, Left and Right move it, with a frame in the accent, and wrap; in a prompt Tab also goes into
  and out of the field, which then takes or lets go of the keyboard). Escape cancels. Opening a dialog ends
  any field's edit; a prompt's field takes the focus, on top of the dialog's scope: its Enter confirms, its Escape cancels in one
  key. Over an open drop-down the dialog's scope is on top: Escape closes the dialog, a second one the list. While the focus is on
  the field and the dialog is the top layer, a selection cleared or moved outside the dialog (a click on empty space) goes back to the field.
- **One at a time:** a second, different question waits in a queue (at most 8) and shows when the first ends; the same question
  again (same owner and title: a second click) is refused.
- **For a host without a pointer or keys** (the agent bridge, a test): `Dialogs.Queue.Current` is the model shown
  (`Confirm(source)`, `Cancel(source)`, `Press(stop, source)`, `Input`, `Result`, `LastSource`); `Dialogs.View` is what is
  drawn (`Window`, `Blocker`, `Button(stop)`, `Field`).
- **Uses:** Delete window (the custom window editor) and Restore factory default settings (the Settings window).
- **Cost:** nothing runs per frame while no dialog is shown or waiting (the dialogs' driver is off). A dialog is built when it
  opens and destroyed when it ends.

## Overlays (what draws over what)

Every overlay is a canvas nested in `dialogCanvas` with its own sorting order, all from one table in `Overlay.cs`, so no two
share an order (two canvases of the same order draw in the order they were made in, which is no decision):

| Order | Overlay | Why there |
|---|---|---|
| +110 `TooltipOrder` | the tooltip | it explains whatever is under the pointer, a dialog's buttons too |
| +105 `DialogOrder` | a dialog and its blocker | modal: nothing under it takes a click |
| +103 `ToastOrder` | the toasts | over the windows and popups, under a dialog: its blocker dims them and takes their clicks, so a toast never takes a click through a modal dialog, and a toast posted by a dialog's action (Delete window, Restore factory defaults) shows as the dialog goes |
| +102 `PaletteOrder` | the command palette and its blocker | over a context menu, under the toasts and dialogs |
| +101 `MenuOrder` | an open context menu | over a drop-down's list (a menu opens only from a window), under the toasts and dialogs |
| +100 `PopupOrder` | an open drop-down's list | over every window |
| 0 | the windows | |

Toasts are dimmed under a dialog, not hidden (Design notes). A new overlay takes a free order in that table. `Overlay.Setup`
adds the copy's `KodeKitHost.OverlayOrderOffset` to each order (0 in MechJeb), so another mod's copy of KodeKit, 20 apart, never
shares an order with these.

### Where a popup goes and what closes it (PopupPlacer, PopupLayers)

`KodeKit/Headless/PopupPlacer.cs` and `PopupLayers.cs` hold the rules, without Unity, tested in MechJebLibTest
(`PopupPlacerTests`, `PopupLayersTests`); `KodeKit/Popups.cs` is the shared stack (`Popups.Layers`), its scene hook and the
conversions (a RectTransform's box in a space, a rect's own box).

- **Placement** (`PopupPlacer`, canvas units, y up, `FrameBox`): `Place(anchor, width, height, screen, scale, side, align, offset,
  margin)` puts a popup of its own (unscaled) size, drawn at `scale`, on its preferred side of the anchor (a rect, or a point as a
  rect of no size), flips it to the opposite side when the preferred one has no room and the other has (neither: the side with
  more room), then slides it whole onto the screen (a popup larger than the screen keeps its top-left corner on it). It returns
  the box, the side, and whether it flipped, was clamped and fits. `Centre` (a dialog, on whole units), `Corner` (the toast
  stack, `margin` in), `Clamp` (the tooltip) and `MaxHeight` (the tallest list: the larger room below or above, less a margin,
  with a floor) are the other placements.
- **Who uses it:** a drop-down's list (`ComboBox.PlaceUnderButton`: below its button, left edges lined up, at the button's
  scale; `ComboBox.Placement` is the last result), a dialog (`DialogView`, centred at its owner's scale; `Placement`), the
  toast stack (in its corner each time it is drawn or rescaled; `Toasts.Placement`). The tooltip keeps its pointer placement
  (below-right of the pointer, not anchored, not scaled) and shares only the clamp.
- **Dismissal** (`PopupLayers`): each open popup is a layer (`Popups.Push(owner, modal)`) and tears itself down in the layer's
  `Dismissed(reason)`. A press outside every popup (a drop-down's blocker, `Popups.OutsidePressCatcher`) closes the top layer
  only; a press inside a lower layer closes the layers above it; a modal layer (a dialog) takes the press and nothing closes, and
  no press closes a layer under it. Escape stays the keyboard scope's: the popup's scope closes its layer
  (`PopupDismiss.Escape`). The owner closing or hidden closes its layers (`OwnerClosed`; the drop-down's button going inactive),
  a scene change closes them all (one `onGameSceneLoadRequested` hook), and a layer opened from another (`parent`) closes before
  it. Each layer closes once, with its reason (`PopupLayer.Reason`). The dialog's own rules (its owner polled, the queue) stay
  `DialogModel`'s; its layer puts it on the stack so a drop-down opened over it closes first.
- Nothing runs per frame: a list is placed when it opens and when its filter changes its height, a dialog when its size or
  scale changes, the toast stack when it is drawn.

### Hover cards (a rich tooltip: HoverModel, `Tooltips.Add` with a builder)

A hover card is a tooltip with content: a small vertical panel on the tooltip's canvas that a builder fills when it opens.
`KodeKit/Headless/HoverModel.cs` holds when tooltips and cards open and close, without Unity, tested in MechJebLibTest
(`HoverModelTests`); `Tooltips` (`Tooltip.cs`) drives it from the triggers' enter and exit events, any pointer press and the time.

- **Timing** (`HoverModel`): the pointer resting on a target waits the open delay (`Tooltips.Delay`, 1 s, as GuiUtils); leaving
  counts after the close delay (a tooltip: none, so it hides at once; a card: `Tooltips.CardCloseDelay`, 0.15 s), and
  coming back to the same target before then is as if the pointer never left (a gap between two cells of a row); entering another
  target while the card closes switches to its card at once, with no second wait (down Delta-V Stats' rows). A press of any
  button closes the card and drops the wait until the pointer leaves and enters again. A target that goes away (disabled,
  destroyed) closes its card at once. The card catches no pointer, so there is no "pointer on the card" rule.
- **API:** `Tooltips.Add(go, card => { card.Title(...); card.Value("#label", ct => ct.Append(...)); card.Text(...); }, key,
  anchor)`. `Title` is one bold line, `Text` a line that wraps at `Tooltips.CardMaxWidth` (300, the tooltip's cap, in the
  card's units), `Value` a "label  value" row whose value is written into a `CharText` when the card opens and then every
  `Tooltips.LiveInterval` (0.25 s, 4 a second) while it is shown: the writer must not allocate, so a shown card costs no garbage
  per frame. A value row's label keeps its width (its minimum is its measured width) and the value takes the rest,
  wrapping. A list whose rows are reused closes the card when the card's row is bound to another item (`VirtualList.RowBound`,
  `Tooltips.Close`), as the custom window editor does. Objects that share a `key` share one card (`TableGrid.RowCards`: every cell of a row); `anchor` gives the box the
  card opens beside (default the target's rect; `Tooltips.BesideWindow(row)`: the row's height across its window, so the card
  covers none of the window). A builder that adds nothing shows no card (a tree's branch row).
- **Placement and look:** `PopupPlacer.Place(anchor, size, screen, scale, Right, Start, offset 4, margin 4)`: right of the
  anchor, flipped left when there is no room, clamped on screen; placed again when a live value changes its size. It is drawn at
  its window's scale (the trigger's scale over the canvas's, as a drop-down's list) and in its window's theme (`ThemeOf`, a
  compact custom window's too), the theme's Tooltip panel look. It is not a popup layer: it takes no press and closes on any.
- **A card that follows the pointer** (`Tooltips.FollowCard`, `MoveFollowCard`, `EndFollowCard`): the same panel, opened at once
  by its owner, placed beside the pointer and kept until the owner ends it (a graph's read-out: "Graphs: the values under the
  pointer" above). While it shows, no tooltip or hover card opens.
- **Uses:** the custom window editor's two item lists (`InfoItemCard`: the item's name, its live value when a shown custom window
  or a running module computes it, else "not computed", its description, tooltip and category; showing a card never calls a
  getter nothing else calls, nor adds a module user) and Delta-V Stats' stage rows (`StageStatsTable.StageCard`: the stage, its
  engines by part, its Isp in the atmosphere and in vacuum and its burn time, live).
- **The model** (`Headless/TooltipModel.cs`, MechJebLibTest `TooltipModelTests`): `Tooltips` holds one `TooltipModel`
  (`Tooltips.Model`), which owns the `HoverModel` (`Timing`, also `Tooltips.Hover`) and passes the pointer's enters, leaves,
  presses, cancels and ticks to it, raising `Changed(HoverChange)` for the view to draw. It also holds what the view reported
  showing (`ShownText`, `CardOwner`, `CardLabel`), the text that follows the pointer (`Follow`, `FollowText`; `Tooltips.FollowPointer`
  calls it), and the card's live-value timer (`LiveDue`, `StartLive`). A trigger's text, key and anchor are a `TooltipTarget`
  (`TooltipTrigger.Target`; the trigger's `Text`, `Card`, `Key` and `Anchor` read and write it). Its parts (`IPartProps`): the
  trigger (always there, Expanded while a tooltip or card shows) and the tip (`PartRole.Tooltip`, labelled with its text, or a
  card's first title; there only while shown). The card that follows the pointer (`FollowCard`) is not a hover, but the view
  reports it (`FollowCardOpened`): `CardOwner` is a target for its owner, `CardFollows` is true and the tip is there until it
  closes (`CardClosed`). Where the tooltip stands (below-right of the pointer, a card beside its anchor) stays in the view (`Place`, `PlaceCard`).
- **For tests and the agent bridge:** `Tooltips.Hover` (the model: `Hovered`, `Shown`, `Waiting`), `ShownCard`
  (`HoverCard.AllText`, `Values`, `Updates`), `CardPanel`, `CardTrigger`, `CardPlacement`, `CanvasRect`, and `Tooltips.Press()`
  (a press as `Update` reads one).

### Previews (a hovered entry shows its effect: PreviewModel, `ComboBox.EntryHovered`)

`KodeKit/Headless/PreviewModel.cs` (`PreviewModel<T>`, MechJebLibTest `PreviewModelTests`) says when an entry hovered in an open
list previews its effect, without Unity; the host computes and draws the preview on `Previewed` and removes it on `Reverted`.

- **Rules:** a preview never sets the value (the model takes no setter; `Commit` only ends the preview, the list's own pick sets
  it); hovering an entry (the pointer, or the keyboard's highlight) waits `Debounce` (0.15 s) and `Tick(now)` starts it if the
  entry is still hovered, so sweeping a list computes nothing; one preview at a time (another entry ends the shown one at once and
  waits again); an entry the host's predicate refuses previews nothing and ends the shown one; leaving the hovered entry, `Revert`
  (Escape, the list closing, its owner disabled or gone, a vessel or scene change) and `Commit` end it; a pointer leave of an entry
  the keyboard moved away from changes nothing; `Enabled` false (the setting's default) previews nothing and ends the shown one;
  `Invalidate` previews the shown entry again (its inputs changed).
- **The list's side** (`ComboBox`): `EntryHovered(item, source)` (a row's pointer enter, `KodeWindow.Pointer`; a key, a typed
  letter or the filter moving the highlight, `Source(Keyboard)`; not the highlight the list opens with), `EntryLeft(item)` (a
  row's pointer exit; a virtual row bound to another entry under the pointer reports a leave and an enter, and closes its card),
  `Picked(item, source)` after a pick, and `Model.Closed`. `ComboBox.EntryCard = (item, card) => ...` gives each row a hover card
  beside the list (a builder that adds nothing shows none).
- **Use: the Maneuver Planner** (`ManeuverPlannerView.PreviewOnHover`), behind Settings > Windows > "Preview maneuvers on the map"
  (`MechJebModuleSettings.UiPlannerPreview`, off by default). Only operations that opt in (`Operation.Previewable`, internal and
  false by default, so another mod's operation and Advanced Transfer are out): Circularize, Apoapsis, Periapsis, SemiMajor,
  Eccentricity, Ellipticize, Inclination, Lan, Longitude, ResonantOrbit, Plane, KillRelVel, Lambert. The planner's
  `ManeuverPreview` (MechJeb2, not KodeKit) computes through `Operation.PreviewNodes` (the operation's current settings; no
  `ErrorMessage` change, no log, every exception caught; never `PlaceNodes` or `PlaceManeuverNode`), chains the burns'
  `PerturbedOrbit`s and draws them with `GLUtils.DrawOrbit(..., dashed: true)` from the core's post-draw queue: only in the map
  view, only while the planner's window is shown, for the vessel it was computed for; cleared on a vessel change and a scene
  change; computed again when the starting orbit, the target, the planner's nodes or mode change, and once a second of game time.
  The row's card shows the burns' total Δv (or why there is no burn) and the time to the first burn, live: a card that opens at once (the pointer moving on from another row's card) fills in when the debounced preview is computed.
- **For tests and the agent bridge:** `ManeuverPlannerView.Preview` (the model), `OperationList` (the combo), the planner window's
  `Preview` (`MechJebModuleManeuverPlannerWindow.Preview`: `Shown`, `Operation`, `DeltaV`, `BurnUT`, `Burns`, `Error`, `Orbits`, `Computes`, `Draws`, `LastComputeMs`,
  `LastDrawMs`).

### Context menus (a right-click on a value or a title: MenuModel, ContextMenuTrigger, ContextMenus)

`KodeKit/Headless/MenuModel.cs` holds a menu's entries and the rules that close it, without Unity, tested in MechJebLibTest
(`MenuModelTests`); `KodeKit/ContextMenu.cs` draws it (`ContextMenus`, one menu open at a time) and opens it
(`ContextMenuTrigger`). The menu is **pointer-only**: it takes no keyboard lock and reads no key.

- **Entries** (`MenuEntry`): `Item(label, source => action, enabled, check)`, `Caption(label)` (a line naming the entries under
  it, never picked) and `Separator()`; a label is a text or a '#key'. `enabled` is asked when the menu is drawn (a greyed row) and
  again on a pick. An optional `Name` names the entry for tests and the agent bridge.
- **Rules** (`MenuModel`): opening a menu closes the open one (`Replaced`); a menu with no action opens nothing. Picking an enabled
  action closes the menu, then runs it with the pick's source (`KodeWindow.Pointer`, or an agent's); a disabled entry, a caption or
  a separator does nothing and the menu stays. A press of any button outside it closes it (`OutsidePress`) and still reaches what
  is under it: there is no blocker. The pointer outside its box (plus an 8-unit margin) for `LeaveDelay` (1 s) closes it
  (`PointerLeft`); back in time keeps it. Any key going down closes it (`KeyPress`) and is not taken: a flight key still flies,
  Escape still pauses KSP (on its key up). Its owner hidden or destroyed, and a scene change, close it (it is a layer of
  `Popups.Layers`). Each menu closes once, with its reason (`LastClose`).
- **The trigger** (`ContextMenuTrigger`, `IPointerClickHandler`): a click of the right button that was no drag (uGUI's `dragging`
  flag, and the release within `EventSystem.pixelDragThreshold` of the press: uGUI sends the click after a drag when the pressed
  object is also the dragged one, a title bar, or when nothing under it takes drags). A right drag stays KSP's camera
  and `DragHandle` ignores every button but the left, so it moves no window either. `KodeWindow.ContextMenu(go, label, entries)`
  puts a trigger on an object and, when it has no graphic, a `RaycastArea` (catches the pointer, draws nothing): add menus only
  where they are wanted, since every raycast target is tested on each raycast over its canvas.
- **Drawing** (`ContextMenus`): its own overlay canvas (`Overlay.MenuOrder`), a panel in the window's look and theme (a compact
  custom window's too) over a dark opaque backing of the same shape (it sits over a window's values, whatever the windows'
  opacity), at the window's scale (followed while open), its corner at the pointer (`PopupPlacer.Place` with a point anchor, below, flipped
  above or left when there is no room, clamped on screen). Entries are list rows with navigation off, so no entry is ever the
  EventSystem's selected object. The panel has a `WindowBehaviour` for the usual click-through lock while hovered
  (`ContextMenus.Hovered` for a host that owns the lock: `KodeHost.MouseOverWindow`), which keeps the keyboard.
- **Every action has a second path:** the menu gathers what exists elsewhere, so it is never the only way to do something (Design notes).
- **Uses:** a window's title bar (`KodeWindow.TitleMenu`): each title icon (named by its tooltip, greyed while the icon is) and
  Close while the close button is shown (a window without one, the MechJeb menu, gets no Close, and with no entry no menu opens);
  a dialog turns it off. A window adds entries of its own with `AddTitleMenuItem(entry)` (after the icons, before Close): a custom
  info window's Copy values as Markdown (its title as a heading, then a Name and Value table of its read-outs as drawn at its last refresh, `InfoItemWidgets.ShownText`:
  `InfoItemMenu.WindowMarkdown`; the second path is the window editor's Copy values as Markdown for the edited window: the values that window draws while it
  is open (`DrawnValue`, which the window's view sets), else only values something computes anyway, "not computed" for the others). A value row of a custom info window (`InfoItemMenu`): the item's name, Copy value (to the
  clipboard, with a toast; also the window editor's Copy value button on the selected item), Show in the window editor (the window
  edited, the item selected, its category's list filtered to it; also the window's Edit icon), and the other custom windows under
  "Add to a custom window:" (greyed when they hold it; also the editor's lists). The add goes through the editor module's
  `AddItem(window, item)` as one commit of that window's item list (an `ItemList` target on the read-out's window, labelled with
  the target window's title, its undo state the list), so `AnyCommit`, `AnySettled` and the agent bridge's feed see it. A click-through or overlay window has none: its
  rows catch no pointer (the view is built again when either changes).
- **For tests and the agent bridge:** `ContextMenus.Model` (entries, `LastClose`, `LastPicked`, `Describe`), `Trigger`, `Panel`,
  `Layer`, `Placement`, `Rows`, `Buttons`, `CanvasRect`, `OpenCount`, `Open(trigger, screen)`, `Pick(index)`, `Close()`;
  the leave and press rules read the pointer through `PointerInput` (the input module's source), so a test that drives the menu by
  events puts the pointer there with an `inputOverride` on the module.

### Menus: submenus, menu bar, split button, popover, shortcut hints, hold to confirm (MenuModel, MenubarModel, SplitButtonModel, PopoverModel, ButtonModel)

Opt-in widgets and extras (ui-sdk roadmap item 39, group `menus`). No MechJeb window uses them; a context menu with no submenu,
hint or radio entry, a button with no hold, a palette with no bound shortcut and a tooltip with no hint are as they were. Tests:
`MenuSubmenuTests`, `MenubarModelTests`, `SplitButtonModelTests`, `PopoverModelTests`, `ShortcutHintTests`, `ButtonHoldToConfirmTests`.
Every one of them is **pointer only**, as the context menu: no key moves between entries, triggers or into a submenu (the arrows
would be KSP's camera keys while a window is only hovered), no shortcut is bound by default, and no widget here opens a keyboard scope.

- **Submenus** (`MenuEntry.Sub(label, entries, enabled)`, `MenuModel.Submenu`, `OpenSub`, `HoverEntry`, `GraceDelay`): a submenu entry
  opens a child `MenuModel` (its own `OpenState`; `Parent`, `Root`) beside the entry, and the parent stays open. A pick opens it, and so
  does the pointer resting on the entry (`HoverEntry(index, x, y, now, source)`, which the view calls each frame with the entry under
  the pointer). One child at a time (opening another closes the first with `Replaced`); closing a menu closes its child first with
  `OwnerClosed`, and a pick in a child closes the whole chain with `Picked`, innermost first, then runs the action; each menu above
  the child also gets `LastPicked` and `EntryPicked` with the index of its own entry that holds the chain (the submenu's entry), before
  the action runs. A press outside the chain closes the root with `OutsidePress` and its submenus first with `OwnerClosed` (a child's
  own layer dismissal by that press closes the root, not itself). A submenu with nothing to pick is Disabled. Parts: the entry is
  `Expanded` while its menu is open, and a `submenu` slot (a menu part) is there while one is.
- **Escape closes a menu through the popup layer:** a menu owns no keyboard scope, so while one is open its host (the context menu's
  driver, a bar's or split button's `MenuHost`) reads `KeyboardScope.EscapeWentDown` and dismisses the root's layer with
  `PopupDismiss.Escape` (the submenus' layers go with it as `ParentClosed`): the menu closes with `CloseReason.Escape` and the source
  `Keyboard` (`MenuClose.KeyPress` in `LastClose`, which has no name of its own for it). Any other key still closes it as `KeyPress`.
  The key is not taken (KSP pauses on Escape as before).
- **A menu entry's states are the model's part flags, painted by a `PartBinder`** (no state is painted by hand): Disabled (the
  button's `interactable` and the skin's dimmed alpha), On (a checked or radio entry that is on: the text and the left bar) and
  Expanded (an entry whose submenu is open, a bar's open trigger), which the binder (`expandedAs: StyleFlags.Highlighted`) paints as
  `Highlighted`. An entry's enabled and checked functions are the host's, so the open menu repaints once a frame (no allocation).
- **The grace path:** a pointer that leaves the open submenu's entry for another entry of the parent keeps the submenu while it stays
  inside the triangle from where it left to the submenu's near edge, for `GraceDelay` (0.4 s): a diagonal move toward the child
  crosses the entries between. Outside the triangle, or after the delay (`Tick`), the entry under the pointer takes over (its own
  submenu opens, or the child closes with `PointerLeft`). The pointer on the child, or on any menu of the chain, is not "outside": the
  leave delay, a press and a key work on the root. Allocation-free.
- **Radio entries** (`MenuEntry.Radio(label, group, run, isOn, enabled)`): an action checked by the host's `isOn` (so one of a `group` is on);
  the menu keeps no state of the group. A pick runs the action and closes the menu, as any action.
- **Menu bar** (`w.Menubar(p, out MenubarModel model)`, then `bar.Add(label, () => entries, enabled)`): triggers in a row, each owning
  a `MenuModel` (`MenubarModel.MenuAt(i)`); a press opens its menu under it (the entries are asked at each open), a press on the open
  one closes it, and while one is open the pointer resting on another trigger moves the menu there (`HoverTrigger`; the first is told
  `Replaced`). The menu's leave delay is off: it stays until a press, a key or the owner closes it. A press on a trigger is the
  trigger's own click, not an outside press. Parts: `menubar` (a group), `trigger.i` (a button: `Expanded` while its menu is open,
  `Disabled` while its enabled function says so); one binder over the trigger slot paints each trigger (a `list-row.menu` part, the
  menu entry's look), once a frame since a trigger's enabled function is the host's. Escape closes the open menu as above.

  ![](doc/Flat_Menu_bar_submenu.jpg)

  File open, and its Recent submenu opened by the pointer resting on the entry (Expanded: the selected text).
- **Split button** (`w.SplitButton(p, entries, out SplitButtonModel model, remembersLast, defaultIndex, label)`): two joined cells, the
  main action (`model.Button`, a `ButtonModel` labelled with the default entry's label, Disabled while that entry is) and an arrow that
  opens `model.Menu` over every entry under the two; like a menu bar's, that menu has no leave delay (`LeaveDelay` infinite: a
  press outside, a key or a pick closes it, not the pointer resting on the arrow). `RemembersLast` makes the entry picked from the menu the default
  (`DefaultChanged`); the main part's own press never changes it. The default is always an action entry (a pick in a submenu raises the
  root's `EntryPicked` with the submenu entry's index, which never becomes the default). Parts: `button` (Disabled), `arrow`
  (`Expanded` while the menu is open: the pressed tint, painted as `Highlighted`), each a role part painted by one binder, which also
  repaints every frame because the default entry's enabled function is the host's. The label is set directly when the default changes
  and by one relocalize registered at build. The arrow's tooltip and name are `#MechJeb_NewUI_SplitButtonMore`.

  ![](doc/Flat_Split_button_open.jpg)
- **Popover** (`w.Popover(trigger, build, closeOnOutside, modal, minWidth, label)` returns a `PopoverModel`): a press on `trigger` (a button)
  opens a panel under it that `build(parent)` fills with the window's own widgets, built once at the first open and shown and hidden
  after that (the widgets register their commit targets and relocalizing with the window once; their syncs run only while the panel
  is open). A press outside closes it (`OutsidePress`, through the popup stack's blocker, which takes the press), as does the
  trigger's own press (the blocker is under the panel only: a press on the trigger is an outside press, so it closes, never reopens),
  its window hiding (`OwnerClosed`) and a scene change. `modal: true` keeps the blocker and takes the press with nothing closing, so
  the panel's own content closes it (`model.Close`); `closeOnOutside: false` (not modal) has no blocker: the press goes on to what is
  under it and the trigger's press closes it. It opens **no keyboard scope**: held open it would keep KSP's keyboard from the player,
  and its fields take theirs while edited; `model.Key(Escape, source)` closes it for the bridge and the tests only. The host that
  owns the click-through lock reads `KodeWindow.MenusHovered` (an open popover's panel, a menu bar's or split button's open menu).
  Parts: `trigger` (`Expanded` while open: the trigger's part, a role part when it has none, in the pressed tint through a binder),
  `panel` (a dialog, there only while open). The panel's background is a `Styled` look (a skin switch repaints it though the panel
  is kept), and an open panel is drawn again at its window's scale when that changes, as the menus are.

  ![](doc/Flat_Popover_open.jpg)

  The panel open under its trigger (Expanded: the pressed tint), with a label, a field and a switch of the window's own.
- **Shortcut hints** (`ShortcutMap.HintOf(actionId, keyName)`, `Shortcuts.HintOf(actionId)`): the keys bound to an action as short
  text, `RCtrl+F8` (every key, the modifiers too, by the name function: `ShortcutKeys.ShortName` when none is given, the host's
  localized names otherwise; `Shortcuts` gives the modifiers `#MechJeb_NewUI_KeyRShift`... and the main key KSP's settings name), empty
  while the action has no chord (none is bound by default) or its chord collides with a KSP key now (it doesn't fire). Right Shift
  can't be in a chord (KSP's `Editor_zoomScrollModifier` has it as its secondary key), so the example chord is `RCtrl+F8`. Made once
  per binding version and name function, one table per function (callers with different functions don't clear each other's; at most
  8 functions are kept), then kept: asking again allocates nothing. `MenuEntry.Hinted(map, id)` / `Hinted(() => text)` and
  `PaletteCommand.Hinted(...)` carry it; a menu draws it as key chips at the row's right, the palette after the row's tag, and
  `TooltipTrigger.Hint` / `TooltipTarget.Hint` as a second line under a tooltip's text.
- **Key chip** (`KodeWindow.KbdChip(p, "RCtrl+F8")`): one framed chip per key (a `kbd` styled part: a thin frame and dim text).

  ![](doc/Flat_Menu_entries.jpg)

  A menu bar's Edit menu: a hinted entry (its key chips at the right), a disabled one, a checked one, a caption and three radio
  entries (one on).
- **Hold to confirm** (`ButtonModel.HoldToConfirm`, `HoldSeconds`; `KodeWindow.HoldToConfirm(button, model, seconds)`): off by default. A press
  (`BeginHold(now, source)`) starts the hold, `Tick(now)` moves `Progress` (0 to 1) and runs the action once at 1 (under the press's
  source, reason `ItemPress`, `Pressed` raised), `CancelHold()` (the release, the pointer leaving, the button disabled or hidden, and
  in the view KSP losing the focus: an alt-tab sends no pointer-up)
  ends it with no action. `MaxTickStep` (infinite by default; `KodeWindow.HoldToConfirm` sets a quarter of the hold, at most 0.25 s)
  caps the held time one tick counts, so a long frame that also holds the release can't complete the hold. A click (`Activate`), the part's `Press` intent and every key do nothing, so no key, not even Enter inside a
  scope, skips the hold. **The agent bridge's press runs the action at once** (a press or `Activate` from `ChangeSource.Agent`: the
  bridge has no confirmation gates; its click is resolved to Agent by `CommitPath.As(Agent)`), so a test or an agent can drive a
  hold-to-confirm button. The view fills the button from the left under its label and ticks only while a hold runs: a ticker component
  is off otherwise, so nothing runs per frame. The fill is the `hold` part's `On` (the model reports it while a hold runs), painted
  onto the `hold-fill` part by a binder; only its width, an amount rather than a state, is set by hand each tick.
  Parts: `button` (`Pressed` while held), `hold` (a meter, `On` while held, there only with the option on).

  ![](doc/Flat_Hold_to_confirm.jpg)

  Half of a 3 s hold.
- **Looks:** `kbd`, `hold-fill`, `list-row.menu` (a list row, dimmed while Disabled, the selected look while On or Highlighted) and
  `menu-bar` (a checked entry's bar, shown while On) in `Skins.Common`; `button` also has a `Highlighted` rule (the pressed tint) for a
  split button's open arrow and a popover's open trigger. A menu's rows are list rows, a submenu's arrow is `Sprites.Arrow(Right)`
  (KSP's fonts have no ▸).
- **Agent bridge:** the open menus are `menu` controls in the snapshot's `menus` array (and in `/query` with `kind=menu`), one per level:
  `menu` (the root: the context menu's, a menu bar's, a split button's), `menu.1` for the submenu it has open, `menu.2` for that one's,
  `menu#2`... for a second menu open at the same time. Its items are the entries by index with their state ("(checked)", "(disabled)",
  "(submenu)", "(submenu, open)", the hint in brackets); it takes `pick <label|#n>` (`MenuModel.Pick(i, Agent)`: an action closes the
  chain and runs, a submenu entry opens its child) and `close` (the root closes with Escape). The widgets of an open popover's panel are
  controls of the window that owns the popover (buttons, headers, tables, scroll lists, read-outs and meters as well as the value
  controls, which always were). Protocol version 2: additive.

### Feedback: busy, pips, stick to the end, colour swatches, presence (GaugeModel, ButtonModel, PipsModel, ScrollAreaModel, ColorModel, PresenceModel)

Opt-in widgets and extras (ui-sdk roadmap item 39, group `feedback`). No MechJeb window uses them; a meter, a button, a scroll
list and a colour picker with none of the options are as they were. Tests: `FeedbackBusyTests`, `PipsModelTests`,
`ScrollStickToBottomTests`, `ColorSwatchesTests`, `PresenceModelTests`. Every one is pointer only or read-only: no key, no shortcut.
- **Busy** (`PartFlags.Busy`, `StyleFlags.Busy`; the skin's `busy-bar` and `spinner` parts show only while Busy): an at-work state with no
  end in sight. `StyleStates.Count` is 256 now (a table of looks per part has twice the entries, built at first use).
  - `GaugeModel.NanIsBusy` (off by default): a value that is NaN (not an infinite one) is unknown, so the gauge is `Busy`: no fill, the
    part reads Busy and not Invalid, the sentence says "working" (`#MechJeb_NewUI_Meter_Busy`). `w.Meter` then draws a segment sliding
    along the track (`BusyBarDriver`: its `Update` runs only while busy and is off otherwise; no garbage) and "..." as the value
    (`#MechJeb_NewUI_Meter_BusyText`). `Sync` reports the change both ways. The segment is built the first time the meter is busy: a
    meter that never is has no overlay for it. Its Busy flag is set by the driver, not by a `PartBinder`: `GaugeModel` only
    describes its parts (`IDescribeParts`, no `IPartProps`), and the meter's fill, marks and colours are painted by the view as they
    were before this group.
  - `ButtonModel.Pending` (a `Func<bool>` the host sets; null by default): while it says true `Activate`, `Press` and `BeginHold` are
    refused (a hold that runs ends with no action), and the part reads Busy beside its other flags. It composes with
    `HoldToConfirm` and a repeat `Hold`; like Disabled it is read live (a change of it moves no `PartsVersion`). `w.Pending(button,
    model, () => busy)` sets it and shows a spinner (`KodeWindow.Spinner(parent)`: a ring with a quarter cut away, turning) before the
    label. The spinner's look is a `PartBinder` on the model's button part (mask Busy, bound to `SpinnerView.Part`); since Pending
    moves no `PartsVersion`, the window reads it once a frame while the button is shown and, when it flips, calls `binder.Repaint()`
    and `SpinnerView.SetBusy` (which only turns its `Update` on or off and takes or gives back its place in the row, so a label stays
    centred while it rests). A repeat button's trigger is gated too: `RepeatButton` sets `RepeatTrigger.Refuse` to `model.IsPending`, so
    a pointer press starts no hold and a hold that runs ends at its next repeat. The agent bridge lists a pending button as `busy`
    (no actions) and an act on it says "the action is under way".

  ![](doc/Flat_Busy.jpg)

  A meter whose value is NaN (its segment sliding, "..." as the value) and a pending Save button with its spinner.
- **Pips** (`PipsModel`, `w.Pips(parent, model)` or `w.Pips(parent, () => value, count, out model, halves, label)`): a read-only count of
  N icons. `Value` is brought into 0 to `Count` and rounded to the nearest whole pip, or half with `Halves`; `Filled(i)` is `Full`,
  `Half` or `Empty`; `Sync()` reads the delegates (count and value) and says when something drawn changed. Parts: `pips` (a
  meter), labelled with the sentence ("3.5 of 5", or with a label "Crew: 3.5 of 5": `OfTemplate` and `LabelledTemplate`, whose
  `<<3>>` is the label, both localized), and the repeated slot `pip` (a figure per icon, `Count` of them, On while Full or Half and
  Mixed while Half). No key, no press, no commit. A pip is a dim circle (`pip`) with the accent over it while On (`pip-fill`, half its
  width for a half). The view paints that flag with a `PartBinder` (`BindRows` over the pooled icons) and sets only the geometry, the
  half's fill amount; the icons are pooled (made when the count first needs them, hidden past it, never destroyed).

  ![](doc/Flat_Pips.jpg)

  1, 2.5 and 5 of 5, with halves.
- **Stick to the end** (`ScrollAreaModel.StickToBottom`, off by default; `scrollList.StickToBottom()` for the list): for a log or chat that
  grows at its end. `Following` is true while the last move left the area within `Threshold` (24) of the end, and starts true; a move
  further away (a player's scroll, a program's) stops it. The view calls `ContentGrew()` after the layout has the new size: when the
  content grew and the area is following it scrolls to the end (Program, Programmatic), once per growth. Content that grew while not
  following is `HasNewContent`, which the part `jump` (a button, there only then) and the list's "New lines" button show; its press is
  `ScrollToBottom(source)`. Reaching the end by hand clears the mark and follows again, and so does content that shrinks until its
  end is in view (a log cleared while scrolled to the top: `SetExtents` follows again with no move). The view reads in the order the model expects:
  `SetExtents` (the layout's size), then the ScrollRect's position when it differs (a Program read), then `ContentGrew()`; a read of
  the unchanged position between the growth and the follow moves nothing and keeps following.

  ![](doc/Flat_Stick_to_the_end.jpg)

  Scrolled up by the wheel, then four lines added: the view stays, and the "New lines" button shows.
- **Colour picker** (`new ColorPicker(w, p, get, set, label, enabled)` (`enabled`: an optional `Func<bool>`), its `ColorModel`):
  the square, the hue bar, the channel bars and the hex text; while `enabled` is false the model refuses picks and its parts are Disabled.
- **Colour swatches** (`ColorModel.SetPresets`, `SetRecent`; `colourPicker.Presets(colours, names)` and `.Recent(history, key, max)`
  add the rows): `PickPreset(i, source)` sets the whole colour as one commit with the reason `ItemPress`; the host's `InputHistory`,
  kept per key and shared by pickers that use the key, holds the recent colours as `#RRGGBBAA` (a drag that changed the colour when it
  ends, a pick of a swatch, typed text; only for a player's source, not a key step, an agent's, a program's or an undo's; a plain click
  on the square, the hue bar or a channel bar counts: uGUI hears the area's press (the pick) before the drag handle's, so `BeginDrag`
  takes in a pointer's pick made since the last `Sync`). The picker lets go of the host's history when its swatch box is destroyed
  (`SetRecent(null, null)` unsubscribes from `InputHistory.Changed`). Parts `preset.i` and `recent.i` (buttons
  labelled by name or hex; the model has the two slots only once the host handed something in: `SetPresets(null)` hands in nothing). The rows' swatches are `swatch`
  styled parts (a thin frame washed by the pointer) around the colour.

  ![](doc/Flat_Colour_swatches.jpg)

  Six presets, and the recent row after three presets were picked (the last one first).
- **Presence** (`PresenceModel`, a `[NotAWidget]` timing helper; `Presence.Fade(go, model)`, `Presence.Slide(rect, model, offset)`): the
  phase (Hidden, Entering, Shown, Exiting), `Progress` (0 to 1, a smooth step) from `Tick(now)`, `Present` until the exit ends so the
  view keeps the object. A `Show` or `Hide` half way turns round from the current progress. `Animations` is off by default: the phases
  jump and nothing ticks. The view (`PresenceView`) sets a CanvasGroup's alpha (and a slide's offset), activates the object while
  `Present`, and ticks only while a phase runs. The model's clock is the host's: its `Show`, `Hide` and `Tick` must read the same one, and
  the view's is `Time.unscaledTime`, so a caller uses `PresenceView.Show()` and `Hide()`, which pass it.
- **Looks:** `busy-bar`, `spinner`, `pip`, `pip-fill` and `swatch` in `Skins.Common`. **Text:** `#MechJeb_NewUI_Meter_Busy`,
  `#MechJeb_NewUI_Meter_BusyText`, `#MechJeb_NewUI_ScrollNewLines`, `#MechJeb_NewUI_ColorPresets`, `#MechJeb_NewUI_ColorRecent`, `#MechJeb_NewUI_PipsOf` and
  `#MechJeb_NewUI_PipsLabelledOf` (the pips' sentence without and with a label, raw with its `<<1>>`, `<<2>>` and `<<3>>`). The list states' status rows (`ComboBox.ListStates`, `VirtualList.StatusLabel`)
  do not use the spinner yet.
  **Agent:** a shown pips row is kind `pips` (ref `w3.i<n>`, its sentence as the value, no action: an act says "pips have no action");
  a busy meter is not `invalid`; a pending button is `busy` (no actions, an act is refused).

## Windows

Every MechJeb window is a view in `MechJeb2.UI/src/` (`[KodeViewFor(typeof(<module>))]`). What each one is built from:

| Window (view) | What it uses |
|---|---|
| Smart A.S.S. (`SmartASSView`) | the modes as `Segmented` tabs, target tiles with navball markers in a `UniformGrid` and a `Compass`, a lazy panel per mode, an AUTO `StatusBar` |
| Smart RCS (`SmartRcsView`) | target tiles in a `UniformGrid` with roles (`BindRole`), switches, tone texts, an AUTO `StatusBar` |
| Translatron (`TranslatronView`) | the mode as a joined `Segmented`, a `SwitchRow`, a speed `Stepper`, Execute and PANIC buttons by role, an AUTO `StatusBar` |
| Maneuver Node Editor (`NodeEditorView`) | node and snap `ComboBox`es, `Stepper`s in a `PropertyGrid` with one step `Segmented`, headers, undo icons (`UndoButtons`) |
| Maneuver Planner (`ManeuverPlannerView`) | create / change as a `Segmented`, a grouped `ComboBox` of operations with the hover preview, a lazy panel per operation, an `ActionBar`, a lead time `Stepper`, a `StatusBar` for errors, undo icons |
| Utilities (`UtilitiesView`) | `Group`s of `PropertyGrid`s (the shared `OptionRows` limiter blocks), switches, the meters, `StatusBar`s |
| Ascent Guidance (`AscentView`) | a `ComboBox` of ascent types, `Section`s, fields with input history, buttons by role that open the settings windows (Selected while open), `StatusBar`s and badges |
| Ascent Settings (`AscentSettingsView`) | `Group`s of `PropertyGrid`s (thrust limits, steering, autostage, PSG's settings), `StatusBar`s, wrapped notes |
| Ascent Classic path (`AscentClassicPathView`) | `Slider`s, a `Segmented`, the path's graph |
| PSG Stages (`PSGStagesTableView`) | a `TableModel` with its own rows of `CheckBox`es and icon buttons, a `PropertyGrid`, the copy buttons (`StageStatsTable.CopyButtons`) |
| PSG Solution (`PSGSolutionGraphView`) | a `LineGraph` with its read-out, a `Chip` legend and option rows in `FlowWrap`s, switches, a `ComboBox` |
| Landing Guidance (`LandingGuidanceView`) | D-M-S coordinate fields with N/S and E/W `Segmented`s, a `Compass` nudge pad, a `ComboBox` of sites, a `PropertyGrid` of options, a `StatusBar` while landing |
| Docking Autopilot (`DockingGuidanceView`) | the setup problems in one `StatusBar` at the top, a `PropertyGrid`, a `ComboBox`, the running state in a `StatusBar` |
| Rendezvous Guidance (`RendezvousGuidanceView`) | buttons, headers, a field (the phasing orbit's altitude) |
| Rendezvous Autopilot (`RendezvousAutopilotView`) | a `PropertyGrid`, buttons by role, tone texts |
| Attitude Adjustment (`AttitudeAdjustmentView`, `AttitudeControllerPanels`) | the controller as a `Segmented`, switches, `PropertyGrid`s, the read-outs as an X / Y / Z grid (`VectorGrid`), lazy panels |
| Flight Recorder (`FlightRecorderGraphView`) | a `LineGraph` with ranges, points and read-out, the events `Timeline`, Downrange / Time as a `Segmented`, a `Chip` legend in the series colours (`FlowWrap`), switches |
| Rover (`RoverView`) | `Stepper`s, switches, live labels, buttons by role |
| Waypoints (`WaypointView`) | a `VirtualList` of waypoint rows with the selected one's editor as the expanded row, a `ScrollList` of routes with a text field for the route name, title buttons, tone texts |
| Waypoint Help (`WaypointHelpView`) | the topics as `Segmented` tabs over a list of help entries and paragraphs |
| Warp Helper (`WarpHelperView`) | the warp target as a drop-down, fields with input history, a switch, buttons, tone texts |
| RCS Balancer (`RCSBalancerView`) | switches, a `Slider`, paragraphs |
| Settings (`SettingsView`) | `Group`s (Appearance, Windows, Menu, Flight, Keyboard shortcuts), scale buttons with roles and a typed field, `Slider`s, switches, the shortcut capture, `Dialogs.Confirm` and a toast for Restore factory defaults |
| Menu (`MenuView`) | the windows as `CheckBox` rows grouped by task under six headers, each window's bound chord, a Command palette button |
| Custom info windows (`CustomInfoWindowView`) | the items' builders (`src/InfoItems/`: label and value rows, inline edits, Delta-V Stats' `TableModel` with its hover cards and copy buttons), Edit and Copy title icons, the title menu's Copy values as Markdown, a context menu per value row |
| Custom Window Editor (`CustomWindowEditorView`) | window and preset `ComboBox`es, the item list as a `VirtualList` with a `SelectionColumn` and drag to reorder, the registry as a filtered `VirtualList` or a `TreeList`, hover cards, a `ColorPicker`, a `Segmented` Compact choice, `Dialogs` and toasts |

### Moving and resizing windows

`KodeKit/Headless/WindowFrameModel.cs` holds the maths, without Unity, tested in `MechJebLibTest/KodeKitTests/`:

- **`WindowFrameModel`** (one per `WindowBehaviour`, its `Frame`): the window's top-left corner in the canvas's units,
  its size and MechJeb's UI scale. The clamp keeps 20 units (`MinVisible`) on screen on the left, right and bottom, and
  the title bar below the top. The position MechJeb saves (`WindowVector`) is screen pixels / UI scale (`ToImgui`,
  `FromImgui`). Its API: `Load`, `Clamp`, `Place`, `MoveBy`, `BeginDrag(pressX, pressY)`, `DragTo`, `DragBy`, `EndDrag`,
  `NeedsClamp`, and the other windows' frames for snapping (`AddOther`, `ClearOthers`).
- **Snapping:** during a drag, an edge within `WindowBehaviour.SnapDistance` canvas units (8; `KodeHost` sets 0 when the
  setting is off) of a screen edge or of
  another shown window's edge goes onto it (beside it, or aligned with it); a window counts only while the two face
  each other. The window follows the pointer's unsnapped place, so moving on lets go. Only drags snap; placing a window
  from its saved position doesn't. MechJeb's Settings window turns it off (Snap windows to edges, `UiSnapWindows`).
- **`ResizeModel`**: the resize grip's drag (MechJeb's `ResizeGrip`, `Begin`, `DragTo`, `End`): measured from the press
  point, the grab offset kept, never below `MinWidth`/`MinHeight`. The window clamps the size further.
- **Part props:** both models are `IPartProps` (one part each: the frame's `window`, the grip's `grip`, a separator labelled
  "resize <window>"), and `Describe` is `PartProps.Describe`. The part is Grabbed while a drag goes, and the parts version
  moves when a drag begins and when it ends. Neither takes a press, a hover or a key. Both have `LastSource` and
  `LastReason` (Pointer and Drag during a drag; the frame's placements, moves by a distance and clamps are Program and
  Programmatic). They have no `Value`, `ValueChanged` or `Enabled`, and no
  `Key(PartKey, source)` of the common shape (only `IPartProps.Key`, which returns false), and are not in
  `ModelShapeTests.ValueModels`. `WindowFrameModel.NeedsClamp` is the rule the window follows each frame: the canvas or the
  window has another size than at the last `Load`.
- **`InputLockModel`** (one per `WindowBehaviour`, its `InputLock`): the click-through lock policy, without KSP. The
  window takes the lock while the pointer is over it (`SetHovered`, from `OnPointerEnter` and `OnPointerExit`) and gives it
  back when the pointer leaves; it takes none while the right button is held (a right-drag over a window is the camera's),
  and keeps one it already holds when the button goes down; when the host owns the lock (`WindowBehaviour.ManageLocks` off)
  it takes none and gives one back; a hidden window gives it back (`Release`). `SetHovered`, `Step` and `Release` are
  internal (the window drives them); `Step(manage, rightButton)` is the per-frame call: it answers `InputLockAction` (None, Lock, Unlock), sets `Locked` and `LastReason`, and allocates nothing.
  `NeedsRightButton(manage)` tells the view whether to read the button at all. The view (`WindowBehaviour.Update`) calls
  `InputLockManager` (or the editor's lock) as the answer says. `IPartProps`: one `input-lock` status, On while the window
  holds the lock; `PartsChanged` fires when it takes or gives it back. It has `LastReason` only (no `Value`, `Enabled` or
  `LastSource`) and is not in `ModelShapeTests.ValueModels`.

`DragHandle` (the title bar, and the body unless Titlebar dragging is on) calls `WindowBehaviour.BeginMove`, `MoveToScreen`
and `EndMove`, which convert screen points to canvas units and drive the frame's `BeginDrag`, `DragTo` and `EndDrag`: the
window keeps its place relative to the press point, so the pixels uGUI takes before it starts a drag count and the grab
point stays under the pointer. The frame's public API is what a program or a test calls to move a window.

## Conventions

- **Switch or checkbox.** A switch for a setting on a row of its own (`Switch`, `SwitchRow`, a `PropertyGrid` switch row); a
  checkbox (`CheckBox`) for a choice in a list or a table (the menu, the PSG Stages table). `Toggle` is a switch with its
  label, not a checkbox.
- **Labels.** No colon after a label: the grid lines up label and field. Sentence case ("Lead time", "Speed"); capitals only
  for mode names, which are capitals everywhere they appear (Smart A.S.S.'s and Translatron's modes, AUTO).
- **Empty states.** "No X: do Y." in the dim tone ("No target: select a vessel or docking port.").
- **Headers.** A header over two controls or more; one control needs none.
- **Buttons.** One Primary per window, the main action. A disabled button fades whole, its label and icon too (`Skins.UnavailableAlpha`, a
  CanvasGroup the skin's rule sets), in its role's colours: give it the Primary role
  only while it can be pressed, and say why it is off on a dim line under it.

## The agent bridge (KodeKit/Agent)

For tests and full control of MechJeb from an agent (an MCP client, a test, curl): `UiAgent` lists and drives the windows on
screen, `AgentServer` serves it over HTTP on 127.0.0.1. **Off unless KSP is launched with `-mechjeb-ui-agent <port>`** (or `-mechjeb-ui-agent=<port>`, or the environment variable `MECHJEB_UI_AGENT_PORT`), or the player turns it on in MechJeb2.WebUI's window: `KodeHost` starts the
server from the launch, once (one the player stopped stays off in the next scene), and while it is off the bridge costs one `Running` check a frame. No confirmation step (`UiAgent.Allow` is an
optional hook). `KodeKit/Agent/mcp/server.py` is its MCP server (`ui_snapshot`, `ui_query`, `ui_act`, `ui_changes`, `ui_undo`;
`--port`, `--token-file`, `--token-variable` and `--name` for another mod's copy, USING.md step 6).

- **What it lists** (`UiAgent.Collect(window)`, made fresh for each query and act; nothing is registered at build but the scroll lists a view names. A
  snapshot reads the same from lists kept per window while the server runs, its controls' changing fields read again each time, the
  lists built again when a lazy part is built or a button named again (`KodeWindow.AnyContentsChanged`), a popover opens or
  closes, the language or the canvas's object count changes, and compared with the window once a second; it is sent as pooled
  UTF-8): every commit target
  whose control is shown (ref `w<serial>.<Kind#n>`, kind, label, description, value, entries and actions from
  `ControlInfo`); the window's other buttons (`w3.b<n>`, pressed through uGUI's event system; a button whose action is pending is `busy`
  with no actions, and a step on it is refused), folding headers
  (`KodeWindow.Disclosure`, `w3.d<n>`: `expand`, `collapse`, `toggle`), live read-outs (`w3.r<n>`), meters (`KodeWindow.MeterHandle`, `w3.m<n>`: kind
  `meter`, the model's sentence as the value, the scale as `range`, read-only; a busy meter, one whose value is unknown with
  `NanIsBusy`, is not `invalid`), pips (`PipsHandle`, `w3.i<n>`: kind `pips`, the sentence "3.5 of 5" as the value, `range` `0..<count>`,
  read-only), tables (`TableGridHandle`, `w3.t<n>`: `select <row>`, `hide <header>`, and
  `sort <header> [asc|desc|none]` and `resize <header> <width|fit>` when a column opted in; `resize fit` goes through the grid, which measures a
  fixed column's content), splits (`w3.p<n>`, kind `split`: its panels' shares as the value, their sizes as the items; `size <panel> <units>`, the
  panel and its neighbour share what they held, and `collapse <handle>`, a double-click's toggle), the
  scroll lists a view named for it (`ScrollAreaView.Expose(scrollView, label)`, `w3.s<n>`: kind `scroll`, the offset and the
  most it scrolls as the value, `"25 of 300"`, `range` `0..300`, a `'#key'` label as its id; `scroll <pixels>` signed and
  positive down, `scroll top`, `scroll bottom`, `scroll to <offset>`, `scroll fraction <0..1>`, `scroll notches <n>` (the
  wheel's, positive up), clamped, as the agent through the list's `ScrollAreaModel`, no commit; a list that fits refuses; the
  lists not named are not listed, so a window's snapshot is what it was), the
  open dialog (`dialog`: when it holds a file picker (`DialogModel.Subject` is the `FilePickerModel`), also `select <file key|name|#n>`,
  `open <folder key|name|#n>` and `go <crumb label|key|#n>` (`ControlActions.Picker`: the picker's `Select`, `Go` and the breadcrumb's
  `Go`, as the agent), its value the selected file and its description the folder in use, the path and the rows shown), node
  canvases (`NodeCanvasView.CanvasAreaHandler` on the area, `w3.c<n>`: kind `canvas`, the selection (`node <id>`, `link <id>`, or empty) as
  the value, `select node|link <id>|none`, `link <port id> <port id>`, `move <node id> <x> <y>` (world units, one `move` call),
  `remove`, `zoom <factor> [x y]`, `pan <dx> <dy>`, `reset`: `ControlActions.Canvas`, protocol 2, additive), 3D figures' cameras
  (`OrbitInput` on the figure, `w3.o<n>`: kind `orbit`, `yaw pitch zoom` as the value, `set <yaw> <pitch> <zoom>`, `drag <dx> <dy>`,
  `wheel <notches>`, `key <part key>`, `reset`, `click <u> <v>`: `OrbitModel`'s own surface, view state, no commit, protocol 2, additive) and the open command palette (`palette`: its query as the value, its results as the items; `type`,
  `enter`, `pick <n>`, `up`, `down`, `close`; a flight command runs on the second `enter`, as for a person; while it is open the
  windows' controls refuse, as behind a dialog), the open menus (`menu`, `menu.1` for its open submenu, in the snapshot's `menus`:
  the entries as items with their state; `pick <label|#n>` as a click on the entry, `close`; it blocks nothing, as a person's menu
  doesn't) and the widgets of an open popover's panel (controls of the window that owns the popover). A hidden control is absent; a disabled one (its model, its Selectable or a CanvasGroup above it) has no actions.
  **Where it finds them:** in the window's description (`KodeWindow.Spec`), depth first: each
  node's own object (a section's header is its disclosure, a split's box its split view), and for a node with no node inside it (a
  button, a read-out cell, a meter, a widget made of parts, what a canvas, a virtual list or a table draws itself) the controls its
  object holds that are no other node's. The open popovers' panels come after the window's own (a panel no
  node stands for: the controls its objects hold). A control a view builds raw inside a node that holds other nodes is not found
  through the tree, so record it. **What it reads from the nodes**: a button's id (`SpecNode.Name`, given by `NameButton` or its '#key' text, else `SpecNode.TextKey`, a '#key' set
  after the build, numbered in the walk's order), a button node's label (its `ButtonModel.Text`) and description (`SpecNode.Tip`,
  the tooltip its object was given), a read-out's value (`SpecNode.Value`, or the `CharBuffer` a `CharText` fills, `SpecNode.Chars`)
  and label (`Headless.SpecOutline.LabelNear`: the text node before it in its row, else after it, the one above in a column, a
  folding header's title for its summary), a folding header's title and state (its `FoldModel`), and the layout
  (`Headless.SpecOutline`): the shape from each node's kind (`row`, `flow`, `bar` a row; `grid`; `columns` a property grid's table,
  its `FlexColumn`; `box` a frame; a column, panel, scroll, status or section a `col` inside a row), the texts from the nodes,
  shown by their visibility conditions, and the styles from each control's node (`SpecNode.Part`). The texts are as set, not
  as TMP draws them: a header or badge the theme upper-cases (the page applies `headerUpper` from `/theme`), and a cell TMP cut
  with "…", are written whole. One writer serves a drawn, a hidden and a headless window, from the nodes alone: no size is measured, and
  no object is walked for the layout. Where a drawn part's node says nothing of how the part sits, its view does (whether it
  takes the width left or was given a width, a text's side, wrap and tone, an icon button's sprite). A control with no node of its
  own is part of what another node draws and goes in `parts`, not in the layout. Before 2026-12-23 the bridge read from objects the
  inside of a node no node describes (a widget made of parts, a check box's row, the cells of a meter's grid row, what a list,
  a table or a canvas draws, an open popover's panel). **A mod's own widget kind**
  (`Headless.AgentKinds.Register(kind, needs, describe, act)`, USING.md step 6): each shown node of the kind that carries no commit
  target is listed after the pips (ref `w3.k<n>`, the node's serial), with what its `describe` hook writes into a `ControlInfo`
  (kind, label and id from the node's text, value from its `ReadsValue`, by default), its style part from the node, and a step on it
  runs its `act` hook inside the agent's commit scope; no hook, no actions. The web page draws a kind it has no component for as its
  value, read-only.
  **Where kinds and acts are declared:** by each model (`Headless.IAgentControl`: `Kind`, `Read` into a `ControlInfo`, `Run`; the
  shared parsing and refusals in `Headless.AgentControl`), not in a list of types. `ControlInfo.Of` and `ControlActions.Run` ask the
  model a commit target draws (`ControlInfo.AgentOf`: a tab panel's tab list, else `CommitTarget.Model`), with that target; what it
  returns false for falls to the plain-value path (a bool's flip and set, an index's select, "no action"). The controls with no
  target are read and acted on through their models too, asked with no target (`Control.Model`: `TableModel`, `SplitModel`,
  `ScrollAreaModel`, `CanvasModel`, `GaugeModel`, `PipsModel`, `DialogModel`, and a headless window's `ButtonModel` and
  `FoldModel`); the view adds what only it knows (a label from its node, a CanvasGroup that turns it off). What needs the real
  widget stays in `UiAgent`, one act per kind (`UiAgent.RegisterInput(kind, act)`, tried first, false leaves the step to the model):
  a uGUI button's click, a uGUI header's flip, a table's `resize … fit` (the grid measures the cells), an arrow selector's
  buttons, typing into a stepper's, text field's or number field's `TMP_InputField`, the palette and a menu. A mod's model
  joins with no KodeKit edit: on a commit target, or on a node kind registered with `AgentKinds.Register(kind, needs)` (no hooks).
  **Where it acts as a person can, and where not:** while a dialog is open only the dialog and the controls of its own window
  take a step (what its content drew, a list to pick a row from: the snapshot marks that window `dialog`, and the dialog's `window` names
  it); any other window's step is an error naming the dialog, `/undo` too, and the snapshot marks those windows `blocked`, as its
  blocker takes a person's clicks.
  It differs on purpose, for tests and full control: it acts on a control covered by another window or scrolled out of its
  list, runs up to 100 steps in one frame (Engage and Disengage with no frame between), undoes over every window's history
  (closed windows included), and acts with no confirmation.
  **Refs don't move:** a commit target's ref is its key (never reused); a button's, header's, read-out's, meter's, table's or scroll list's number is
  given the first time the bridge lists it and kept for the window's life (`Headless.StableRefs`), so a ref kept across a fold or
  an autopilot's button swap names its control or nothing ("no control"), never the control that took its place. A step names
  its control by `ref`, by `id` (only an id matches it), or by a label (`Headless.ControlMatch`: a text two controls share, as
  label or id, is ambiguous).
- **Names that are the same in every language** (for a mod that drives the UI in-process, `UiAgent.Resolve(null, id, within,
  "press", out err)` then `UiAgent.Run`, or a step `{"id": …, "within": …}`):
  - **A button's id** is the `'#key'` its text was built with (`KodeWindow.Button`, the role overload, `ListRow`,
    `HeaderButton`, `TitleButton`, `RepeatButton`) or its tooltip's (`TitleIcon`: Undo, Redo, the custom windows' icons), after
    the lazy panel's or section's build scope as for targets (`p3/#MechJeb_Maneu_button1`); the close button's is `Close`. A
    view names any other button with `KodeWindow.NameButton(b, name)` (an icon button). The factory stores the name once, in a
    `ButtonName` component; the bridge numbers the window's buttons of one name in hierarchy order, hidden ones included
    (`Headless.ControlMatch.ButtonIds`: the second is `name/2`, and an id a commit target of the window has takes `/button`), so
    an id is unique in its window and the same after a fold, a rebuild and a language switch. A button whose text is a plain
    string, or only an icon, has no id (its ref, its label or its place still name it). A text set by key after the build
    (`SetText` on its label) is used too, without a scope.
  - **A step's id without the scope:** when no control has the id exactly, the one shown control whose id is it after its build
    scope (`ControlMatch.Unscoped`: `#MechJeb_Maneu_button1` names `p0/#MechJeb_Maneu_button1`, the planner's creation bar being
    in a lazy section); two shown are ambiguous. Only the shown panel's controls are listed, so a key repeated across the
    planner's operations names the shown operation's control. Targets' ids take the same rule.
  - **A window's module** (`KodeWindow.ModuleName`, set by `KodeView`): its display module's type name
    (`MechJebModuleManeuverPlannerWindow`), or `CustomInfoWindow:` and the custom window's saved id (`CustomInfoWindow:Delta_V_Stats`;
    the id stays when the window is renamed). `within` matches it whole and case-insensitive (`ControlMatch.InWindow`:
    `MechJebModuleAscent` doesn't name `MechJebModuleAscentSettingsMenu`), as well as the window's ref (exactly) and a part of
    its shown title (case-insensitive, in the language now). The snapshot gives each window `module` and `id` (the same name),
    a query's match and an act's values `window` and `module`, the change feed's records `module` (and a press its button's `id`).
- **What an action does:** a value control's action calls its model (`ControlActions.Run`) inside
  `CommitPath.As(ChangeSource.Agent)`: one commit with the source Agent, on the path a click takes. A field's or a stepper's
  `set` types into its `TMP_InputField` as one edit (select, the text, Enter, focus off), so the view's own end-of-edit
  listeners run as for a person. A table's selection and a header's fold are view state (no commit); a dialog's answer is no
  commit (its action is).
- **The change feed** subscribes, while the server runs, to `KodeWindow.AnyCommit` and `AnySettled` (a record per commit,
  again as a gesture goes on, and one when it settles: `type` "commit"), `KodeWindow.AnyAction` (a button pressed, "press",
  before its action runs; a header folded, "fold"), `TableModel.AnyHidden` ("hide", a column hidden), the dialog queue
  ("dialog": shown, then its answer with its source) and `WindowBehaviour.AnyShown` ("window": shown or hidden, with its scene
  too). Each record has its source and actor, and a commit its `reason` too (`ChangeReasons.Name`: `itemPress`,
  `listNavigation`, `enter`, `step`, `drag`, `typing`, `programmatic`, `undo`, `unspecified`…, from `Commit.Reason`; the other
  records have none). A change made by code outside the controls is not in it. Nothing is polled per
  frame. The answer carries the launch's `session`, the `oldest` record kept, `dropped` when records after `since` were
  overwritten (500 kept) and `reset` when `since` is past this launch's last record.
- **Undo by source:** `/undo {"source": "agent"}` is `KodeWindow.History.Undo(ChangeSource.Agent)`: only windows whose view
  opted into undo (`w.UndoButtons()`, or a test setting `w.Undo.Recording`) record changes; the bridge doesn't opt any in.
- **A diff snapshot** (`GET /snapshot?since=n`, for a client that polls, a web page's): the answer carries `seq`, the next call's
  `since`. The dialog, palette and menus come whole; each window listed comes with `"full": true` and all its controls when its list
  of controls changed after `since`, when the answer at `since` didn't list it, or when `since` is 0 or one this server never gave
  (a game started again); else with only the controls whose fields changed after it. A window not listed is closed, or outside
  `within`. Changes are found when a diff is asked for, for all clients at once: a value that changed and came back between two
  diffs is none. A language switch makes every window whole again.
- **A window's layout** (`GET /snapshot?layout=true`, with or without `since`; for a client that draws the windows): each window written
  whole also carries `layout`, its outline in screen order (`UiAgent.WriteLayout`): the refs of its controls, and `{"text": t}` (a
  plain label), `{"header": t}` (a `KodeWindow.Header`, told by its object's name `KodeWindow.HeaderName`), `{"rule": true}`,
  `{"row": [...]}` (a horizontal layout group or a `FlowLayout`), `{"table": [{"cells": [[...], ...]}, ...], "flex": n}` (a `TableLayout`: each shown row's cells, a hidden cell empty so the columns stay, column `n` taking the width left; a property grid; a row that is a control itself, a meter's bar, adds `"control": ref`), `{"box": ref, "items": [...]}` (a control that holds others: a split's panels, a scroll list's or an item list's rows, a table grid's headers and cells; a selectable the bridge doesn't list, an item list's row, is walked when it holds a control), `{"col": [...]}` (a vertical group inside a row), `{"grid": [...]}`, `{"frame": [...]}` (a `KodeWindow.Box`: a framed group),
  `{"fold": ref, "head": [...], "items": [...]}` (a folding header, the controls in its header row such as a summary, and its content, empty when closed), `{"bar": [...]}` first (the title bar's
  controls) and `{"popover": [...]}` last (an open popover's panel). A row that wraps (a `FlowLayout`) has `"wrap": true`, a grid of
  a given number of columns `"cols": n`; `{"space": true}` is room in a row or an empty cell of a grid, `{"sources": ref}` where a list's
  add sources stand (a registry clicked to add to it, `SpecNode.AddsTo`), and `{"picture": [...]}`
  read-outs that belong to a picture (a graph's axis labels). How a text, a space, or a row or column inside a row sits, read from
  its object: `w` (its width), `grow` (a headless node that takes the width left), `align` (`left`, `right` or `center`), `wrap`, and a text's `tone` (`good`, `warn`,
  `bad`, `caution`, `dim`), each only when it isn't the default. Only shown objects; written with the window whole, which a plain
  text that changes makes it (`SpecOutline.TextStamp`), for a client that asks for the layout. A control carries what drawing it
  takes beside its value: `tone`, a table's `align` (a letter per column, `r`, `l` or `c`) and `mark` (the highlighted row), a
  meter's `shown` and `fraction`, a slider's `log`, and `faded` while the game fades it (`PropertyGrid.Dim`: a setting without
  effect now, which still takes input). Beside the layout: `parts` (the refs of the controls that are part of another one: a table's cells and headers, a list's
  rows), `looks` (ref → `grow`, `align`, `wrap`: how a control sits and how a read-out's or a button's text sits), `styles` (ref → the `StyledPart` part of the control's own object; or else, for a control that holds no
  others, the part its model declares for its root (`PartSlot.Style` of slot 0) or the first `StyledPart` inside it; such as
  `button.primary`, `switch` or `segmented-tab`) and `icons` (ref → an index in
  `/icons`, for each icon button: its content's `Icon` image while shown), so a client draws each control in the game's look. No
  `width` or `widths`: a client sizes a window and its controls by what they hold. A `w` in the layout is a width a view gave a
  cell of a hand-made column (`PreferredWidth`, a fixed layout element), which keeps the columns of rows drawn one by one.
- **The icons** (`GET /icons?from=n`): the sprites the layouts named, each `{width, height, png}` untinted, from index `n`, with
  `count`. Each sprite is read back once (as the theme's images), the first time a layout names it, and keeps its index; a client
  asks only for those past the ones it has, and tints each with the text colour of the control's style part, as the game tints it.
- **The theme** (`GET /theme`, for a client that draws the windows in the game's look): the current `Theme`'s name, font, sizes
  and colours (`#rrggbbaa`), its elements (window, button, toggle, check, field, box, tooltip, primary, danger, selected: tint, text
  and the image of each state) and its style sheet's rules in sheet order (`part`, the `StyleFlags` it needs and refuses, and the
  look `Resolve` gives: image, fill, tint, text, bold, hidden, alpha). Images are listed once each, `{w, h, slice: "T R B L", png}`:
  the sprite times its colour, read back from the GPU through a `RenderTexture`. The answer is kept until the theme's stamp changes
  (`Theme.Version`, plus one each time the current theme's window tint is set in place, as a host's opacity slider does, and then
  left for half a second: a drag of the slider counts once, at its end; `SteadyChanges`), and every snapshot's head carries `theme`
  (that stamp), so a client fetches it again only after a skin, scale or opacity change. The
  first answer costs 13 to 31 ms on the main thread (Spike 268), the next ones nothing.
- **The wire** (protocol `version` 2 in every answer, `GET /` gives it with the launch's `session`): `GET /snapshot` (`?since=n`: the diff above; `?layout=true`: the layout above), `/theme`, `/icons`, `/query`, `/changes?since=n`, `POST /act {"steps": [...]}`, `POST /undo`; the token in
  `X-Agent-Token` (`MECHJEB_UI_AGENT_TOKEN`, at least 16 characters, or the file `PluginData/agent-token`); a request with an `Origin` header is
  refused, except the server's own (`http://<address>:<port>`, the address the request came in on, never the `Host` header's name)
  once a page's files are served (below).
- **Starting and stopping it from code** (a settings window): `AgentServer.Start(port, network)` makes a new token and returns
  whether it runs; when not, `Failure` says why (`PortInUse`, `Other`) and `AskedPort` which port. `network: true` listens on every
  IPv4 address of the machine, not on 127.0.0.1 alone: the token then travels unencrypted, so only a player's explicit choice may ask
  for it (`OnNetwork` tells). `StopSoon()` stops a quarter of a second later, in `Pump`, so an act that asked for the stop is
  answered; `Stopping` is true until then, and a `Start` in between calls it off.
- **Extending it from another assembly** (a web page's DLL): `AgentServer.AddRoute(path, post, handler)` adds a path answered
  on the main thread in `Pump` under the same rules (token, method, 64 KiB body, 503 with no host); the handler returns the JSON,
  and its exception is answered as an error. `AgentServer.ServeFiles(prefix, source)` serves a page's files under a prefix
  (`/ui`; the prefix alone is redirected to `/ui/`, under which the page's relative paths resolve), GET only, on a worker thread
  with no token (they hold nothing secret); from then on, the server's own Origin is let
  through to the token check, which the page passes with the token it read from its URL's fragment. UiAgent's own paths can't be
  taken; `RemoveRoute` and `StopServingFiles` undo them. With nothing added, the server is what it was.
- **A window in the page** (MechJeb's `KodeView`, while `AgentServer.ServesPages`): a window is in one place at a time, KSP's screen
  (1), SideView's (2) or the page (W). The title bar's place button (id `#MechJeb_NewUI_Label_Screen`) shows which, and a press moves
  the window to the next one there is (`WindowPlace.Next`: 1, 2, W, 1); to or from the page, it sets the module's `WebOnly`. A window
  in the page stays built, active and updated, moved under a holder whose own `Canvas` is disabled: nothing of it is drawn and no
  click reaches it, and the bridge reads and drives it as any shown window. The bridge lists every window, and marks the ones in the
  page `"pageOnly": true`: the page draws only those. F2 doesn't hide it. When the page is no longer served, the window comes back to the game's
  screen and stays there: the host clears its `WebOnly`, after the few frames a server left on needs to start in a new scene. Closed, it
  opens in the game again. Not on
  the menu or an overlay.
  A window opened by an act from the page (a request with the server's own `Origin`; an agent sends none) starts shown only there.
  A view that builds headless (below) is built with no uGUI object there; any other is the hidden uGUI window above. The game's
  menu ticks such a window as open, with a "Show in game" button after it (`#MechJeb_NewUI_WebOnly_ShowInGame`).
- **Headless windows** (`KodeWindow.HeadlessSpec`, `KodeWindow.HeadlessParts.cs`, `Headless/SpecRecorders.cs`): a window shown in
  the page only is built with no uGUI object, from the same view code. `Root` is null; `RootPart` is its root node. Each `IPart`
  factory records its node through `SpecRecorders`, in either kind of window (kind, text, target, model, visibility and enabled
  conditions), then hands it to `KodeWindow.Render`: in a drawn window the kind's renderer builds its object, in a headless one
  the node stays as recorded, its `View` null. `KodeWindow.Draw` in a headless window records its node and runs the kind's recorder
  (`SpecRecorders.Draw`); a mod's kind needs one, registered with `SpecRecorders.Register(kind, needs, record)` beside its uGUI
  renderer, else Draw throws `Unsupported`. Buttons keep a
  `ButtonModel` and folding headers a `FoldModel` on their node; `window.EnableWhen(part, cond)` dims a part when drawn and refuses
  its targets when headless; `LiveText` gives a `CharText` with no TMP object; `LazyPanelPart`/`SectionPart` build their contents
  when first shown either way. The handles a view used on a uGUI object have part forms that do the same when drawn and keep
  what matters headless: `Combo` (a drop-down, with its `ComboBox` out when drawn), `Pips`, `PropertyGrid.RowPart`, `NotePart`,
  `Dim(IPart, IPart, cond)`, `OnRelocalize` (a drawn window's language switch; a headless one is built again), `Interactable`/`InteractableAll` (a control refused while a condition
  fails), `VisibleText` (the text in its cell), `TargetOf` (a control's commit target), `TitleButtonPart` (a title-bar button; a
  button heading the description when headless), `SwitchTooltip`, `Named`, `ShownOf`/`OpenOf` (whether a part is shown or a
  section open, read each frame), `IsLastIn`, and the looks only (nothing headless): `AlignRight`, `ToneTexts`, `ObjectName`,
  `Flexible`, `Attention(IPart, …)`, `Badge(IPart, …)`, `AlignCenter`. `UndoButtons` turns undo on with no title icons in a headless window (the
  bridge undoes by source). More part forms: `TitleIconPart` (a title icon; a button named by its tooltip when headless),
  `IconButtonPart` (a button named by its text when headless), `TableGridPart` (a `TableGrid` drawn, the `TableModel`'s node
  headless: `SpecRecorders.Table`), `PropertyGrid.InlineEdit` (an `InlineEditModel` headless: `SpecRecorders.InlineEdit`), and
  `ActionBar(IPart, window)`, whose `DangerPart`/`NormalPart`/`PrimaryPart` add its buttons either way (a headless bar's
  `ToolbarModel` reads their nodes; its `UIButton` methods throw; `IsHeadless` says which form it is), and `PropertyGrid.LastRow`
  (the part of the row made last, the same drawn and headless: a row to hide or tone). What a page can't do with a pointer gets a model with an act: a
  shortcut's key capture is a `ShortcutKeyModel` (`SpecRecorders.ShortcutKey`, kind `key`: `set` takes key names,
  `RightControl+Y`, and `clear`); a dragged list is its `ListEdits` (`select`, `move`, `add`) on a `List` node. A picture (a path,
  a graph, a porkchop plot) is a look: a view leaves it out of its headless build, with what picks on it. Syncs are per window (`WindowSpec.AddSync`, `Sync()`; a failing one is reported once,
  `SyncFailed`), run by the host for open headless windows only, with no allocation per frame.
  The bridge (`UiAgent`) lists a headless window with `"headless": true`, its controls from its shown nodes (targets through
  `ControlActions`, buttons through `ButtonModel.Activate`, folds through `FoldModel.Toggle`, read-outs, meters), and its layout
  from `SpecOutline`, as a drawn window's: the page lays both out with its own CSS (`.win.headless`). A
  dialog asked by a page act with no owner (`Dialogs.Show(d, null)`, no `StyleFrom`) is answered in the page only
  (`Dialogs.InPageOnly`): no view, no key lock, no blocker on the game's clicks, and a sticky notice in the game
  (`#MechJeb_NewUI_DialogInPage`) until it ends. It is dismissed when no client (the page or an agent) has asked the bridge anything
  for `AgentServer.PageTimeout` (120 s: the page polls every 5 s even in a hidden tab, which a browser may throttle to once a
  minute); the time no host pumped (the game frozen, in the background or loading, when every request is answered 503) doesn't
  count, and the first pump after such a gap starts the 120 s again. The dialog's control has the id `dialog:<serial>`
  (`DialogModel.Serial`): a step that names it by that id can't answer the next dialog in the queue.
  A headless window's controls are read node by node: a getter that throws makes that node an error read-out (logged once), not
  the poll fail. Its buttons' ids are numbered as the drawn window's (`ControlMatch.ButtonIds`, hidden ones included), so a button
  node keeps its id when the window moves between the game and the page (a plain button a table, list or canvas draws inside
  its own content is no node: one sharing a name with a button node before it can shift that name's `/n` in the drawn form).
  A headless part's node keeps how it sits and shows, for the page, never read by a model, and no width (the page sizes each
  part by what it holds): `Flexible` and a factory's `flexible` (`Grow`), `AlignRight`/`AlignCenter` (`Align`),
  `Wrap`/`WrapToWidth` (`Wraps`), `ToneText`/`ToneTexts` and a toggle's or a badge's tone (`Tone`), an icon button's `Icon` (the
  sprite, opaque to Headless), a toggle drawn with its text (`ShowsText`), and a title-bar button (`InTitle`: `TitleButtonPart`,
  `TitleIconPart`, `UndoButtons`, `AddTitleMenuItem`). The bridge writes them in the headless window's `layout`,
  `looks` and `icons`.
  MechJeb's host (`KodeHost`) shows a `WebOnly` window as a hidden uGUI window; its layout is written from its nodes, as a headless window's is, so the page draws the two alike. With `KodeHost.HeadlessPages` on, it builds a
  `[KodeViewFor(..., Headless = true)]` view headless while its module is `WebOnly` and a page is served; a module whose headless build throws (`NotSupportedException` or any other) is logged and kept as the hidden
  uGUI window instead, that module only. `WebOnly` is one saved flag, while `Enabled` is saved per scene: a window web-only in
  flight and closed in the editor loses it on that editor visit, and opens on the game's screen next time.
- **The menu's windows for the page** (MechJeb's `WebMenu`, added with `AddRoute`): `GET /windows` gives `groups` (the menu's task
  headers) and `windows` (`id`, the snapshot's window id; `name`; `group`, an index in `groups`; `open`; `webOnly`; `gameOnly` for
  a window shown on the game's screen only), the windows the game's menu lists; `POST /windows/open?id=<id>&open=true|false`
  opens one, shown only in the page (one already open stays where it is), or closes it; `POST /windows/webonly?id=<id>&on=true|false`
  moves an open one to the page only or back to the game's screen. The page draws its own menu from them, so it needs no game
  menu open; a window open on the game's screen has a "Show here" button, and a game-only window is listed greyed, its tick not to be
  changed. A headless window's title row in the page has W (back to the game's screen) and ✕ (close).
- **Load:** the server reads and waits on 4 threads of its own (not the ThreadPool MechJeb computes on), with 8 more requests
  queued; one past that is answered 503 at once. A body must arrive within 5 s (else 408, nothing run). With no host pumping (the main menu, the space
  centre, a scene loading, the game in the background) a request is answered 503 at once, and those waiting when the scene ended
  are dropped (503), never run in the next scene. A request the game doesn't answer within 15 s is answered 503 and dropped. A
  body is at most 64 KiB, an `/act` at most 100 steps (`UiAgent.MaxSteps`). The server stops when the game quits.


## One build for a drawn and a headless window (KodeWindow.Looks)

A view says what its window holds, once, and never asks which kind of window it builds. Its build is a list of calls on parts
(`IPart`): factories that make them, and helpers that say how one sits or looks. A helper writes the look on the part's node,
the same in both kinds of window: a drawn window's renderer puts it on the part's uGUI object at once (`SpecLooks`), and a page
or an agent reads from the node what it can use.

So these belong to KodeKit and never to a view:

- `KodeWindow.InHeadless(part)`, `w.IsHeadlessWindow`, and a view's `IsHeadless`;
- a part's uGUI object: `KodeWindow.ObjectOf(part)`, `TextOf(part)`, `UI(part)` and a `GetComponent` on what they give. A view
  draws only on the surface a canvas hands it (`Picture`'s `draw`, the `drawn` of `LineGraph.On` and `Timeline.On`);
- `part.Node` written by hand (`Node.Text`, `Node.Width`, `Node.EnableWhen`).

When a view needs something a part can't yet say, the helper goes in KodeKit (`KodeWindow.Looks.cs` for how a part sits and
looks, `KodeWindow.HeadlessParts.cs` for a factory) and takes what the view wants as arguments: it records a node its renderer
draws, or, for a widget whose two forms are different parts, gives both to `TwoForms`. The
helpers a view uses most:

| The view wants | Call |
|---|---|
| A part's text, as made (no key lookup) | `SetRawText(part, text)`; a buffer filled each frame: `CharsOf(label)` |
| A part locked but its tooltips kept | `w.LockWhen(part, locked)`; enabled or not: `w.Interactable(part, enabled)` |
| A width from texts, or a cell's width | `WidthOfTexts(part, padding, texts)`, `CellWidth(element, row, width)`, `MinWidth`, `w.TextWidth(text, padding)`, `w.InnerWidth(windowWidth)` |
| A part that doesn't stretch, a gap, an alignment | `NoStretch`, `Spacing`, `Insets(group, left, right, top, bottom)`, `AlignTop`, `AlignLeft`, `AlignCenter`, `AlignRight` |
| A width the theme gives, or the widest of a button's labels | `ThemedWidth(part, th => …)`, `WidestLabel(button, labels)` |
| A part out of the layout, at a corner or over a picture | `FloatAt(part, new FloatPlace(anchorX, anchorY, x, y))` |
| Arrows beside a button's text, a right press on a part | `SideArrows(button, () => direction)`, `OnRightPress(part, action)` |
| Columns side by side over the window's width | `ColumnsRow(parent)`, then a `Panel` for each |
| A window its host places on the screen, each frame | `w.PlacedByHost(title)`, `w.PlaceAt(screen)`, `w.PlaceAt(part, screen, angle)` |
| A question asked by a part | `Dialogs.ConfirmOn(part, title, message, confirm, action)` |
| A row or column made by hand | `TightRow(parent)`, `TightColumn(parent, flexible)`, `FixedCell(row, width)`, `EmptyCell(row)` |
| Nine places around a centre | `CompassOf(parent, cell)`, then `pad[Dir.N]` |
| A button whose text follows a state | `w.KeyedButton(parent, text, click)`; with an icon before its text: `LeadingIcon(button, sprite, color, name)` |
| A text's look | `ToneText`, `w.StrikeWhen(label, when)`, `Overflow(label)`, `w.OwnTextColor(part, color)` |
| A list with groups and a filter | `w.Combo(parent, get, set, entries, out box, name, group:, filter:, keys:)` |
| A stepper whose typed value acts when the edit ends | `w.StepperTyped(…, typed)` |
| A colour to edit | `w.ColorField(parent, get, set, label)`: a picker drawn, `#RRGGBBAA` text headless |
| A picture (lines, textures) | `KodeWindow.Picture(parent, width, height, name, draw)`: `draw` fills it once it is drawn |
| Is a section open | `KodeWindow.OpenOf(section)` |
| A "name … value" row's value (grows, shrinks, ellipsis, wraps) | `new ValueCell(w, row, label, name, first, chars, width, fixedWidth, rowWidth)` |
| A column that scrolls and holds parts | `KodeWindow.ScrollColumn(parent, height, spacing, fitWidth, label)`, `ScrollToTop(column)` |
| One width for a hand-made column's parts | `new SharedWidth(least, most, padding, texts)`, `Add(part, text)`, `Bind(w)` |
| A row's options | `w.Options(row, under, text, tooltip, label, shown, o => …)` with an `OptionList`: a popover drawn, lines under the row headless |
| A shortcut's key | `w.ShortcutKeyPart(row, under, key, label, chord, capture, name)`: a capture button drawn, a field of key names headless |
| A key held (Alt) | `w.HeldKeySwitch(parent, text, tooltip, held, get, set)`: the key drawn, a switch headless |
| The word for a state a colour shows | `w.StateMark(row, text, on)`: nothing drawn, a label headless |
| A title with live numbers | `w.LiveTitle()`; a title that follows a text: `w.TitleFollows(title)` |
| A window with its own theme, or a width dragged | `w.OwnTheme(theme)`, `w.ResizableWidth(setWidth, whenDragged, gripShown)` |
| A grip that sizes the window | `ResizeGrip.Add(w, resized, done)`: its `ResizeModel`, never `Dragging` where there is no size to drag |
| A menu on a right-click | `KodeWindow.ContextMenuOn(part, label, entries)` |
| A list's rows dragged, or a hover card on each | `KodeWindow.ReorderRows(list, model, label)`, `TransferRows(list, into, model, label)`, `CardsOnRows(list, fill)` |
| A list of two-line rows with a detail under the selected one | `DetailList.On(w, parent, height, count, rows, detail)`, then `Sync(count)` each frame |
| A list of rows | `VirtualList.ListRows(w, part, …, out node)`: where no rows are drawn it keeps its count, and has no `View` |
| A graph, a timeline | `LineGraph.On(w, parent, width, height, drawn, …)`, `Timeline.On(w, parent, model, width, …, drawn)`: `drawn` is given the graph or the strip |
| A plot whose points are picked | `PlotView.On(parent, texture, new PlotModel(clicked, zoomBox))`, then `model.UnderPointer` |
| A tree, a 3D figure | `TreeList<T>.On`, `OrbitInput.On`: null where the window draws none |

**A gesture is declared on the part.** A drag of a list's rows, their hover cards, a menu on a right-click, a grip that sizes the window:
each is a `NodeBehaviour` on the part's node (`SpecNode.Behave`), plain data with its model. A drawn window's renderer attaches the
pointer's handling to the part's object (`SpecGestures`), which goes with the object; a headless window keeps the data. What a
gesture does must also be on a control: a page has no pointer to drag with.

**A picture is a canvas node.** A graph, a timeline, a plot and a picture are recorded in every window and return their part. What
the view draws on one goes in the `drawn` (or `draw`) function it is given, which runs once it is drawn, so never in a headless window,
whose page shows no picture: a value or an action a page could use is built outside it.

**A factory that returns null.** `TreeList<T>.On` returns null in a headless window (the view lists the tree flat in its place), and
`OrbitInput.On`, `NodeCanvas` and `Spinner` leave their node there and give a null view. A list from `VirtualList.ListRows` is never
null: its `SetCount`, `Rebind`, `Inserted`, `Removed` and `ScrollTo`, `SelectionColumn.Add` and `EmptyLabel` work in every window (with no
rows drawn the last two do nothing).

`ViewConventionsTests.NoViewAsksWhichKindOfWindowItBuilds` fails on a test in `MechJeb2.UI/src`, with no file excepted
(`KodeView` and `KodeHost` are the host, which chooses the kind of window).

## The headless pattern (KodeKit/Headless)

A widget's behaviour lives in a model with no Unity type, tested in MechJebLibTest; KodeKit's uGUI side only draws the model
and feeds it pointer events and keys. This section is the guide to writing one; the sections above describe each model as a
widget uses it, and PORTING.md says how a view uses the widgets.

### What goes in the folder

- **Behaviour, not drawing:** the rules a widget follows (which entry a key picks, where a drag drops, what a nudge does, when a
  popup closes, which rows are in view), its state (the selection, the highlight, the fold, the draft text) and what it tells
  its host. Pixels, objects, fonts, colours and Unity events stay on the KodeKit side (`ChoiceModel` ↔ `Segmented`,
  `ComboModel` ↔ `ComboBox`, `TableModel` ↔ `TableGrid`, `VirtualListModel` ↔ `VirtualList`).
- **No Unity, TMPro or KSP type,** and no `MuMech` type: MechJebLibTest compiles `KodeKit/Headless/*.cs` by itself (a
  wildcard in its csproj), so such a type fails the test build. Positions are plain floats or `FrameBox` (canvas units, y up);
  keys are `PartKey` (`Key(PartKey, source)`), a scope's `ScopeKeys` and `ShortcutKeys` (as ints), mapped from `KeyCode` by
  the widget.
- **C# 8, like the rest of KodeKit,** with two things left out that net48 can't take: default interface members (net48 and
  Unity 2019.4's Mono have no runtime support; the compiler refuses them on net48, CS8701), so a shared behaviour goes in a
  static helper beside the interface; and `Index`/`Range` (`^1`, `a..b`), since net48 has no `System.Index` or `System.Range`
  type (don't polyfill them). A model file opens with `#nullable disable`: MechJebLibTest, which compiles the folder, has
  nullable on.
- **`namespace KodeKit.Headless`;** a `<summary>` on the model with a bullet list of its rules (as `ChoiceModel`'s).

### The model and its view

- **Delegates to the real value:** a model takes `Func`/`Action` delegates to the module's value (`new ChoiceModel(count, get,
  set)`, `GaugeModel(() => value, …)`) and owns only behaviour, so nothing is copied and a module changed elsewhere shows.
  A setter that takes a `ChangeSource` (`Pointer`, `Keyboard`, `Agent`, `Program`, and `Undo` for an undo's write) lets the
  model's `LastSource` and the commit agree.
- **Input widgets** share `ValueModel<T>` (get, set, allow, source) and add their rules in a thin model each (`ToggleModel`,
  `Switch3Model`, `SliderModel`, `TextFieldModel`, `InlineEditModel`). A new widget that edits one value starts there.
- **View state models** (`ViewportModel`, `RangeModel`, `TimelineModel`, `TreeCollection`, and `VirtualListModel` with its
  `GeometryVersion`) keep a version the view polls, and change no module: they are not commits (below).
- **Models of a view-owned control** (`ToolbarModel`, `ScrollAreaModel`, `StatusModel`, `InputLockModel`): the uGUI object
  keeps the value (a button's label and state, a ScrollRect's offset, the tone a view reads), and the model reads it through
  delegates or is told it, and holds the rules and the parts.
- **Read-only models** (`GaugeModel`) read through delegates and never write. **Registries and maps** (`ActionRegistry`,
  `ShortcutMap`) hold what can be run and the keys bound to it; a host polls them.
- **Notifications are events** (`+=`): a second subscriber (a test, the agent bridge) never silences the view
  (`HeadlessConventionsTests.EveryNotificationIsAnEventNotADelegateFieldASecondSubscriberWouldOverwrite`). **Owner callbacks
  stay single** delegates set once by the owner (`Allow`, `Guard`, `IsFixed`, `OwnerAlive`, `OnConfirm`, `CommitPath.Edited`):
  the test lists the ones it accepts.
- **Unity-side handlers** report `KodeWindow.Pointer` or `KodeWindow.Source(ChangeSource.Keyboard)`, never the literal, so an
  agent's outer `CommitPath.As(ChangeSource.Agent)` wins (`HeadlessConventionsTests.EveryUnitySideHandlerReportsTheSourceAHostImposes`).
- **No garbage per frame:** what runs each frame (a sync, a refresh) or on a keystroke allocates nothing, except
  the sort of a ranked filter on Mono ("Filter and type-to-jump" above); formatted text goes into a `CharBuffer`
  (`TableModel`, `GaugeModel`), lists are reused. Allocating calls (`ControlInfo.Of`,
  `Patterns.Check`, the copies) are named as such in their summary and never run per frame.

### The common shape (ui-sdk's option shape)

Every model that has the concept uses the same names (`Headless/ModelShape.cs`). `ModelShapeTests` checks them: a model
with a changeable value goes in its `ValueModels` list, a model that reads keys in its `keyed` list.

- **Value:** `Value` is the value now (a getter call, or the model's own), `Shown` what was drawn after the last `Sync`.
  `ChoiceModel.Value`, `ComboModel.Value`, `StepperModel.Value`, `TimelineModel.Value` (the selected id).
- **Change:** `event Action<ValueChange<T>> ValueChanged`, raised after the change with `Old`, `New`, `Source` and `Reason`
  (a struct: no allocation, no boxing). A change seen by a sync is `Program` and `Programmatic`; a set whose setter keeps the
  value raises nothing. A handler that sets the value again raises the second change inside the first, so the subscribers after
  it hear the second one first, with `LastSource` and `LastReason` already the second's: a handler reads `Shown`, not only the
  change (`TreeCollection` queues its events; the value models don't). On `ValueModel<T>` and the input models on it (`TextFieldModel` too), `ChoiceModel`, `StepperModel`,
  `ComboModel`, `TimelineModel`, `ColorModel`, `ScrollAreaModel` (its offset), `TabPanelModel` (its choice's) and
  `TreeReorder` (a node's sibling index); a tree's check is `TreeCollection<T>.CheckChanged(key, ValueChange<CheckState>)`.
  `SelectionSet` reports by `Version` and `Changed` (a change of a key set as a struct would allocate).
- **Who and why:** `LastSource` and `LastReason` (`ChangeReason`) on the value models and on `ScrollAreaModel`,
  `ReorderModel`, `TreeCollection`, `WindowFrameModel` and `ResizeModel`; `LastSource` only on `ButtonModel`, `FoldModel`,
  `PaletteModel`, `ViewportModel`, `DialogModel` and `TransferModel`; `LastReason` only on `InputLockModel`.
- **Reasons:** a click on an entry is `ItemPress`, a key that moves `ListNavigation`, Enter or Space `Enter`, a nudge `Step`,
  a drag `Drag`, typed text `Typing`, a field left `FocusOut`, Escape `Escape`, a host's change `Programmatic`. An undo stack's write is `Undo` on its commit; the model sees it on its next sync, as
  `Programmatic`.
  A model opens `CommitPath.Because(reason)` around its setter call, so the commit (`Commit.Reason`) and the bridge's change
  feed carry it: the innermost scope wins, a setter's own writes (a nested commit) don't inherit it, an undo stack's write is
  always `Undo`, and a commit made with no scope has its source's (`ChangeReasons.Of`: `Programmatic`, `Undo` or
  `Unspecified`).
- **Flags:** `Enabled` (positive; `EnabledWhen` on Choice, Stepper and Combo, the constructor's `enabled` on the `ValueModel`
  family; also on `ButtonModel` and `ColorModel`, which has `ReadOnly` too): while false the verbs that change the value refuse (a drop-down doesn't open or pick; an open one still moves its
  highlight and closes), and the bridge's `enabled` reads it. `ReadOnly` (`ValueModel.ReadOnlyWhen`): shown,
  every set refused, a field opens no edit. `Invalid`, the negation of `Valid` (fields, steppers, dialogs).
- **Highlight:** `Highlight` is the row or item the keys act on (`ChoiceModel.Highlight`, `TableModel.Highlight`,
  `DialogModel.Highlight`, `ComboModel.Highlight`, `PaletteModel.Highlight`).
- **Keys:** `Key(PartKey, ChangeSource)` on every model that reads keys (Choice, Stepper, Timeline, Viewport, Combo, Palette,
  Dialog, Toggle, Switch3, Slider; the stepper's takes the modifiers held, the dialog's whether Shift is), the source always
  the caller's. `TimelineKey` and `ViewportKey` stay the models' commands;
  `ScopeKeys` stays a scope's routing set (`PartKeys.ToScopeKeys`).
- **Open state:** `CloseReason` and `OpenChange` are the common close vocabulary; `CloseReasons` maps `PopupDismiss`,
  `MenuClose` and `PaletteClose` to and from it. `event Action<OpenChange> OpenChanged` on `ComboModel`, `PaletteModel` and
  `MenuModel` (from their `OpenState`, below; `TreeCollection`'s is per branch, `(key, OpenChange)`), raised once the model is tidy and before its `Opened`/`Closed`;
  `ComboModel.LastClose` and `Close(CloseReason, source)` on all three (a popup layer passes its reason: an outside press, an
  Escape, the owner, a scene change; the view passes its gesture's source, or the one a host imposes). An opening takes its
  gesture's source too (`Open(…, source)`): the views pass Pointer for a click, Keyboard for a shortcut, through
  `KodeWindow.Source`. The menu and palette keep their own `LastClose` enums, one to one with the shared one.

### Composition: the shared primitives (ui-sdk's behaviours)

A list-shaped or popup-shaped model is built from small sealed helpers it holds as fields, as ui-sdk's combobox is a listbox
plus a popover plus typeahead. They decide the rules once; each model sets their options and keeps its public API and events.

- **`ListNav`** (`ListNav.cs`): the highlight over `n` rows (a count delegate, and a skip delegate for rows that can't be
  highlighted: group headers). Options: `Wrap` (a radio group, a dialog's buttons) or clamp (lists), `FromNoneToFirst`,
  `PageStep` (8), `HomeEnd`. `Move`, `Page`, `First`, `Last`, `Set(row, reason)` raise `HighlightChanged(reason)`; `Reset`
  sets the row silently (the model raises its own events in its own order); `Target(from, by)` answers where a move goes for a
  model whose highlight is stored elsewhere (the timeline's selected id, the dialog's focused stop). Allocation-free.
- **`OpenState`** (`OpenState.cs`): `IsOpen`, `Owner`, `LastClose`, `LastSource`; `Open(owner, source)` and
  `Close(reason, source)` change the state and return whether they did (each opening closes once), raising nothing; the model
  reads the change (`LastChange`), tidies its own state, then passes it to `Announce(change)`, which raises `OpenChanged`
  unless a handler undid it in between. `FromDismiss` (a popup layer's reason) and `SourceOf(reason)` (a press is the
  pointer's, a key the keyboard's). The view attaches the `PopupLayer`. An `OpenChanged` handler that throws stops the
  model's `Closed` after it, as a throwing `Closed` handler stops the next one.
- **`ListTypeahead`** (`ListTypeahead.cs`): a `TypeaheadModel` and a `FuzzyFilter` moving a `ListNav`: a typed letter jumps
  (one that finds nothing, or a header, is dropped with the buffer); a new filter text rebuilds the owner's rows (its delegate)
  and highlights the best match, or the selected row when the text is blank.
- **`Disclosure<TKey>`** (in `OpenState.cs`): which of many things are open, by key, over the owner's own set (a
  `TreeState.Open`); with `remembersClosed`, a key never touched takes the caller's default (`KodeWindow`'s folding sections).

| Model | Built from |
|---|---|
| `ComboModel` | `ListNav` (headers skipped, clamped, Home/End only when not filterable) + `OpenState` + `ListTypeahead` |
| `PaletteModel` | `ListNav` (clamped, no Home/End, from none to the first) + `OpenState`; its filter and arming stay its own |
| `MenuModel` | `OpenState` (pointer-only: no `ListNav`); a submenu is a second `MenuModel` on its own `OpenState` |
| `ChoiceModel` | `ListNav` (wraps; each key move selects, through its own `Allow` and commit path) |
| `TimelineModel`, `DialogModel` | `ListNav.Target` over the items in time order, over the focus stops (wraps, the input skipped by Left/Right) |
| `TreeCollection<T>`, `FoldModel` | `Disclosure<string>` over `TreeState.Open`, over the window's section keys |

A new list or popup widget starts from these instead of copying a model's arithmetic.

### Part props: one declaration per part (IPartProps, PartBinder)

ui-sdk's slots (`root`, `item`, `trigger`): a model declares its parts once, and the pixels, the pattern checks and the agent
bridge all read that declaration. `IPartProps` (`PartProps.cs`, beside `IDescribeParts`):

- **Slots:** `SlotCount` and `Slot(s)`, a `PartSlot` each (name, role, focusable, keys; repeated for items, rows, entries),
  made once per model. Slot 0 is the root, the control itself. A part's name is the slot's, or the slot's + "." + its index
  (`item.2`), or the slot's namer (`option.<item>`, a palette's command id, `entry0`), so the names are those the bridge and
  the tests always read.
- **One part identity:** each slot also names the style part its widget paints it with, `PartSlot.Style` (a `StyleParts`
  name: a combo's `row` is `combo-row`, a stepper's `dec` `stepper-button`; null for a slot no styled part paints, as a group
  or a region). Existing parts keep their names; a new part is named `<model kind>-<slot>`. A slot whose look the view picks
  (a choice's or a toggle group's items: joined, tabs, pills, chips, list rows; a button drawn as a list row) takes it from
  the model's `ItemStyle` (`ButtonModel.Style`), which the view sets (`PartSlot.Restyled` keeps one copy of the slot per
  model). A part painted from a slot's flags beside its own (a switch's knob, a tab's underline, a menu entry's bar, a pip's
  empty track) is the view's. The description gives it (`PartDescription.Style`);
  the binder tells each part it paints which model, slot and item it shows (`IBoundPart`: `StyledPart.BoundModel`,
  `BoundSlot`, `BoundItem`, `BoundPartName`), so a test finds "option.2 of the body combo" on screen with no GameObject name;
  and `binder.Bind(slot, item, gameObject, selectable)` adds the slot's own part, so the view names none. Facts:
  `PartIdentityTests` (every declared part has rules in every skin, every `StyleParts` name is a slot's or on a short
  view-only list, the table of each model's slots).
- **State:** `ItemCount(s)` (0: the part isn't shown now, as a closed list's rows) and `Flags(s, i)`, which allocate
  nothing; `LabelOf(s, i)`, a string the model holds (a stepper's "decrease …" is made when its label is set).
- **Intents:** `Press(s, i, source)` (a click: an item picked, a toggle flipped, a stop pressed; false on a part that has no
  click or can't take it now), `Hover` (no model moves a highlight under the pointer: each returns false) and `Key`.
- **`PartsVersion` and `PartsChanged`** move when a part's flags or a slot's count may have changed: at an intent, at a
  highlight move, and at the model's `Sync` when what its flags are made of changed (a `PartsClock` stamp: the value shown,
  the highlight, an `EnabledWhen` that flipped). Never every frame. Two models read a flag live with no version move, as their
  summaries say: `ButtonModel`'s Disabled (it has no sync) and `MenuModel`'s entries' Disabled and On (bumped at open and close
  only); a binder that paints those reads them itself.
- **`PartProps.Describe(m, into)`** is the model's `Describe`; `PartProps.RootFlags(m)` and `PartProps.Enabled(m)` are the
  control's own state, the bridge's `enabled`.

| Model | Slots |
|---|---|
| `ToggleModel` | the switch, check box or chip (a button) (On, Disabled, ReadOnly) |
| `Switch3Model` | the group (Disabled, ReadOnly); a radio per position (On) |
| `ChoiceModel` | the group (Disabled); an item per entry (On, Highlighted: the roving one the keys act on, from a key until a press or a change of the model's own) |
| `SliderModel` | the slider (Grabbed, Disabled, ReadOnly) |
| `RangeSliderModel` | the slider (a group: Disabled, ReadOnly); two thumbs (Grabbed while dragged, Highlighted while active); the track |
| `SplitModel` | `split` (a group: Disabled); `panel.i` (regions); `handle.i` (a separator: Grabbed while dragged, Expanded while neither neighbour is collapsed, Disabled with the split) |
| `BreadcrumbModel` | `breadcrumb` (a navigation: Disabled); `crumb.<path index>` (a link: the last On and Current); `more` (a button, Expanded while its menu is open; only while the path is folded) |
| `FilePickerModel` | `tree`; `node.<key>` (tree items: Expanded while open, the selected file On); `path` (a navigation); `confirm` (a button, Disabled until a file is selected) |
| `OrbitModel` | `view` (a figure: Disabled; Left, Right, Up, Down, PageUp, PageDown, Home) |
| `ZoomStepsModel` | `in` (a button: Disabled at the smallest step), `auto` (a switch: On while automatic), `out` (a button: Disabled at the largest) |
| `CanvasModel` | `canvas` (a region: Disabled); `node.<id>` (a button: On selected, Grabbed while dragged); `link.<id>` (On selected); `port.<id>` (On while it starts the pending link) |
| `TextFieldModel`, `InlineEditModel` | the field (Focus while edited, Invalid, Disabled, ReadOnly); an inline edit's read-out while not edited |
| `StepperModel` | −, the field (Invalid), + (each Disabled while the stepper is); the scrub area while `Scrub` is on (Grabbed while scrubbed) |
| `NumberModel` | `field` (Focus while edited, Invalid while the shown number is out of the range or no number, Disabled, ReadOnly) |
| `TimeFieldModel` | `field` (Focus while edited, Invalid, Disabled, ReadOnly); `segment.y`, `segment.d`, `segment.h`, `segment.m`, `segment.s` (a spin button each, Highlighted while focused; there only while edited) |
| `FormModel` | `form` (a group, Invalid while not valid); `error` (the form-wide error) and `error.<field>` (a status each, there only while shown); `apply` (Disabled while clean or invalid), `revert` (Disabled while clean), `defaults` (Disabled while no field has one) |
| `ComboModel` | the button (Expanded, Disabled), the filter (Invalid), the list, its rows (a header, or an option: On, Highlighted; a check box in a multi-select); `chip.i` (a button each, none unless multi-select); `status` (none while loaded; Invalid when Failed) |
| `ToggleGroupModel` | `group` (Disabled); `item.i` (a toggle button: On, Highlighted from a key until a press or a set, Disabled with the group) |
| `PaletteModel` | the palette (Expanded), the query, the result list, the results (Highlighted, Disabled), the status (Invalid) |
| `MenuModel` | the menu (Expanded); its entries (an action Disabled or On; a submenu entry Disabled, Expanded while its menu is open; a caption; a separator); `submenu` (a menu, there only while one is open) |
| `MenubarModel` | `menubar` (a group); `trigger.i` (a button each: Expanded while its menu is open, Disabled) |
| `SplitButtonModel` | `button` (the main part: Disabled while the default can't be picked); `arrow` (Expanded while its menu is open) |
| `PopoverModel` | `trigger` (a button: Expanded while open); `panel` (a dialog, there only while open) |
| `DialogModel` | the dialog; its focus stops in order (Focus; the input Invalid; Confirm Disabled) |
| `ButtonModel` | `button` (Pressed while a repeat button or a hold to confirm is held, On while a list row is selected, Disabled, Busy while `Pending` says so); `hold` (a meter, On while a hold runs, there only with `HoldToConfirm`) |
| `FoldModel` | `header` (a button, Expanded while open), `panel` (a region, there only while open) |
| `TabPanelModel` | the tab list and its tabs (its `ChoiceModel`'s), the shown page's `panel` (a region labelled by its tab) |
| `ScrollAreaModel` | `viewport` (a region), `scrollbar` (a slider, there only while the content overflows), `jump` (a button, there only while `StickToBottom` has new content) |
| `PipsModel` | `pips` (a meter labelled "3.5 of 5"); `pip.i` (a figure per icon: On while full or half, Mixed while half) |
| `GaugeModel` | `meter` (Invalid while not available, Busy while its value is unknown with `NanIsBusy`) |
| `ToolbarModel` | `toolbar` (a group); its buttons in `danger`, `normal` and `primary` (Disabled; a hidden one isn't a part) |
| `StatusModel` | `status` (Invalid while the tone is Bad) |
| `ColorModel` | `picker` (a group), `area` and `hue` (sliders, Grabbed while dragged), `swatch`, a `bar` per channel; `preset.i` and `recent.i` (a button each, the slots there only once the host handed in swatches) |
| `TooltipModel` | `trigger` (Expanded while its tooltip or card shows), `tip` (a tooltip, there only while shown) |
| `TreeCollection<T>` | `tree`; a `node.<key>` per visible row (Expanded while open, On or Mixed by its check) |
| `WindowFrameModel`, `ResizeModel`, `InputLockModel` | `window`, `grip`, `input-lock` ("Moving and resizing windows") |

`PartBinder` (`PartBinder.cs`, no Unity: it paints through `IPartPaint`, which `StyledPart` implements, and `IPartEnable`,
`KodeKit.SelectableEnable` for a Selectable) keeps a view's parts on the model:

- `Bind(slot, item, part, selectable)` paints a part at once, then again on every `PartsChanged`; `BindRows(slot, rowAt)`
  paints pooled rows through a delegate made once, and `PaintItem` a row just bound to another item; `Clear()` when a popup
  whose model lives on is torn down.
- It sets only the style flags of its mask (`StyleStates.FromModel` unless the view gives one: the dialog's frames take Focus
  alone), so the pointer's and the selection's flags stay theirs.
- It writes `interactable` only when Disabled changes (and at the bind when disabled): a Selectable something else also
  turns off keeps that. A part whose disabled look comes from a CanvasGroup on a parent is bound without its Selectable.
- A repaint allocates nothing.

**Every model whose view paints a state is painted through a binder; no view sets a state look by hand.** Besides the
switches, chips, choices, toggle groups, list rows, drop-downs, palette, dialog, menus, split buttons, popovers, breadcrumb,
pips, pending buttons, hold buttons, forms, colour swatches, canvas, tree and file picker:

- A text field (`EditFields.Field`, and the fields of a stepper, a number field, a time field, an inline edit and a dialog's
  prompt) binds the field slot of its model (the number or time model its commit target hands out, else the text field's)
  with the mask Focus | Invalid: its fade part, its `field-text` part (the theme's field text, `SkinPalette.Bad` while
  Invalid) and its `focus-frame` (shown while Focus, made the first time the model is focused). Disabled stays the field's:
  its fade follows the input and the CanvasGroups above it. An inline edit colours its own text (its read-out has a colour of
  its own), so it gets no `field-text` part.
- A slider binds its `slider` part (no control: its disabled look comes from the slider and the groups above it).
- A folding section binds its chevron as `fold-header` with Expanded as Highlighted: `chevron-right` folded, `chevron-down`
  open, in the header colour. The view sets only its size.
- A stepper binds its three parts (`stepper-button`, `stepper-field`, `stepper-button`) and their controls' interactable.
- An action bar binds its shown buttons by emphasis (`BindRows`; no control: the model reads Disabled from the buttons).

Describe-only, since no view paints one of their flags: `StatusModel` (a tone text's and a status bar's colour is one of six
tones, which the eight style flags can't carry: the table's 256 looks use every bit. A tone is instead its part's variant
(`StyleParts.Toned`: `status.good`, `tone-text.warn`…), which the view switches when the model raises `Changed`; the skins give each
variant its rules, from the theme's `Good`, `Warn`, `Bad`, `Dim` and `Caution`), `TooltipModel` (Expanded shows the tooltip, a visibility, not a look), `ScrollAreaModel` (no flags),
`TabPanelModel` (its tabs are the choice's, bound with it; the panel has no flags), `WindowFrameModel`, `ResizeModel` (Grabbed
has no look) and `InputLockModel` (On has no look). `TableModel`, `TimelineModel`, `ViewportModel`, `OrbitModel`,
`ZoomStepsModel`, `RangeModel`, `GaugeModel` and `ToastQueue` are `IDescribeParts` only: they describe their parts in a `Describe` of
their own.

A debug build checks it: at the next `Sync`, a model on one of the window's commit targets (and a folding section's) that no
binder was made for (`PartBinder.Paints`) is logged once, "model never bound: <factory> made a <type> …" (Spike 274 reads
that line, none expected). A new factory whose model is on a commit target needs nothing more; one whose model isn't calls
`ExpectBound(model, factory)`.

### Describing the parts (IDescribeParts, [NotAWidget], Patterns.Check)

- Every widget model implements `IDescribeParts`: `Label` (as shown: localized, no trailing colon) and `Describe(into)`, a
  `PartDescription` per part (role, label, flags such as on, focused, highlighted, disabled, read-only, invalid, expanded, and
  the keys it handles). A model with part props describes through them (`PartProps.Describe`).
- Every other class in the folder carries `[NotAWidget("why")]` (a queue, a placer, a maths helper, an event payload).
  `PatternChecksTests` fails on a class with neither, on one with both, and on a mark without a reason.
- `Patterns.Check(model)` runs ui-sdk's checks on a description: every focusable part has a label and
  handles a key, a radio group has exactly one item on, no two items focused and no two highlighted, an option list has at
  most one on, one focused and one highlighted (Highlighted is the active option, Focus the keyboard's), names are unique. `PatternChecksTests` holds a sample of every describing model (`EveryDescribingModelHasASampleHere`) and checks
  them all; add the new model's sample there. The agent bridge's `ControlInfo.Of(target)` reads the same description.

### A new model's registrations

The shared tests in `MechJebLibTest/KodeKitTests/` look for every model; each names what it misses:

- `PatternChecksTests.Samples`: a sample of every `IDescribeParts` class (a generic one by its generic definition); a sample
  must describe at least its root part, and a Tab or Radio group needs exactly one item on.
- `PartPropsTests.HandWritten`: the golden description of each sample, a `[Type n]` block sorted by type name;
  `PartPropsTests.Fixes` only where part props change a flag on purpose; `PartPropsTests.Declared` for a model a
  `PartBinder` view draws.
- `ModelShapeTests.ValueModels` for a model with a changeable value, and the `keyed` list of
  `EveryModelThatReadsKeysTakesAPartKeyAndASource` for one that reads keys.
- `HeadlessConventionsTests.OwnerCallbacks` for each single delegate an owner sets (any other public delegate field fails).
- `[NotAWidget("why")]` on every other public class of the file.
- For a model the agent bridge lists: `IAgentControl` on the model (its kind, `Read`, `Run`; no edit to `ControlInfo`,
  `ControlActions` or `UiAgent`), the type in `AgentControlTests.EveryModelTheBridgeListsDeclaresItsAgentSurface`, and
  `UiAgent.RegisterInput` only for an act that needs the real widget.

### The commit path, undo, and what a model tells its host

- A value a player edits goes through the window's commit path (`CommitPath`, `CommitTarget`: "Edits and commits" above):
  the setter, the window's `Edited`, then a `Commit` with the value before and after, what was asked, the source and actor.
  `Committed` fires as the gesture goes on, `Settled` once it is final. A model never writes the module around its target.
- Undo is opt-in per window (`w.UndoButtons()`, "Undo and redo" above): a stack records nothing until the view opts in, and
  undo never re-engages a flight mode or an autopilot. A control whose value isn't the whole of its change gives its target
  an `IUndoState`.
- In: module state the player would call an edit (a value, a list edited in place through `ListEdits`). Out: view state (pan,
  zoom, a picked range, folds, a highlight) and actions that make or remove modules ("What goes through the commit path"
  above).

### Keys, popups and overlays

- **Keys** come through a keyboard scope (`KeyboardScopes`, `KeyScope`: "Keyboard scopes" above), never `Input.GetKey*`
  in a view: the top scope alone gets the keys it routes, it holds KSP's keyboard lock while open and lets it go once Escape and
  Enter are up. A pointer over a window leaves the keyboard to KSP, so a model's modifier must not be a flight key (Right Shift
  or Left Alt for a ×10, never Left Shift, Left Ctrl or Right Alt). Shortcuts go through `ShortcutMap`'s rules (opt-in, none
  bound by default, checked against KSP's bindings).
- **Popups** are placed by `PopupPlacer` and closed through the shared stack of `PopupLayers` (`Popups.Layers`: an outside
  press, Escape through the scope, the owner closing, a scene change): "Where a popup goes and what closes it" above.
- **Overlays** each have a sorting order in `Overlay.cs` ("Overlays" above); a new one takes a free order in that table.

### A model and the agent bridge

`KodeKit/Agent` (`UiAgent`, `AgentServer`, off unless KSP is launched with `-mechjeb-ui-agent <port>`) reads the commit targets and their
models and acts through the models (`ControlActions.Run` inside `CommitPath.As(ChangeSource.Agent)`): "The agent bridge"
above. A model the bridge lists declares what it may read and do with it (`IAgentControl`, implemented explicitly beside its
public verbs: its kind, its `Read` into a `ControlInfo` and its `Run`, with the shared parsing in `AgentControl`; a fact in
`AgentControlTests`); name every control ("Names and descriptions" above). For a model with part props, the bridge's `enabled` is its root part's Disabled (the flag its view
paints), and a flip or a select runs the part's `Press`, as a click does.

### How to test a model

- **MechJebLibTest facts:** `MechJebLibTest/KodeKitTests/<Model>Tests.cs`, one fact per rule, named as the rule
  (`PickingTheSelectedEntryStillCallsTheSetter`). Run them with
  `dotnet test MechJebLibTest/MechJebLibTest.csproj -c Debug --no-build --filter "FullyQualifiedName~KodeKitTests"` after a
  build.
- **No garbage:** a fact for each per-frame or per-keystroke path wraps it in `AssertionExtensions.ShouldNotAllocate(() => …)`
  after one warm-up call (`CharBufferTests`, `TableModelTests`, `ComboModelTests`, `FuzzyTests`, `GaugeModelTests`). Only a
  path that calls `List.Sort` skips the check on Mono (`AssertionExtensions.OnMono`), with the reason beside it.
- **Sequences of enums:** compare them with `AssertionExtensions.EqualSequence`: `Assert.Equal` of an enum array against a
  list fails on CI's Mono.
- **Pattern checks and registrations:** "A new model's registrations" above (its own heading).
- **In game:** a test mod on a Debug build with its PDBs: clicks through uGUI's event system, real input where keys matter
  (Windows), a run on a second OS, looks at UI scale 1 and 1.5 in the Flat and Classic skins and in zh-cn when it shows
  text, and frame time and garbage against dev when it touches a per-frame path.

### Index of the models

Tests: `MechJebLibTest/KodeKitTests/`.

| File | Types | What | Drawn by |
|---|---|---|---|
| `ChoiceModel.cs` | `ChoiceModel`, `ChangeSource` | one choice out of several, with the source of each change | `Segmented`, `Tabs`, `MasterDetail` |
| `ModelShape.cs` | `ChangeReason`, `CloseReason`, `ValueChange<T>`, `OpenChange`, `ChangeReasons`, `CloseReasons`, `PartKeys` | the shape every model shares: why a value changed or something closed | every model |
| `ListNav.cs`, `OpenState.cs`, `ListTypeahead.cs` | `ListNav`, `OpenState`, `Disclosure<TKey>`, `ListTypeahead` | the shared primitives: a list's highlight, an open state with its close reason, which keys are open, typing over a list | the list and popup models |
| `ButtonModel.cs` | `ButtonModel`, `PressFlash`, `HoldRepeat` | a button's press, its flash's timing, a held repeat button; opt-in hold to confirm (`HoldToConfirm`: pointer only, runs once at full; the agent's press runs at once); opt-in `Pending` (presses refused from every source, the agent's too: the action is already running; the part Busy) | `Button`, `IconButton`, `HeaderButton`, `RepeatButton`, `ListRow`, `KodeWindow.HoldToConfirm`, `KodeWindow.Pending` |
| `TooltipModel.cs` | `TooltipModel`, `TooltipTarget` | the shown tooltip or card, the text that follows the pointer, the card's live timer, parts | `Tooltips` |
| `StepperModel.cs` | `StepperModel` | a nudge's step and ×10, Up/Down in the field; opt-in scrub, wheel, small step and percent | `Stepper`, `StepperViews` |
| `ValueScale.cs`, `RangeSliderModel.cs` | `ValueScale`, `ScaleKind`, `RangeSliderModel`, `FloatRange` | a value on a linear or log track; a slider with two thumbs | `Slider` (log), `RangeSlider` |
| `CommitPath.cs` | `CommitPath`, `CommitTarget<T>`, `Commit`, `IUndoState`, `ChangeActor`, `ChangeSources` | every edit through one path with its source and actor | every value widget |
| `UndoStack.cs` | `UndoStack`, `UndoHistory` | undo and redo of a window's commits, by actor | `w.UndoButtons()` |
| `InputHistory.cs` | `InputHistory`, `InputHistoryBrowser` | recent values of a field, Up/Down | `EditFields.Field(...).History(key)` |
| `FocusRecovery.cs` | `FocusRecovery`, `FocusSnapshot` | a field keeps its edit across a rebuild | `KodeWindow` rebuilds |
| `TextFieldModel.cs` | `TextFieldModel`, `InlineEditModel` | a field's edit session (opt-in `MultiLine`: Enter inserts a line, Ctrl+Enter commits, `MaxLines`); a read-out edited in place | `EditFields.Field` (`.MultiLine(lines)`), `EditUi.Inline` |
| `NumberModel.cs` | `NumberModel`, `NumberRange`, `NumberParser`, `NumberProblem` | a number field with a range: out of it is Invalid and not written; parse, format, opt-in step grid | `EditFields.Field(..., range:)`, `EditUi` on an editable with `EditableRanges` |
| `TimeFieldModel.cs` | `TimeFieldModel`, `KspCalendar`, `TimeFieldMode`, `TimeSegment` | a time in seconds as y/d/h/m/s segments: step with carry, typing fills segments, one `Parse`, `Format` into a `CharBuffer` | `EditFields.TimeField` |
| `FormModel.cs` | `FormModel`, `IFormField`, `FieldError`, `FormSnapshot` (drafts on `ValueModel<T>`) | fields edited as drafts and written together: Dirty, Valid with rules, one Apply (one commit, one undo step), Revert, Defaults, errors shown once touched | `KodeWindow.Form` (`FormView`, `.InForm`) |
| `FuzzyMatcher.cs` | `FuzzyMatcher`, `FuzzyFilter` | type letters to filter and rank | the editor's filter, `ComboBox`, the palette |
| `TypeaheadModel.cs` | `TypeaheadModel` | type to jump in a focused list | lists |
| `ComboModel.cs` | `ComboModel` | a drop-down you type into; opt-in chips (`MultiSelect`), a typed text (`FreeText`, `Match`), a status row (`State`) | `ComboBox` (`.MultiSelect()`, `.FreeText(..)`, `.ListStates()`) |
| `VirtualListModel.cs` | `VirtualListModel` | only the rows in view are built; opt-in `State` (a status row in place of the rows) | `VirtualList` (`StatusLabel()`) |
| `ToggleGroupModel.cs`, `GridNav.cs`, `ListStatus.cs` | `ToggleGroupModel`, `GridNav`, `ListStatus`, `ListState` | a group of toggle buttons (single, multiple, deselectable); a 2-D highlight over a grid (model only); a list's Loaded, Loading, Failed or Empty state | `ToggleGroup`, `SelectionGrid` (columns), `ComboBox`, `VirtualList` |
| `ReorderModel.cs`, `TransferModel.cs`, `AutoScrollModel.cs` | `ReorderModel`, `TransferModel`, `AutoScrollModel` | drag to reorder, move between lists, scroll near the ends | `ListDrag` |
| `ToastQueue.cs` | `ToastQueue` | short notices, timed, queued, counted | `Toasts` |
| `DialogModel.cs` | `DialogModel`, `DialogQueue` | modal confirmations and prompts | `Dialogs` |
| `ViewportModel.cs` | `ViewportModel` | pan and zoom of a graph's axis | `LineGraph.View` |
| `PlotModel.cs` | `PlotModel`, `PictureModel` | what the pointer picks on a plot (a point, a zoom box); a picture's size | `PlotView`, `KodeWindow.Picture` |
| `NodeBehaviours.cs` | `NodeBehaviour`, `ReorderDrag`, `TransferDrag`, `RowCards`, `ContextMenuOf`, `ResizeDrag` | a gesture declared on a part's node | `SpecGestures` |
| `OrbitModel.cs` | `OrbitModel`, `OrbitView`, `OrbitZoomLimits` | turn, tilt and zoom of a 3D figure's camera | `OrbitInput` (the Topographic Map) |
| `ZoomStepsModel.cs` | `ZoomStepsModel`, `ZoomSteps` | a figure's size in steps, automatic or by hand: "+", the automatic size's toggle, "−", greyed at the ends | the Topographic Map's size buttons (`TopoMapView`) |
| `RangeModel.cs`, `SampleStats.cs` | `RangeModel`, `SampleStats` | a range and points on a graph, their values | `LineGraph.EnableRanges` |
| `TimelineModel.cs` | `TimelineModel` | items on lanes along time | `Timeline` |
| `GraphReadoutModel.cs` | `GraphReadoutModel` | a graph's values under the pointer | `LineGraph.EnableReadout` |
| `PreviewModel.cs` | `PreviewModel<T>` | a hovered entry previews its effect | the planner's ghost orbit |
| `ShortcutMap.cs`, `ActionRegistry.cs` | `ShortcutMap`, `ActionRegistry`, `UiAction` | opt-in keys for windows and actions; `HintOf` the keys bound to an action as text | `Shortcuts` (`HintOf`), the menus' and the palette's hints, tooltips' hint line |
| `ShortcutKeyModel.cs` | `ShortcutKeyModel` | one action's key set by key names (`RightControl+Y`) and cleared, under the map's rules | `SpecRecorders.ShortcutKey`, a headless Keyboard shortcuts window |
| `PaletteModel.cs` | `PaletteModel`, `PaletteCommand` | type to find and run a window or a command (a command's `Hint`) | `CommandPalette` |
| `MenuModel.cs` | `MenuModel`, `MenuEntry` | a pointer-only menu: opt-in submenus with a grace path, radio entries, hints | `ContextMenus`, `Menubar`, `SplitButton` (`MenuPopup`) |
| `MenubarModel.cs`, `SplitButtonModel.cs`, `PopoverModel.cs` | `MenubarModel`, `SplitButtonModel`, `PopoverModel` | triggers that open a menu each and move it on hover; a main action and an arrow menu; a panel under a trigger | `Menubar`, `SplitButton`, `Popover` |
| `HoverModel.cs` | `HoverModel` | a tooltip's and a hover card's open and close delays | `TooltipModel` (`Tooltips`) |
| `SelectionSet.cs`, `MarkdownTable.cs` | `SelectionSet`, `MarkdownTable` | several rows checked; a copy as a Markdown table | `SelectionColumn`, `StageStatsTable.CopyButtons` |
| `GaugeModel.cs` | `GaugeModel`, `GaugeZone`, `GaugeRating`, `GaugeWords` | a value on a scale with low, high and optimum; opt-in busy (`NanIsBusy`) | `KodeWindow.Meter` |
| `PipsModel.cs` | `PipsModel`, `PipFill` | a read-only count of icons, full, half or empty | `KodeWindow.Pips` |
| `PresenceModel.cs` | `PresenceModel`, `PresencePhase` | the timing of an object that fades or slides in and out (helper) | `Presence.Fade`, `Presence.Slide` |
| `PopupPlacer.cs`, `PopupLayers.cs` | `PopupPlacer`, `PopupLayers` | where a popup goes and what closes it | `Popups`, `ComboBox`, dialogs, toasts |
| `TreeCollection.cs` | `TreeCollection<T>`, `TreeState`, `TreeReorder<T>` | trees: folds, search, checks | `TreeList` |
| `StyleSheet.cs`, `Skins.cs` | `StyleSheet`, `StyleTable`, `StyleRule`, `StyleLayer`, `StyleStates`, `StyleParts`, `SpriteIds`, `Skins`, `SkinPalette` | state looks from per-skin rule tables | `StyledPart` |
| `AuthorRules.cs` | `AuthorRules` | a theme's own rules (the author layer) and the sheet built with them | `Theme.Rules`, `Styling.SheetOf` |
| `ThemeMetrics.cs` | `ThemeMetrics`, `Insets` | a theme's metric tokens: widget paddings and proportions, their defaults and Compact's | `Theme.Metrics`, the factories that read them |
| `ValueModel.cs`, `ToggleModel.cs`, `SliderModel.cs` | `ValueModel<T>`, `ToggleModel`, `Switch3Model`, `SliderModel` | switch, check box, chip, Switch3, slider | `Switch`, `CheckBox`, `Chip`, `Switch3`, `Slider` |
| `WindowFrameModel.cs` | `WindowFrameModel`, `ResizeModel`, `FrameBox` | move, clamp, snap and resize windows | `WindowBehaviour`, `ResizeGrip` |
| `InputLockModel.cs` | `InputLockModel`, `InputLockAction`, `InputLockReason` | a window's click-through lock policy: hover, right button, host-owned lock, hidden window; one status part | `WindowBehaviour` |
| `KeyboardScopes.cs` | `KeyboardScopes`, `KeyScope` | who has the keyboard | `KeyboardScope`, `FieldKeyboardLock` |
| `SharedOff.cs` | `SharedOff`, `ISharedClaims` | uGUI's navigation turned off by several mods' copies of KodeKit: the first saves its value, the last puts it back | `KeyboardScope` |
| `TableModel.cs`, `CharBuffer.cs` | `TableModel`, `TableSelection`, `CharBuffer` | a table of live cells, its selection and copies; opt-in sorting and column resize | `TableGrid` |
| `SplitModel.cs` | `SplitModel` | two or more panels with a handle between each pair: fractions, limits, collapse, one save per drag | `Split`, `MasterDetail` (with a split) |
| `BreadcrumbModel.cs` | `BreadcrumbModel` | a path of places, a press cuts it after the crumb; a long path folds its middle into a menu | `Breadcrumb` |
| `FilePickerModel.cs` | `FilePickerModel`, `FileEntry` | a tree of folders and files the host lists (lazy per folder), an extension filter, one file selected, the breadcrumb of the folder in use | `FilePicker.Open` (in a `DialogModel`) |
| `CanvasModel.cs` | `CanvasModel`, `CanvasNode`, `CanvasPort`, `CanvasLink` | a 2-D view (pan, zoom about the pointer), nodes with ports and links as the host's data, hit tests, a node dragged, a link made, the selection removed through the host | `NodeCanvas` |
| `PartDescription.cs` | `IDescribeParts`, `PartDescription`, `Patterns`, `NotAWidgetAttribute` | parts and the pattern checks | (tests, the bridge) |
| `PartProps.cs`, `PartBinder.cs` | `IPartProps`, `PartSlot`, `PartProps`, `PartsClock`, `PartBinder`, `IPartPaint`, `IPartEnable` | each part declared once: flags, labels, intents; painted onto a view | `StyledPart`, `PartBinding`, the views above |
| `FoldModel.cs` | `FoldModel`, `LazyBuild` | a folding section's open state and parts; build a panel on its first show | `Section`, `Group`, `LazyPanel` |
| `TabPanelModel.cs` | `TabPanelModel`, `TabIndex` | the tab list, the page it shows and the window's own selected tab | `Tabs` |
| `ScrollAreaModel.cs` | `ScrollAreaModel` | a scroll area's offset, extents, overflow rule, wheel step, scroll-into-view and parts; opt-in `StickToBottom` (following, new content, a jump part) | `ScrollAreaView` (`ScrollList`, `.StickToBottom()`) |
| `ToolbarModel.cs` | `ToolbarModel`, `ToolbarEmphasis` | an action bar's buttons by emphasis, with the label, enabled state and visibility each button has now, as parts | `ActionBar` |
| `StatusModel.cs` | `StatusModel`, `StatusTone` | a state shown by a colour: the tone read each frame, when it is drawn again, one status part | `StatusBar`, `ToneText` |
| `ColorModel.cs` | `ColorModel`, `ColorPart`, `ColorChannel` | a colour with its hue, saturation and brightness (hue kept on grey), picks of the square, hue bar and bars, one drag as one commit, hex and channel text, parts; the bridge's `set` and `channel`; opt-in presets and recent colours (`SetPresets`, `SetRecent`, `PickPreset`, `PickRecent`) | `ColorPicker` (`.Presets`, `.Recent`) |
| `ControlInfo.cs` | `ControlInfo` | a control as an agent reads it | the agent bridge |
| `IAgentControl.cs` | `IAgentControl`, `AgentControl` | what a model lets the bridge read and do (its kind, `Read`, `Run`), and the parsing they share | the agent bridge |
| `ControlActions.cs`, `ControlMatch.cs` | `ControlActions`, `ListEdits`, `ControlMatch`, `StableRefs` | an agent's acts, names and stable refs | the agent bridge |

## Design notes

Why some rules of the reference are what they are. Most come from one fact: a pointer over a window leaves the keyboard to
KSP (the hover lock keeps it), so a key or a modifier held over a widget also flies the vessel.

- **Stepper ×10:** Left Shift is KSP's throttle up, so holding it over − or + for a ×10 would raise the throttle too. Either
  Alt gives ×10, but the texts name Left Alt: on Windows, AltGr (the right Alt of AZERTY and QWERTZ layouts) also sends Left
  Ctrl, KSP's throttle down. In a focused field the field's lock keeps the keyboard, so any modifier is safe there.
- **Selection column:** no Shift range or Ctrl toggle, since Left Shift and Left Ctrl are KSP's throttle keys, live over a
  window: held over a click they would move the throttle.
- **Split handles and table column edges:** pointer-only in game (no scope, and the arrows, Home, End and Enter are flight and
  camera keys over a window); `SplitModel.Key` serves the bridge and the tests.
- **Node canvas, breadcrumb, file picker:** pointer-only in game. The canvas has no keyboard scope and no Delete key (Delete is
  KSP's `UIMODE_DOCKING`): a node or link is removed by the × on the selected item, which is a pointer press. `CanvasModel.Key`
  and `BreadcrumbModel.Key` serve the bridge and the tests; the picker's keys are its dialog's (Enter, Escape, Tab).
- **List drags, trees, graphs, the timeline:** no keys. Alt is KSP's `MODIFIER_KEY`, the arrows, keypad +/- and Home/End
  are flight or camera keys, `*` too, and a list row or a plot has no keyboard lock; Escape is KSP's pause key. Their models
  take keys for the bridge and tests.
- **Graph ranges on the right button:** the left drag pans and the double-click resets the view, Shift, Ctrl and Alt are
  flight keys, and a mode toggle would be a state to remember and a control to place.
- **No undo keys:** with no field focused, Ctrl and Z are KSP's throttle keys, and an edit ends (Enter) before its mistake is
  seen, so a chord would reach the vessel. Undo is the title bar's icons.
- **Focus never moves to a neighbour** after a rebuild: a focused field holds KSP's keyboard lock, and the flight keys would
  be gone without the player having clicked a field.
- **The context menu is never the only way:** a Mac trackpad's Ctrl+click is no right-click in KSP (Left Ctrl is throttle
  down), so every entry also exists as a button or icon.
- **Toasts under a dialog are dimmed, not hidden:** hiding would need the toasts to follow the dialogs, and a toast whose timer
  ran while hidden would be lost unseen.
- **Copy and Copy table as Markdown are two buttons**, not a format choice: each is one click, and neither hides a state that
  changes the other.
- **KodeUI has no tree widget:** KodeUI compiles alone (it can't use `KodeKit.Headless`), so the tree is KodeKit's. `TreeList` draws a `TreeCollection` on a `VirtualList`.
- **Off by default:** a new bar, meter or preview in a flight window ships behind a setting, so no window changes for a
  player who doesn't turn it on (the meters, the planner preview).

## Rules learned

- A list whose rows are placed by hand (`VirtualList`) has no layout group on its content: each row is a layout root and gets
  the height the list gives it, so a row whose text can wrap needs its height measured at the list's width (`SetRowHeights`),
  or it would overflow its neighbours.

- A row that takes drags (`ListDrag`) is the nearest drag handler under the pointer: the window's drag and the list's
  ScrollRect drag never see a drag that starts on it, so nothing else needs to be told.

- A `LayoutElement` with `flexibleWidth = -1` does not stop a layout group's own flexible width: -1 means "no opinion".
  To pin a grid or a segmented bar to its preferred width, set 0 (`FlexibleLayout(0f, 0f)`).
- A `ColorBlock` tint above 1 does not brighten anything. Widgets dim their resting tint (0.8) so that hover can go to white.
- A selectable that switches looks (selected or not) is a `StyledPart` with its rules in `Headless.Skins`, which writes the
  sprite, the fill and the tint for the state. Swapping the sprite alone would leave the previous tint on the renderer.
- `TableLayout` places its rows' cells itself. The rows are `TableRow`s, no-op layout groups, so uGUI's layout passes still
  walk down into the cells, and a change in a cell still walks up to the table.
- Views read the Section headers setting when they build. A change rebuilds the windows; skins only restyle them.
- A click must leave no uGUI selection on a button, toggle, switch, slider or scrollbar: uGUI selects on pointer down, and
  a later Enter or Space (its Submit) then clicks the selected widget again, and the arrows move a selected slider. Every
  such widget goes through `KodeWindow.NoSelect` (navigation None, the only setting that stops the select on pointer
  down); a new widget made outside `Button`, `ListRow`, the toggles, `Slider` and the scroll views calls it too. Text
  fields keep uGUI's selection: it is their keyboard focus.
