# Using KodeKit in another mod

KodeKit is MechJeb2's UI toolkit for KSP 1.12: windows, widgets, dialogs, menus and keyboard handling on uGUI and TextMeshPro,
all built in code, with no asset bundle and no Unity Editor step. It sits on KodeUI, a small layer on uGUI. Both are MIT.

This guide is for a mod that wants its own windows built with KodeKit. KodeKit is shared **as source, not as a DLL**: your mod
copies KodeKit's and KodeUI's sources and compiles them into its own assembly. No player install then has to match two mods'
versions of a shared DLL, and you choose when to take a newer KodeKit. MechJeb and your mod each run their own copy in the same
game; the few places where two copies meet are settled, as long as you follow step 2.

## 1. Copy the sources

From a MechJeb2 checkout (https://github.com/MuMech/MechJeb2, branch `dev`), copy into your project:

| From MechJeb2 | To your project | What |
|---|---|---|
| `MechJeb2.UI/KodeKit/` (all of it, `Headless/` and `Agent/` included) | `KodeKit/` | the widgets, their headless models, the agent bridge and its MCP server (`Agent/mcp/`), `LAYOUTS.md` (the reference), this guide |
| `MechJeb2.UI/KodeUI/` | `KodeUI/` | KodeUI, as MechJeb uses it |
| `Localization/KodeKit-*.cfg` | your `GameData/<YourMod>/Localization/` | KodeKit's own texts (step 3) |

Take both folders from the same MechJeb2 commit: `MechJeb2.UI/KodeUI/` is MechJeb's own element and layout layer, maintained
in MechJeb2 with no upstream sync, and the KodeUI that KodeKit is built and tested on. Write the commit you copied from down
somewhere in your project, so you know what to compare against later.

Don't copy `MechJeb2.UI/src/`: that is MechJeb's own windows and its host, and it needs MechJeb.

Licences: ship `KodeKit/LICENSE.md` and `KodeUI/LICENSE.md` with your mod (MechJeb ships them as `LICENSE-KodeKit.md` and
`LICENSE-KodeUI.md` beside its DLLs).

## 2. Write your `KodeKitHost`

KodeKit reads a few settings that must differ between two mods' copies. They are in a class you write, **outside** the copied
folders, so copying a newer KodeKit never overwrites it. KodeKit has no default: without this class, your copy doesn't build.

```csharp
namespace KodeKit
{
    internal static class KodeKitHost
    {
        // the start of KodeKit's own text keys in your localization files (step 3)
        public const string LocPrefix = "#YourMod_KodeKit_";

        // the tag at the start of every line your copy of KodeKit writes to KSP's log
        public const string LogTag = "[YourMod]";

        // the agent bridge (step 6): what starts it, and where it reads its token
        public const string AgentArgument = "-yourmod-ui-agent";
        public const string AgentPortVariable = "YOURMOD_UI_AGENT_PORT";
        public const string AgentTokenVariable = "YOURMOD_UI_AGENT_TOKEN";

        // added to the sorting order of every KodeKit overlay (drop-down lists, menus, toasts, dialogs, tooltips)
        public const int OverlayOrderOffset = 20;
    }
}
```

- It must be `KodeKit.KodeKitHost`, with these six constants.
- Each value must differ from MechJeb's (`#MechJeb_NewUI_`, `[MechJeb2.UI]`, `-mechjeb-ui-agent`, `MECHJEB_UI_AGENT_PORT`,
  `MECHJEB_UI_AGENT_TOKEN`, `0`) and from any other mod's copy.
- `LogTag` starts every line your copy of KodeKit writes to KSP's log (a dialog shown, a toast, an action that threw), so a
  player's log tells your windows' lines from MechJeb's. KodeUI's own few lines keep their own tags.
- `OverlayOrderOffset`: KodeKit's overlays use orders 100 to 110 above KSP's dialog canvas, plus this offset. Keep two copies
  at least 20 apart; MechJeb uses 0. All of a higher copy's overlays draw over all of the lower copy's: with 20, your
  drop-down lists and toasts (120, 123) show above a MechJeb dialog (105), and MechJeb's tooltips (110) under your menus (121).

## 3. Localization

KodeKit's own texts (a dialog's OK and Cancel, a list's "Loading…" and "No item matches.", the meters' words, key names)
are 80 keys in `Localization/KodeKit-<language>.cfg`. KSP keeps one text per key in the whole game, so ship them under **your**
prefix: in each copied file, replace `#MechJeb_NewUI_` with your `LocPrefix`. For example, in a bash shell:

```bash
for f in GameData/YourMod/Localization/KodeKit-*.cfg; do sed -i 's/#MechJeb_NewUI_/#YourMod_KodeKit_/' "$f"; done
```

MechJeb has them in English and Simplified Chinese so far; a language without the file shows the keys. Your windows' own texts
go in your own keys, read with `KodeWindow.Loc("#YourMod_...")` (KSP's `Localizer.Format`) or passed as `"#key"` where a widget
takes a text.

## 4. The project

Target .NET Framework 4.8 and C# 8, the language MechJeb builds KodeKit (its `Headless/` folder included) and `KodeUI/` with.
Code there uses no default interface members (no runtime support on net48 and Unity 2019.4's Mono) and no `Index`/`Range` (net48
has no such types). With an SDK-style project:

```xml
<PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>8</LangVersion>
    <Nullable>disable</Nullable>
    <!-- the files are listed below; without this, the SDK's own list doubles them (NETSDK1022) -->
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <!-- the KSP install's managed DLLs -->
    <KspManaged>$(KSPDIR)\KSP_x64_Data\Managed</KspManaged>
</PropertyGroup>

<ItemGroup>
    <Compile Include="KodeKit\**\*.cs" />
    <Compile Include="KodeUI\**\*.cs" />
    <Compile Include="src\**\*.cs" />   <!-- your KodeKitHost and your windows -->
</ItemGroup>

<ItemGroup>
    <!-- .NET Framework 4.8's reference assemblies, for a machine without its targeting pack -->
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />
</ItemGroup>

<ItemGroup>
    <Reference Include="$(KspManaged)\Assembly-CSharp.dll" Private="false" />
    <Reference Include="$(KspManaged)\Assembly-CSharp-firstpass.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.CoreModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.UI.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.UIModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.IMGUIModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.TextRenderingModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.InputLegacyModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.ImageConversionModule.dll" Private="false" />
    <Reference Include="$(KspManaged)\UnityEngine.Physics2DModule.dll" Private="false" />
</ItemGroup>
```

Everything compiles into your mod's DLL. Never ship a separate `KodeKit.dll` or `KodeUI.dll`: KSP binds assemblies by name, so
two mods' copies of a DLL with the same name would collide.

## 5. A first window

KodeKit has no window manager of its own: your code makes the windows, syncs them each frame and destroys them. A minimal host
for the flight scene:

```csharp
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

[KSPAddon(KSPAddon.Startup.Flight, false)]
public class MyWindows : MonoBehaviour
{
    KodeWindow window;
    string note = "";
    int body;

    void Start()
    {
        // a theme first: KodeKit's default theme wants sprites from GameData/KodeUI, which no mod ships
        if (Theme.Current == null) Theme.Set(Theme.Flat(Theme.KspStock()));

        var canvas = (RectTransform)Overlay.Root.transform;   // KSP's dialog canvas
        window = new KodeWindow(canvas, "My mod", 300, Vector2.zero);
        window.Behaviour.ScreenTopLeft = new Vector2(300, 110);

        // the window's parts (IPart): each factory takes the part it builds in and returns its widget's part
        IPart root = window.RootPart;
        IPart row = KodeWindow.Row(root);
        KodeWindow.Label(row, "Note");
        EditFields.Field(window, row, () => note, s => note = s, 160, kind: FieldKind.Text);

        row = KodeWindow.Row(root);
        KodeWindow.Label(row, "Body");
        new ComboBox(window, KodeWindow.UI(row), () => body, v => body = v, () => new[] { "Kerbin", "Mun", "Minmus" }, true, null, "Body");

        row = KodeWindow.Row(root);
        KodeWindow.Button(row, "Ask", () => Dialogs.Confirm(window.Root.gameObject, "My mod", "Really?", null, () => Debug.Log("yes"), false));
    }

    void Update()
    {
        // the bound getters, live labels and enabled states are read here, once a frame
        if (window?.Root != null) window.Sync();
    }

    void OnDestroy()
    {
        if (window?.Root != null) Destroy(window.Root.gameObject);
    }
}
```

- **Close button:** hides the window (`Root` inactive) unless you set `window.OnClose`.
- **Scale:** `window.Behaviour.Scale` (1 by default); MechJeb sets it from its own UI scale setting.
- **Click-through:** by default each window takes KSP's control locks while the pointer is over it
  (`WindowBehaviour.ManageLocks`, true). MechJeb turns that off and locks once for all its windows; you don't need to.
- **Keyboard:** a focused field takes KSP's keyboard lock under its own id, so typing doesn't fly the vessel. No flight key
  acts on a hovered widget.
- **Themes:** `Theme.KspStock()` is KSP's own look; `Flat`, `Classic`, `Glass` and `ZTheme` are built on a theme you pass in.
  Your theme is your copy's alone: MechJeb's theme doesn't change yours. `Theme.Set` restyles live windows. A theme's widget
  paddings and proportions are its metric tokens, `Theme.Metrics` (`th.Metrics.PillPadding = new Headless.Insets(6, 6, 0, 0)`;
  every token and its default: LAYOUTS.md, "Skins"). Set paddings before you build the windows: they are read at build.
- **What else is there:** `KodeKit/LAYOUTS.md` is the reference to every widget, layout, dialog, menu, the keyboard and the
  agent bridge, with screenshots in `KodeKit/doc/`. List its headings first: it is long. Widget behaviour lives in Unity-free
  models in `KodeKit/Headless/`, which you can unit test without KSP.
- **A second monitor:** a window can live on a canvas shown on another Unity display (`canvas.targetDisplay = 1`, or a camera
  on that display; SideView gives one). Its popups, context menus and tooltips then open on that canvas, beside it
  (`Overlay.RootFor`); dialogs, toasts and the command palette stay on the main screen. Code of yours that places something at
  an absolute pointer position (`PointerEventData.position`, `pressPosition`, `Input.mousePosition`) converts it first with
  `Displays.Pointer(raw)`: on another display those are raw, in the main screen's space. Differences of positions (a drag by
  its delta) and points from `RectTransformUtility.WorldToScreenPoint` need nothing.

### Restyle one part

A skin's look is a rule sheet (`Skins.Common`, LAYOUTS.md "State looks from rule tables"). Your theme can add its own rules after the skin's,
without copying it: each entry of `Theme.Rules` adds rules to the sheet when the theme first builds it.

```csharp
var gold = new StyleColor(1f, 0.8f, 0.1f);
Theme th = Theme.Flat(Theme.KspStock());
th.Rules.Add(s => s.Rule(StyleParts.ListRow, StyleFlags.On).Text(gold));   // a selected list row's text in gold
th.Rules.Add(s => s.Rule("mymod-badge").Sprite(SpriteIds.Pill).Fill(gold)); // a part of your own (StyledPart.Add(go, "mymod-badge", img))
Theme.Set(th);
// later, on the live theme: the sheet is built again and every window restyles
th.AddRule(s => s.Rule(StyleParts.ListRow, StyleFlags.Hover).Tint(new StyleColor(1, 1, 1, 0.2f)));
```

- **Who wins.** The more specific rule, as in the skin: the deeper part, then the rule with more flags. Of two rules equally
  specific, yours wins over the skin's. A flagless rule of yours (`s.Rule(StyleParts.ListRow).Text(gold)`) changes the row at
  rest but not its hover, on, highlighted or disabled looks, which the skin's rules name a state for: a rule that should beat a
  state rule names the state.
- **On a live theme,** add a rule with `th.AddRule(...)`, not `th.Rules.Add(...)`: it drops the sheet and restyles the windows.
  Nothing else rebuilds the sheet. `th.RemoveRule(rule)` takes one out the same way. Both run on the main thread (they restyle at
  once). Keep the rule in a field if you'll remove it.
- **A rule that throws** is logged and dropped; the sheet is built with the others. A rule only adds rules to the sheet it is
  given: one that adds or removes the theme's rules is refused.
- **Copies.** `Theme.Compact(th)` shares `th`'s rules and sheet (a rule added to either restyles both); a skin made from `th`
  (`Theme.Flat(th)`…) starts with a copy of its rules. A window's own theme (`WindowBehaviour.ThemeOverride`) takes its own rules.
- **A host that builds its themes again** (a skin setting) puts its rules on each theme it builds, or they go with the old
  theme. MechJeb keeps its own in `KodeHost.Rules`: `KodeHost.AddRule(rule)` adds one to the live theme and to every theme
  `KodeHost.ThemeFor` builds after, so it survives a skin or Compact switch. Your copy does the same with its own list.
- **Two copies of KodeKit:** your theme and its rules are your copy's; they never reach MechJeb's windows, nor MechJeb's yours.
- Rules set state looks only (sprite, fill, tint, text colour, bold, hidden, opacity), never a size.

## 6. The agent bridge (optional)

`KodeKit.Agent.AgentServer` lets a test or an AI agent read and drive your windows over HTTP on 127.0.0.1 (LAYOUTS.md, "The agent
bridge"). It is off unless KSP is started with your `AgentArgument` and a port. To offer it, call
`KodeKit.Agent.AgentServer.StartFromLaunch()` once (in `Start`), `AgentServer.Pump()` every frame while `AgentServer.Running`,
and `AgentServer.HostGone()` when your host is destroyed. Without those calls it costs nothing.

```csharp
void Start()  { /* ... your windows ... */ KodeKit.Agent.AgentServer.StartFromLaunch(); }
void Update() { /* ... Sync() ... */ if (KodeKit.Agent.AgentServer.Running) KodeKit.Agent.AgentServer.Pump(); }
void OnDestroy() { KodeKit.Agent.AgentServer.HostGone(); /* ... */ }
```

Each copy has its own bridge: it lists and drives only the windows of its own copy, on its own port. Give each window a name
that doesn't change with the language, `window.ModuleName = "MyMod.Planner"`, so an agent can name it (`within`) whatever the
language; without one it names the window by its title or ref.

A separate assembly can add paths to it (`AgentServer.AddRoute`) and serve a web page from it (`AgentServer.ServeFiles`), a
browser UI for instance (LAYOUTS.md, "The agent bridge"). `AgentServer.Start(port, network)` and `StopSoon()` turn it on and off from
a window of yours.

### Your own widget on the bridge

The bridge finds a window's controls in its description (`window.Spec`): KodeKit's widgets need nothing more. A widget of your own
joins it as a node of a kind you name: record the node where you build the widget, and register the kind once with how the bridge
describes a node of it and acts on one. The hooks are plain delegates, so `act` may call your model or click your uGUI objects.

```csharp
AgentKinds.Register("mymod.dial", SpecNeeds.Model | SpecNeeds.Text,
    (node, into) => { var d = (DialModel)node.Model; into.Value = d.Level.ToString(CultureInfo.InvariantCulture); into.Actions = new[] { "set" }; },
    (node, action, args) => action == "set" && args.Length > 0 ? ((DialModel)node.Model).Set(args[0]) : "a dial takes set <level>");
// where the widget is built: its node, standing on its GameObject
window.Record(parent, dial.gameObject, "mymod.dial", model, text: "#MyMod_Dial");
```

- `into` comes reset: the node's kind, its text as label (and as id when it is a `'#key'`), its `ReadsValue` as value, no actions,
  enabled. Set only what differs. `act` returns null when done, else the refusal an agent is shown.

Or let the model say it itself: a model that implements `KodeKit.Headless.IAgentControl` (`Kind`, `Read`, `Run`, as KodeKit's own
models do) needs no hooks. Register the kind with its needs alone, and the bridge reads and acts through the model:

```csharp
public sealed class DialModel : IAgentControl
{
    public int Level;
    public string Kind(CommitTarget target) => "mymod.dial";
    public void Read(CommitTarget target, ControlInfo into)
    {
        into.Kind = "mymod.dial";
        into.Value = Level.ToString(CultureInfo.InvariantCulture);
        into.Range = "0..10";
        into.Actions = new[] { "set" };
    }
    public bool Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
    {
        refusal = null;
        if (action != "set") return false;   // not this model's: the bridge answers "no action"
        if (args.Length < 1 || !int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 0 || n > 10)
            refusal = "set takes 0 to 10";
        else Level = n;
        return true;
    }
}

AgentKinds.Register("mymod.dial", SpecNeeds.Text);   // the node's model is asked; SpecNeeds.Model is added
```

- `Read`'s `into` comes reset as above; `target` is null for a node (and the commit target when the model is one's, below). `Run`
  returns false for an action the model doesn't take, true with `refusal` null when done.
- A model of yours on a commit target joins the same way: `target.Model = dial;` and `ControlInfo.Of` and `ControlActions.Run`
  ask it, with that target. What it returns false for is answered as for any control (a bool's flip and set, else "no action").
- An act that needs the real widget (a click through uGUI, typing into its `TMP_InputField`) is `UiAgent.RegisterInput(kind, act)`;
  it runs first and returns false to leave the step to the model. A node kind's `act` hook (above) may click directly.
- The control is listed while its node is shown and its object active, with ref `w3.k<n>`, after KodeKit's controls; a node that
  carries a commit target is listed as that target instead. A hook that throws becomes the control's `error`.
- KodeKit's own kinds (`SpecKinds.IsBuiltIn`) can't be taken; registering a kind again replaces its hooks.
- MechJeb's web page draws a kind it has no component for as its value, read-only (an agent still acts on it through `/act`).

The game draws a node through the uGUI renderer, one function per kind (`SpecRenderers`). Register yours beside the agent hooks,
and `window.Draw` records the node, builds it and puts it on the bridge in one call:

```csharp
// once: how the game draws a dial, and how the bridge reads and turns it
SpecRenderers.Register("mymod.dial", SpecNeeds.Model | SpecNeeds.Text, (w, parent, node) => DialView.Build(KodeWindow.UI(parent), (DialModel)node.Model).gameObject);
AgentKinds.Register("mymod.dial", SpecNeeds.Model | SpecNeeds.Text, describe, act);   // as above
// in the view
IPart dial = window.Draw(row, "mymod.dial", model, text: "#MyMod_Dial");
window.Visible(dial, () => model.Enabled);
```

- For a window shown in a web page only (headless, no uGUI object), register a recorder beside the renderer:
  `SpecRecorders.Register("mymod.dial", SpecNeeds.Model | SpecNeeds.Text, node => { })` sets up the node `Draw` recorded (its
  model, target, syncs) with no Unity object. Without one, `Draw` of that kind throws there and the window is kept as a hidden
  uGUI window. `SpecRecorders.Unregister` and `Has` go with it.
- The renderer gets the node already recorded, with the model, text, style part (`part:`) and value (`value:`) `Draw` was given,
  and returns the GameObject that stands for it. Widgets it builds with KodeKit's factories inside that object are its parts, not
  nodes of the window. Draw the widget's children into the part `Draw` returns, after it.
- KodeKit's own kinds are drawn the same way, each by its factory (`SpecKinds.Drawn`): `label`, `header`, `paragraph` (text),
  `readout` (`value:`, sized from its text), `rule`, `row`, `panel`, `box`, `column`, `grid`, `flow`, `space`, `section`, `group`,
  `button`, `badge`, `status`, `pips`, `Switch`, `CheckBox`, `Field`, `Switch3`, `Segmented`, `SelectionGrid`, `ArrowSelector`,
  `Chip`, `ToggleGroup`, `Slider`, `Stepper`, `ComboBox`, `RangeSlider`, `InlineEdit`, `TimeField` and `ColorPicker`. The model is a `SpecArgs`, the factory's other arguments (`SpecRenderers` lists
  the fields each kind reads); a `ValueBinding.Of(get, set)` or an `Action` reads as one (its value, its click), the text is the
  label. `window.Draw(row, "Switch", ValueBinding.Of(() => on, v => on = v), "#MyMod_On")` builds what `window.Switch(row, …)`
  does. `columns` (a property grid's table), `bar` (an action bar's row), `meter` (a `GaugeModel`), `scroll`, `split` (a
  `SplitModel`), `Form` (a `FormModel`), `table` (a `TableModel`), and `list`, `canvas` and `MasterDetail` (`SpecArgs.Build` makes their view) are drawn too. A mod can't register one of these kinds; a kind with no renderer throws.
  The two kinds with no renderer (the window's root, a widget of its own) are in `SpecKinds.NotDrawn`, with the reason.
- In a headless window (one shown in a web page only, LAYOUTS.md "Headless windows"), `Draw` records the node and runs the
  kind's recorder instead (`SpecRecorders`). Of KodeKit's kinds, only these have one: `label`, `header`, `paragraph`, `rule`,
  `row`, `panel`, `box`, `readout`, `button`, `Switch`, `CheckBox` and `Field` (`SpecRecorders.Has(kind)` says which). `Draw` of
  any other kind throws `NotSupportedException` (`SpecRecorders.Unsupported`) there, and the host shows that window as a hidden
  uGUI window instead. In a view that should build headless, use the kind's factory (`window.Slider(part, …)`), which
  records its node in either kind of window, rather than `Draw`. A kind of your own needs a recorder too: see "Your own widget on the bridge".
- To draw one of KodeKit's kinds your way everywhere, replace its renderer: `SpecRenderers.Replace("Slider", render)`. From then
  on `Draw` and that kind's `IPart` factories (`window.Slider(part, …)`, in every view built with this copy of KodeKit: a
  replacement is your copy's, like your theme) draw its nodes with yours, from the node the kind's recorder made: its model, its
  commit target, its text and its style part, with what the factory was given besides in `SpecRenderers.ArgsOf(node)` (a
  `SpecArgs`: the value's get and set, a switch row's `Caption`, a tone). `SpecRenderers.Default(kind)` draws KodeKit's own from
  that same node (to wrap it), and
  `SpecRenderers.Restore(kind)` (or `Replace(kind, SpecRenderers.Default(kind))`) puts it back for the windows built after. While
  nothing is replaced a factory's node is drawn by KodeKit's own renderer.
  - Build the widget in `KodeWindow.UI(parent)` and return its object: `Draw` throws if the object is not inside that part.
  - While your replacement runs, that kind's `IPart` factories and `Draw` build KodeKit's own: a `row` replacement may call
    `KodeWindow.Row(part)` for the row it dresses, with no loop back into itself.
  - Returning KodeKit's own widget (what `Default` or the factory built): its node stands for it. Returning an object of your own
    around it (a slider in a row of yours): the node takes what KodeKit's node inside carries (its model, commit target, name,
    tooltip, value), and a container's content (a section's body, the row you wrapped) stays where the node's children are drawn.
    A name (`KodeWindow.NameButton`) or tooltip given your object before you return it is the node's.
  - Building no KodeKit widget of that kind: for a control kind, the node a factory gives you carries its model and commit
    target already (`node.Model`, `node.Target`): draw from them, and add the model's `Sync` to the window's updates
    (`window.AddSync`), which nothing else runs in a drawn window. A node `Draw` recorded has neither: set them yourself. A
    factory that hands out the model (`out SliderModel`) hands out the node's. For a container whose children go in an object inside the one you return (a
    frame around a content panel), give the node that object as its body: `SpecNode body = node.Add(SpecKinds.Panel);
    body.View = content.gameObject; node.Body = body;` — `KodeWindow.UI` of the part `Draw` returns is then `content`, and what is
    drawn into it is recorded inside the body.

### Driving it from Claude Code (MCP)

`KodeKit/Agent/mcp/server.py` is an MCP server (stdio, Python 3.7 or later, standard library only) that turns the bridge into
five tools: `ui_snapshot` (the open windows and their controls), `ui_query` (find a control by text), `ui_act` (flip, select,
type, press... in order), `ui_changes` (what changed since a sequence number, and who changed it) and `ui_undo`. Its defaults
are MechJeb's; for your copy, pass your own values:

| Option | Your value |
|---|---|
| `--port` | the port you start KSP with |
| `--token-file` | `<the folder of your DLL>/PluginData/agent-token` (`<KSP>/GameData/YourMod/Plugins/PluginData/agent-token` for a DLL in `Plugins/`): the bridge writes a new token there at each launch and deletes it when the game quits |
| `--token-variable` | your `AgentTokenVariable`, read first if it's set (set the same value for KSP and the server to skip the file) |
| `--name` | the server's name for the client, e.g. `yourmod-ui` |

1. Register it once (from your project's folder; `claude mcp add --scope project ...` shares it through `.mcp.json`):
   ```bash
   claude mcp add yourmod-ui -- python KodeKit/Agent/mcp/server.py --port 8650 \
       --token-file "<KSP>/GameData/YourMod/Plugins/PluginData/agent-token" --token-variable YOURMOD_UI_AGENT_TOKEN --name yourmod-ui
   ```
2. Start KSP with the bridge: `KSP_x64.exe -yourmod-ui-agent 8650` (your `AgentArgument`), or with `YOURMOD_UI_AGENT_PORT=8650`
   set. KSP's log shows `[YourMod] agent server on http://127.0.0.1:8650/ ..., token in <file>`.
3. Start Claude Code and ask it to look: it calls `ui_snapshot` first, then acts by ref (`w3.Switch#2`), by id (the same in
   every language) or by label, as in `ui_act` with `[{"within": "MyMod.Planner", "ref": "<a ref from the snapshot>",
   "action": "select", "args": ["Mun"]}]`. A failed step answers with `isError` and the game's message.

To drive MechJeb's windows in the same game, register a second server with MechJeb's values (`--port` of its
`-mechjeb-ui-agent`, the rest as the defaults). The bridge has no confirmation step: it is for tests and for a player who asked
an agent to drive the game, never for a release to start by itself. It listens on 127.0.0.1 only and refuses a request without
the token.

Without MCP, any HTTP client works: `GET /snapshot`, `/query?text=`, `/changes?since=`, `POST /act` and `/undo` with JSON, each
with the token in an `X-Agent-Token` header (LAYOUTS.md, "The agent bridge").

## 7. Beside MechJeb (what two copies share)

- **Separate:** each copy has its own types, theme, windows, keyboard stack, shortcuts, popups and toasts.
- **KSP's control locks:** each lock id holds its object's instance id, so neither copy lets go of the other's lock. While a
  field of either copy holds the keyboard, the other copy's shortcuts stay quiet.
- **uGUI's navigation:** turned off while a drop-down or dialog has the keyboard; the copies share the value to restore through
  a hidden record under the EventSystem (`KodeKit.NavigationOff`), so it comes back whichever copy closes last.
- **KodeUI's resources** load on first use, in each copy, with no KSPAddon. Their nodes (`KodeUI_Sprite`, `KodeUI_Image`)
  are read from all of GameData, so every copy loads every mod's nodes by name: start the names of yours with your mod's name.
  KodeUI reads no `KodeUI_Skin` node: an older copy's skin, or another mod's, changes nothing in yours.
- **Not shared:** one Escape closes the open menus of both mods' windows, and a player can bind the same key in both mods'
  shortcut lists.
- **Your copy can be older or newer than MechJeb's.** What two copies must agree on is above: keep your copy recent enough to
  have it (MechJeb2 with `KodeKitHost`, December 2026 or later).

## 8. Updating

Copy `KodeKit/` and `KodeUI/` again from a newer MechJeb2 commit, then rebuild: your `KodeKitHost` stays where it is. If the
newer KodeKit added a constant to `KodeKitHost`, the build tells you; MechJeb's `MechJeb2.UI/src/KodeKitHost.cs` shows its
value and what it does. Copy `Localization/KodeKit-*.cfg` again and put your prefix back.

Change KodeKit in MechJeb2, by a pull request to https://github.com/MuMech/MechJeb2, rather than in your copy: a fix or a widget
made there reaches every copy at its next update, and your copy stays a plain copy you can replace. Keep anything specific to
your mod in your own files, never in `KodeKit/`.

## 9. Supported surface and changes

KodeKit's classes are mostly `public`, because MechJeb's views are in another assembly. Public does not mean supported. This section
says what your mod may rely on, and lists every break. Anything not named here is internal.

### Supported

- **`KodeKitHost`**: the six constants of step 2. A new constant is a break and gets a line in "Changes".
- **`KodeWindow` and its parts**: the constructor, `HeadlessSpec(title)`, `Sync()`, `AddSync`, `RootPart`, and the factories'
  `IPart` overloads, which take an `IPart` parent and return an `IPart` (a node of the window's description, `WindowSpec`):
  - layout: `Panel`, `Row`, `Box`, `Section`, `LazyPanel`, `Group`, `FlowWrap`, `UniformGrid`, `Padded`, `Rule`, `MasterDetail`;
  - texts: `Label`, `BoundLabel`, `LiveLabel`, `Paragraph`, `Header`, `StatusBar`, `Badge`, `Pips`, `KbdChip`;
  - buttons: `Button`, `BoundButton`, `IconButton`, `RepeatButton`, `SplitButton`, `HeaderButton`, `ListRow`, `Chip`;
  - values: `Switch`, `SwitchRow`, `Toggle`, `CheckBox`, `Slider`, `Stepper`, `Segmented`, `ToggleGroup`, `SelectionGrid`, `SelectBox`,
    `ListBox`;
  - the factories that take an `IPart` parent and return nothing: `Space`, `FlexibleSpace`, `ArrowSelector`;
  - the factories that take an `IPart` parent and return a view of their own: `ScrollList` (`ScrollView`), `ActionBar`
    (`ActionBarRow`), `Properties` (`PropertyGrid`), `Form` (`FormView`), `Split` (`SplitView`), `Menubar` (`MenubarView`),
    `RangeSlider` (`RangeSliderView`), `Meter` (`MeterHandle`), `Breadcrumb` (`BreadcrumbView`), `Spinner` (`SpinnerView`), `Compass`
    (`CompassGrid`), `NodeCanvas` (`NodeCanvasView`), `LiveText` (`CharText`);
  - the overloads of these that return a headless model through an `out` parameter;
  - on a part: `Visible`, `EnableWhen`, `BindRole`, `ToneText`, `SetText`, `Wrap`, `WrapToWidth`, `PreferredWidth`, `Tooltip`,
    `NameButton`, and `PartOf`, `UI`, `ObjectOf`, `TextOf` to go between a part and its uGUI object;
  - `window.Draw(parent, kind, model, text)` for a widget kind of your own (step 6).
  The `UIObject` overloads left (`Row`, `Panel`, `Label`, `Button` and the others KodeKit's own popups and widgets are built with)
  are `[Obsolete]`: not for a view ("Changes", "the factories take and return parts").
- **Overlays and input**: `Dialogs.Confirm` and `Dialogs.Show`, `Toasts.Show`, `ComboBox`, `Shortcuts`, `KeyboardScope`.
- **`Theme`**: `Theme.Current`, `Theme.Set`, `Theme.Changed`, the preset factories (`KodeDefault`, `KspStock`, `Compact`, `Classic`,
  `Flat`, `Glass`, `ZTheme`), the public fields of a theme (font, sizes, colours, the `ElementStyle` of each element),
  `Theme.Metrics` (`Headless.ThemeMetrics`, the widgets' paddings and proportions), and your rules: `Theme.Rules`, `Theme.AddRule`
  and `Theme.RemoveRule` (rules that take a `Headless.StyleSheet`), with the names in `StyleParts` and the part names the models
  give their slots (a rename of one is a break).
- **The headless models** (`KodeKit.Headless`, one file per model, indexed in LAYOUTS.md): the public members that the model's section
  in LAYOUTS.md names, and the shared shape: `Value`, `ValueChanged` with a `ChangeSource` and a `ChangeReason`, `Enabled`, `Key`.
- **A widget of your own** (step 6): `IPart`, `SpecRenderers` (`Register`, `Replace`, `Restore`, `Default`), `SpecRecorders`
  (`Register`, `Unregister`, `Has`: its headless form), `SpecKinds` (`Drawn`,
  `NotDrawn`, `NotRouted`, `IsBuiltIn`), `SpecNeeds`, `SpecArgs`, `ValueBinding`, `AgentKinds.Register`, `IAgentControl` with the
  `ControlInfo` its `Read` fills, `ChangeSource` and `ChangeReason`, a commit target's (`CommitTarget`, `CommitTarget<T>`) `Model`,
  `Read` and `Write`, and a `SpecNode`'s `Kind`, `Model` and `Target` as `window.Spec` gives them. Step 6 names `ControlInfo.Of`
  and `ControlActions.Run` only to say how KodeKit asks your model; call neither.
- **The agent bridge**: the `version` every answer carries (`UiAgent.Version`, 2 today), the endpoints and their JSON as LAYOUTS.md
  describes them, `UiAgent.RegisterInput`, `AgentServer.StartFromLaunch`, `Pump`, `HostGone`, `Running`, `AddRoute` and `ServeFiles`,
  and `KodeWindow.ShownInPageOnly` for a host that shows a drawn window in a web page only.

### Internal, even when `public`

- The `Headless` helpers that KodeKit uses only for itself: `PartBinder`, `PartProps`, `PartDescription`, `CommitPath`,
  `ControlActions`, `AgentControl`, `SpecRegistry<T>`, `SpecRecorders` (all but `Register`, `Unregister` and `Has`), and the
  popup and scroll placement helpers.
- Everything in `Agent/` except the protocol above (`Json` and the internals of `UiAgent`).
- The helper classes behind a factory (`Init`, `Attach`, `OnPointer*`) and every `internal` member.

### Changes

Every later break adds a dated line at the top of this list: what changed, and what to do. Read it at each update (step 8).

- **2026-12-22: a look is written on the part's node.** Four breaks. The helpers that say how a part sits or looks (`NoStretch`, `NoGrow`, `Flexible`, `EqualShare`, `PreferredWidth`, `CellWidth`, `MinWidth`, `FixedSize`, `Spacing`, `AlignTop`, `AlignBottom`, `PackRight`, `AlignLeft`, `AlignRight`, `AlignCenter`, `Overflow`, `CatchPointer`, `StrikeWhen`, `OwnTextColor`, `ToneText`, `Wrap`, `WrapToWidth`, `Padded`, `WidthOfTexts`, `EllipsisTooltip`, `LeadingIcon`, `ObjectName`, `SetText`, `SetRawText`, `ClearText`, `Tooltip`, `TextTooltip`, `SwitchTooltip`, `Visible`, `VisibleText`, `EnableWhen`, `LockWhen`, `Interactable`, `InteractableAll`) no longer test the kind of window or reach the object: each writes a field of the part's `SpecNode`, and a drawn window's renderer puts that look on the part's object at once (`SpecLooks`, told through `WindowSpec.LookTouched`). The game looks the same. First break: `Tooltip(IPart, …)` and `SwitchTooltip` return the part, no longer the `TooltipTrigger` (null in a headless window before); to reach the trigger, read it from the object. Second break: `EnableWhen`, `LockWhen`, `Interactable` and `InteractableAll` now give the part's node its condition in a drawn window too (`SpecNode.GateWhen`), so the models of the part's controls that a recorder made (a button, a toggle, a slider, a choice, a stepper; not a drawn combo or a text field, which follow their object) refuse input while it is false, from the pointer as from the agent bridge; with `Interactable(row, enabled, control)` that is every control of the row, where only `control` was turned off before. Third break, for a view that draws gestures or pictures: a gesture is declared on the part's node and a picture is a canvas node, in both kinds of window, so nothing is wrapped in `KodeWindow.DrawnOnly`, which is removed. `ResizeGrip.On`, `Add` and `AddFor` return the grip's `ResizeModel` (never null), no longer the `ResizeGrip`: declare your field a `ResizeModel` and read `Dragging` on it. `LineGraph.On` and `Timeline.On` return the part and take a `drawn` function, given the graph or the strip once it is drawn: move what you did on the returned object into it. `PlotView.On(parent, texture, model)` takes a `PlotModel(clicked, zoomBox)` in place of the two callbacks and returns the part: show or hide that part, and read `model.UnderPointer`; on a `PlotView`, `HoveredPoint` is read-only and `SelectedPoint` is a property. `KodeWindow.Picture` returns the part, no longer the surface; a picture is a canvas, which owns its content, so a label or a button built inside its `draw` is not a part of the window. For a drag, a card or a menu on a list's rows use `KodeWindow.ReorderRows`, `TransferRows`, `CardsOnRows` and `ContextMenuOn` on its part: each puts a `NodeBehaviour` on the node (`SpecNode.Behave`, `Behaviours`: `ReorderDrag`, `TransferDrag`, `RowCards`, `ContextMenuOf`, `ResizeDrag`) that the renderer attaches, and `ListDrag.Of(drag)` is what draws a drag. `SelectionColumn.AllBox(window, IPart, …)` works in both kinds of window (a page isn't offered the box, as its rows have no check boxes), `VirtualList.EmptyLabel` returns null for a list with no rows drawn, and `IVirtualList` has a new event `RowBound`. New on `SpecNode`, for a renderer of your own: `TakesWidth`, `TakesHeight`, `KeepsWidth`, `Share`, `WidthLoose`, `WidthIn`, `SizeWidth`, `SizeHeight`, `Overflows`, `CatchesPointer`, `WrapKind`, `Struck`, `TextColor`, `FixedTone`, `TipSource`, `TipPlace`, `ShownWhen`, `GatedWhen`, `Gate`, `Padding`, `WidthTexts`, `EllipsisTip`, `LeadIcon`, `ObjectName`. `SpecNode.Grow` set on a drawn node no longer changes its object (it is what a page reads; `Flexible` changes the object), and a node's `Grows` is false while it is not stretched (`NoStretch`): on a headless page the flight recorder's X-axis bar no longer says `grow`, as in the game. A look a replaced renderer writes on its node while it builds is put on the object it returns. `TightColumn`, `StretchColumn`, `TightRow` and `FixedCell` are a `column` or a `row` node drawn by the kind's renderer with `SpecArgs.Shape`. In the bridge's layout of a drawn window, a text made to wrap with `Wrap` or `WrapToWidth` now says `wrap` whether or not it has more than one line. Containers and button handles are drawn from their nodes too, which matters to a renderer of your own only. The kinds `columns`, `bar`, `meter`, `scroll`, `split` and `Form` are in `SpecKinds.Drawn`, so `SpecRenderers.Replace` takes them; `Split`, `Form` and `ScrollList` on a part return the view of their object, so a renderer that replaces one must build a `SplitView`, a `Layout` or a `ScrollView` in it (the factory throws `NotSupportedException` otherwise, as it does in a headless window). A lazy panel and a section with a build callback go through the `panel` and `section` renderers, a title-bar button through the `button` one (`SpecArgs.Title`), and a `ScrollColumn` is a `column` node with `SpecArgs.Shape` `Scroll`. A replaced `panel` or `section` whose body is not a `Layout` can't be given to a build callback that takes one: use `LazyPanelPart` and `SectionPart`. `Tabs(IPart, …)` works in a headless window: its strip and its pages are nodes, a page shown while its tab is. A button's role, its name for the bridge and what runs at the end of a field's edit are written on the node (`SpecNode.SetRole`, `SetName`, `OnEditEnd`), and a scroll column goes to its top with `SpecNode.ScrollToTop`; `BoundButton` keeps `SpecNode.Text` at the text shown in a drawn window too. New on `SpecArgs`: `Height`, `FitWidth`, `Lazy`, `Title`, `Flips`, `DimText`, and the shapes `GridRow`, `EmptyCell`, `Scroll` and `CompassSlot`. The kinds `ComboBox`, `InlineEdit`, `TimeField`, `RangeSlider` and `ColorPicker` are in `SpecKinds.Drawn` too, so `SpecRenderers.Replace` takes them. A replaced `Field` renderer also gets a property grid's inline edit (its node's model is an `InlineEditModel`) and a `ColorField` (`SpecArgs.Picked` is set); `KodeWindow.Combo`'s `box`, `Field`'s input field and `RangeSlider`'s view are null when a replaced renderer builds none. In a headless window `RangeSlider(IPart, …)`, `Breadcrumb(IPart, …)`, `Menubar(IPart, …)` and `SplitButton(IPart, …)` record their node instead of throwing; the first three return a null view there, so use the model they hand out (`MenubarModel.AddMenu` adds a menu). `TargetOf(IPart)` and `ToggleTarget` return the commit target the part's own node holds: `ToggleTarget` no longer finds a switch inside a part that only contains it. `IsLastIn` counts the parts of a window, not objects added by hand, and `ToneTexts` and `Shower` write on the node in a drawn window too, so the bridge's layout says the tone and the hidden rows. New: `EditFields.InputOf(part)` (a field's input field, null in a headless window), `EditFields.InlineEdit(IPart, …)` and `EditFields.TimeField(window, IPart, …)`; `SpecNode.ShowByHand`, `SetToneOfTexts`, `SetTheme`, `TitleFrom`; `SpecRecorders.TimeField`, `RangeSlider`, `Custom`, `Breadcrumb`; on `SpecArgs`: `Entries`, `Dots`, `Enabled`, `GroupOf`, `Filter`, `Keys`, `ComboBox`, `FieldKind`, `Range`, `Parses`, `ReadOutColor`, `Normalise`, `Seconds`, `Calendar`, `TimeMode`, `AllowNone`, `Span`, `StepSize`, `MinGap`, `Picked`, and `Width` for a button. The kind `table` is in `SpecKinds.Drawn`: a table made with `TableGridPart` draws itself after each `TableModel.Sync` (new event `TableModel.Synced`), so its owner only syncs the model; a `TableGrid` you make yourself still needs its `Draw`. `TableGridPart(parent, model, rowCard)` takes what fills a row's hover card (`SpecArgs.RowCard`) and hands out no grid. The kind `list` is in `SpecKinds.Drawn` too (its view is made by `SpecArgs.Build`, which a `readout` node of a `ValueCell` has as well): a renderer that replaces it must have KodeKit's own draw the list (`SpecRenderers.Default`), or the list its factory hands out has no rows. `VirtualList.ListRows(window, part, …)` returns a list in a headless window too, where it was null: its count and its calls work, its `View` and `Content` (properties, no longer fields) are null, so a test for a headless list reads `list.View == null`. The kinds `canvas` and `MasterDetail` are in `SpecKinds.Drawn` too (their picture is made by `SpecArgs.Build`), so `SpecKinds.NotDrawn` holds only `window` and `custom`; `NodeCanvas(IPart, …)` returns null and `Timeline.On` doesn't run its `drawn` function when a replaced `canvas` renderer makes none, and a `LineGraph` and a 3D figure are always KodeKit's own (`SpecKinds.NotRouted`). In a headless window `NodeCanvas`, `MasterDetail`, `Spinner` and `KbdChip` on a part record their node instead of throwing (`NodeCanvas` and `Spinner` return null there), and `ResizeGrip.On`, `Add` and `AddFor` record the grip's node. `KbdChip(IPart, …)` is a `badge` drawn with `SpecArgs.KeyChips`, so a replaced `badge` renderer gets it. `ResizeGrip.Model` is a property, no longer a field. `OpenOf(section)` says whether the fold is open in a drawn window too, where it was false while the section itself was hidden. New: `LineGraph.On(window, IPart, width, height, drawn, …)`, `OrbitInput.On(IPart, model, draw, out figure)` (a 3D figure recorded as a canvas, in place of `Record` by hand), `SpecRecorders.Canvas` and `MasterList`. Fourth break: the `[Obsolete]` overloads that take a `UIObject` parent and that nothing in KodeKit calls are removed. They are, on `KodeWindow`: `Breadcrumb` (the one with `out` model), `ToggleGroup`, `SelectionGrid` (all three), `Slider` with a scale (both), `ListBox`, `ListRow` and `RepeatButton` with an `out` model, `LazyPanel`, `Section` (all three), `Box`, `ArrowSelector` (both), `Pips` (both), `Form`, `Switch3`, `SwitchRow`, `Group`, `Segmented` with an `out` model, `Stepper` (both), `Chip`, `Badge`, `StatusBar`, `Meter`, `ActionBar` with no window, `Compass`, `Properties`, `Tabs` (all three), `MasterDetail` (all three), `Menubar`, `SplitButton`, `RangeSlider` (both), `Split` (both) and `NodeCanvas` (both). What to do: call the overload of the same name on a part (`KodeWindow.PartOf(obj)` gives the part of an object a factory made). `Properties` has no form left for a parent outside a window (a popover's panel). New, for a view that took a part's object: `Dialogs.ConfirmOn(IPart, …)`, `Insets`, `ThemedWidth`, `WidestLabel`, `FloatAt` (with `FloatPlace`), `SideArrows`, `OnRightPress`, `ColumnsRow`, `ActionBarRow.Above`; `PropertyGrid.LastLabel`, `LastUnit`, `RowTooltip` and `NameField`; on a `LineGraph`, `PlotWidth`, `PlotHeight`, `FillsWidth`, `Backdrop`, `YLabelsShown` and `RightLabelsShown`; on a `Timeline`, `GapAfter`, `GapAfterShown` and `OnDestroyed`; `PropertyGrid.Dim` on a text field and a unit's part; `VirtualList.Node` and `EditedBy`; `KodeWindow.NameForLog` and `TitleFont`; `SpecNode.IndexBefore`; and for a window its host places on the screen, `PlacedByHost`, `PlaceAt`, `LaidOutSize`, `PixelsPerUnit` and `ScreenHeight`.

- **2026-12-22: every kind KodeKit draws is recorded first, then drawn from its node.** One break, for a replaced renderer only. An `IPart` factory of a drawn kind (`SpecKinds.Drawn`) now makes the kind's node with its recorder (`SpecRecorders`: the model, the commit target on the window's path) and has the kind's renderer draw that node, in a drawn window as in a headless one. A renderer you gave to `SpecRenderers.Replace` therefore gets a node whose `Model` is the control's model (a `ToggleModel`, a `ChoiceModel`…), no longer the `SpecArgs`: read what the factory was given with `SpecRenderers.ArgsOf(node)`, which works for both, and never with `node.Model as SpecArgs`. A switch row's or a check box's `node.Text` is what it is called (its name when it shows no text); the text it shows is `ArgsOf(node).Caption`. `Draw(part, kind, model: new SpecArgs { … })` is unchanged. The factories that had no headless form now have one: `Switch3`, `SelectionGrid`, `ArrowSelector`, `ToggleGroup`, `ListRow`, `HeaderButton`, `IconButton`, `RepeatButton` and `SelectBox` record their node in a headless window instead of throwing. The `UIObject` factories still build KodeKit's own and record their own node.

- **2026-12-23: widgets with one call for a drawn and a headless window.** Nothing breaks. `ValueCell` is the value of a "name … value" row (its width that grows and shrinks, its ellipsis, its wrap). `DetailList` is a list of numbered two-line rows written each frame, with a panel of controls under the selected one; headless, a column of rows and the panel under it (`Sync` says when the window must be built again). `OptionList` with `window.Options` is a row's options: a popover drawn, lines under the row headless. `SharedWidth` gives one width to the parts of a hand-made column. `KodeWindow.ScrollColumn` is a scroll list that holds parts (a column headless), with `ScrollToTop`. `window.ShortcutKeyPart`, `HeldKeySwitch`, `StateMark`, `LiveTitle`, `TitleFollows`, `OwnTheme`, `ResizableWidth` (with `ResizeGrip` and `WindowWidth`, now in KodeKit), `ContextMenuOn`, `Shower`, `VisibleBody`, `EllipsisTooltip`, `FixedSize`, `StretchColumn`, `NoGrow`, `EqualShare`, `AlignBottom` and `PackRight` are new helpers. `VirtualList.ListRows(window, part, …, out node)`, `TreeList<T>.On`, `Timeline.On`, `PlotView.On` and `ResizeGrip.On` take a part and return null in a headless window; `KodeWindow.DrawnOnly(parent, draw)` runs gestures and paint in a drawn window only (LAYOUTS.md, "One build for a drawn and a headless window").

- **2026-12-23: a view builds one way, with helpers on parts.** Nothing breaks. `KodeWindow.Looks.cs` adds helpers that take a part and do the right thing in a drawn and in a headless window (`SetRawText`, `CharsOf`, `LockWhen`, `NoStretch`, `Spacing`, `AlignTop`, `AlignLeft`, `StrikeWhen`, `Overflow`, `OwnTextColor`, `WidthOfTexts`, `CellWidth`, `MinWidth`, `TextWidth`, `InnerWidth`, `TightRow`, `TightColumn`, `FixedCell`, `EmptyCell`, `CompassOf`, `LeadingIcon`, `KeyedButton`, `ColorField`, `Picture`, `StepperTyped`), `Combo` takes `group`, `filter` and `keys`, and `SwitchTooltip` takes `around`. What to do: in your views, replace a test of `InHeadless` or `IsHeadlessWindow`, and an `ObjectOf(part).GetComponent<…>()`, by the helper (LAYOUTS, "One build for a drawn and a headless window"); where none fits, add one to your copy of KodeKit, not a test to the view.

- **2026-12-23: one layout for the agent bridge, from the nodes.** The bridge writes a drawn, a hidden and a headless window's `layout` the same way, from the window's description, and walks no object for it. What changes for a client: no `width` and `widths` (size a window and its controls by what they hold; a `w` in the layout is only a width a view gave a cell of a hand-made column); a switch or a check box drawn with its text is a row of the control and its text; the controls that are part of another one (a table's cells and headers, a list's rows) are listed in `parts` and no longer inside a `box`; `picture` is gone (a graph's axis labels are in `parts`). What changes in your code: `IOutlineSource` loses `Interior`, `Cells` and `WidthOf`, and `SpecOutline.Inside` is removed; `SpecNode.Width` holds a width a view gives (`PreferredWidth` stores it in a headless window). Give a widget made of parts a node for each part the page should place.

- **2026-12-22: a headless window keeps how its parts sit and look.** Nothing breaks. In a headless window, the node of a part holds what its factory and the look handles give (`SpecNode.Grow`, `Align`, `Wraps`, `Tone`, `Icon`, `InTitle`, `ShowsText`), and the bridge writes them in the window's `layout`, `looks` and `icons`; a width given (`PreferredWidth`, a field's) is not kept, the page sizes each part by what it holds (LAYOUTS.md, "Headless windows"). `UndoButtons()` adds its two title icons there, and `TitleButtonPart`, `TitleIconPart` and `AddTitleMenuItem(entry, icon)` add buttons marked for the title bar: a client that listed them first in the window finds them in the layout's `bar`. In your own `IOutlineSource`, `Look` can call `SpecOutline.WriteLook`. `SpecNode.AddsTo` places a list's add sources (`{"sources": ref}` in the layout), and `ToneText(part, tone, button: true)` tones a button's text in a drawn or a headless window.

- **2026-12-22: the layout says how each part sits.** A web page can draw a window as the game lays it out. The bridge's `layout` adds, read from the window's objects, a text's, a space's and a row's or column's `w`, a text's `align`, `wrap` and `tone`, a wrapping row's `wrap`, a grid's `cols`, `{"space": true}` and `{"picture": [...]}`; `looks` gives a read-out's or a button's `align` and `wrap` by ref; a control adds `tone`, `faded`, a table's `align` and `mark`, a meter's `shown` and `fraction`, a slider's `log` (protocol 2, additive; LAYOUTS.md, "A window's layout"). `SpecNode.Faded` and `Columns` are new. What breaks: an `IOutlineSource` of your own (the outline of a renderer other than KodeKit's) needs `Look` (write nothing) and `WidthOf` (return 0), and a text in a control's label or value keeps a "<" that opens no tag.

- **2026-12-21: clicks on a 3D figure, and a chip with a picture.** Nothing breaks. A click on the figure (no drag) raises `OrbitModel.Clicked` with its place as fractions of the figure's size, which the agent bridge's new `orbit` act `click <u> <v>` does too (protocol 2, additive); `OrbitInput.PointerOver` says whether the pointer is over the figure, and `Place(screen, out at)` gives a screen point as those fractions. `window.IconChip(IPart, sprite, "#key", get, set)` is a `Chip` that shows a sprite in place of its label, the text its name and its tooltip (in a headless window, the chip with its label).

- **2026-12-21: a 3D figure's camera, and a size in steps.** Nothing breaks. `OrbitModel` (Headless) is a camera orbiting a target (yaw, pitch, zoom, with their limits) and `OrbitInput.Add(figure, model)` its pointer: a left drag turns and tilts, the wheel zooms, a double-click goes home. Record the figure as a canvas (`window.Record(parent, figure, SpecKinds.Canvas, model)`) and the agent bridge lists it as an `orbit` control (ref `w3.o<n>`, value "yaw pitch zoom", acts `set`, `drag`, `wheel`, `key`, `reset`; protocol 2, additive). `ZoomStepsModel` (Headless) is a size chosen among steps, automatically or by hand ("+", the automatic size's toggle, "−").

- **2026-12-21: a stepper can have a range.** Nothing breaks: without one a stepper behaves as before. `window.Stepper(IPart, …).Range(range)` sets `StepperModel.Range`, a `NumberRange` in the model's unit (null by default), on a drawn and on a headless stepper: a typed number out of it is not written, and a nudge stops at its end (LAYOUTS.md, "A stepper with a range"). `NumberRange` gains `Check(text, out value)` and `TextOf(value)`. The bridge lists such a stepper's `range` and names the bound when it refuses a `set`.

- **2026-12-21: `PartOf` inside a table, a list or a canvas.** `KodeWindow.PartOf` of an object inside a widget that describes its own content (a `TableGrid`'s cell, a `VirtualList`'s row, a piece of a graph, a node canvas or a timeline) returns null; it returned that widget's part, so `Visible`, `Tooltip` or `SetText` on it acted on the whole widget. `Visible`, `Tooltip`, `SwitchTooltip` and `SetText` throw `ArgumentNullException` for a null part, and a Debug build logs a warning naming the object when `PartOf` gives none. What to do: reach such a piece through its widget's model, or keep the uGUI object and its `GameObject` overloads.

- **2026-12-21: headless `Draw`, the theme stamp, and small additions.** Nothing breaks. `SpecRecorders.Register`, `Unregister` and `Has` are supported (a mod's kind drawn headless, step 6), and step 6 lists the twelve KodeKit kinds `Draw` builds headless. The snapshot's and `/theme`'s `theme` number is now a stamp that also changes when the current theme's window tint is set in place (an opacity slider): a client that compared it with `Theme.Version` should only compare it with its last value. `DialogQueue.Dropped` is raised for a dialog that ended while it waited. `ActionReasonLine` (Headless) is an action's "can't run now" line, read twice a second, for a label and its visible condition alike; its `cantRun` gives the whole line for an action with no reason ("Can't run now."), which is not passed to `format`. `UndoStack.Release` and `Adopt` (with `UndoCarry`) move a window's undo entries to the same window built in another form, by control id: a host that builds a window headless for a web page and drawn for the game calls them across the switch. A served page's prefix alone (`/ui`) is redirected to `/ui/`.

- **2026-12-21: more of a view builds headless.** Nothing breaks. New part forms of the uGUI handles, so a view written with them builds both ways (LAYOUTS.md, "Headless windows"): `window.Combo(IPart, …, out ComboBox)`, `Pips(IPart, …)` headless (`SpecRecorders.Pips`), `PropertyGrid.RowPart()`, `NotePart`, `Dim(IPart, IPart, cond)`, `OnRelocalize` (use it for `Behaviour.AddRelocalize`, which a headless window doesn't have), `Interactable`, `InteractableAll`, `VisibleText`, `TargetOf`, `TitleButtonPart`, `SwitchTooltip`, `Named`, `ShownOf`, `OpenOf`, `IsLastIn`, `SectionPart(…, summary)`, and the look-only `AlignRight`, `ToneTexts`, `ObjectName`, `Flexible`, `Attention(IPart, …)`, `Badge(IPart, …)`. `UndoButtons()` in a headless window turns undo on and adds no title icons. Also `TitleIconPart`, `IconButtonPart`, `TableGridPart` (`SpecRecorders.Table`), `AlignCenter`, `PropertyGrid.InlineEdit` headless (`SpecRecorders.InlineEdit`), `ActionBar(IPart, …)` headless with `ActionBarRow.DangerPart`/`NormalPart`/`PrimaryPart` (a headless bar's `Danger`/`Normal`/`Primary` throw `NotSupportedException`), and `ShortcutKeyModel` with `SpecRecorders.ShortcutKey` (a shortcut's key set by key names: agent kind `key`, acts `set` and `clear`).

- **2026-12-21: `KodeKit/Headless/` builds at C# 8 like the rest.** Its C# 7.3 check (`Tools/HeadlessCSharp73`) and the `#if !CSHARP_7_3` lines around each file's `#nullable disable` are gone. A project that builds KodeKit below C# 8 no longer can (step 4 already asked for 8). Nothing else changes.
- **2026-12-21: tones are style parts.** A tone text, a status bar and a badge are painted by the skin (`tone-text`, `button-tone-text`, `status`, `status-edge`, `badge`), each tone a variant of its part (`StyleParts.Toned(part, tone)`: `status.good`…; `StyleParts.Variants` lists them), coloured from the theme's `Good`, `Warn`, `Bad`, `Dim` and `Caution` (now also in `SkinPalette`). A theme rule on one of these names restyles that tone (`Theme.AddRule`). A text you coloured by hand from `Theme.ToneColor` can take `KodeWindow.TonePart(text, tone)` instead, and a colour of its own (data) goes in the part's `OwnText`. Nothing to change otherwise.
- **2026-12-21: the agent bridge asks interfaces, not KodeKit's model types.** A model on a node of your own kind takes part as KodeKit's do: it implements `IAgentControl`, and `IAgentNode` for its text as shown (`ShownText`) and, when it heads a section it opens and closes, its state (`Open`: the outline nests the section's body under it). A field's model implements `IAgentField.RefusalOf` to say why it refuses a typed text. `ControlInfo.Busy` is new (a button's model sets it while pending). An arrow selector or a selection grid is a cycle or a grid by its `ChoiceModel.Listing` (`ChoiceListing.Cycle`, `Grid`), no longer by its target's widget name: a `ChoiceModel` of yours on such a target sets it. A commit target with no `IAgentControl` model is listed by its widget kind in lower case with no actions (it no longer gets cycle, grid, chip, items or colour by its widget name), and the bridge only flips or sets it when it holds a bool. `IndexChoice` is removed: give the target a `ChoiceModel` instead. In a headless window every node model is listed the same way, so a section or a meter now also takes its node's tooltip as its description, its name as its id and its `EnableWhen` condition, and one with no title is named by its tooltip or the label near it, as a button already was.

- **2026-12-21: a drop-down drawn as an arrow selector steps through its model.** Nothing breaks to build; a handler on `ComboBox.Picked` now also runs for an arrow step. `[<]` and `[>]` call
  `ComboModel.Step(-1 or 1, source)`, which wraps past either end and commits with reason `Step`; they now raise `ComboBox.Picked`
  too, as a pick from the list does. The arrows are not nodes of their own: while `ComboModel.Arrows` is set (the `ComboBox` sets
  it) the agent bridge lists `next` and `previous` on the combo, which step it the same way.

- **2026-12-21: this section lists the supported surface.** The "Supported" list above names the `IPart` factories, the theme's
  metrics and rules, the style part names, and the widget-of-your-own and bridge extension points; a change to any of them gets a
  line here.

- **2026-12-21: `UiAgent.ReadsSpec` is removed.** The agent bridge reads every window through its description only; the walk of the window's GameObjects it kept as an option is gone. It still reads from the objects what the description doesn't hold: a control's width, an icon button's icon, and what a node with no node inside it holds (a widget made of parts, what a canvas, a list or a table draws). A view that set `ReadsSpec = false` drops that line. `UiAgent.ActingOnHeadless` is now `ActingInPageOnly`: the window an act runs on when it is shown in a web page only, headless or drawn off the game's screen (`KodeWindow.InPageOnly`; a host sets `KodeWindow.ShownInPageOnly` for a drawn one), and a dialog it raises, with no owner or owned by it, is answered in the page only.

- **2026-12-21: KodeUI writes no look; set it through the theme.** KodeUI's elements come out with uGUI's and TextMeshPro's own defaults: no sprite, colour, transition, font size (TextMeshPro's is 36) or alignment chosen by KodeUI, and `Finish()` only returns the parent. Its skin system is gone: `Skin`, `Style`, `UIObject.style`, `skin`, `SetSkin`, `Style()`, the `Color`, `Sprite`, `Transition`, `StateColors` and `StateSprites` calls on `UIObject`, and the loading of `KodeUI_Skin` nodes. A `LayoutPanel`'s background starts off and `Background(sprite)` turns it on; a `UIButton`'s content has no padding, and its text (`Text`) is at its preferred size, with TextMeshPro's alignment. KodeKit's factories and theme (`Theme.ApplyText`, `ApplyImage`, `ApplySelectable`, `StyledPart`) set what MechJeb's windows show, so a view built through them looks as before. A view of yours that adds KodeUI elements itself (`Add<UIText>`, `Add<LayoutPanel>`, `Add<UIButton>`…) sets their look through the theme: `th.ApplyText(t.tmpText)` for a text, `th.Box.ApplyImage(panel.BackGround)` for a panel, in a `KodeWindow.Styled` closure.

- **2026-12-21: KodeUI's widgets that KodeKit replaces are removed.** `KodeUI/` is now MechJeb's own element and layout layer (step 1). If your views build one of these directly, use KodeKit's: `TreeView` → `TreeList` (`TreeCollection`); `UIDropdown` → `ComboBox` (`ComboModel`); `UISlider` → `KodeWindow.Slider` (`SliderModel`); `TabController` → `KodeWindow.Tabs` (`TabPanelModel`); `UIRepeatButton` → `RepeatTrigger` (`HoldRepeat`); `Window`, `Titlebar`, `Touchable`, `Draggable` and `UILayoutElement` → a `KodeWindow` (`KodeRootWindow`, with `WindowBehaviour` and `DragHandle` on `WindowFrameModel` and `ResizeModel`). MechJeb used none of them.

- **2026-12-21: every widget kind KodeKit draws goes through the uGUI renderer, and a mod can replace one.** Nothing breaks: the factories build what they built. `SpecRenderers` now draws 29 kinds (`SpecKinds.Drawn`), the containers, displays and choice and value widgets too; `window.Draw` draws each from a `SpecArgs` model (a `ValueBinding` or an `Action` still reads as one). `SpecRenderers.Replace(kind, render)` and `Restore(kind)` replace the renderer of one of them, for `Draw` and for that kind's `IPart` factories in the views built with your copy of KodeKit (step 6, "Your own widget on the bridge"); inside a replacement its kind's factories build KodeKit's own, a replacement that wraps KodeKit's widget in its own object hands its node KodeKit's model and target, and `Draw` throws when a renderer returns an object outside its part. `SpecKinds.NotDrawn` lists the kinds a factory draws alone, with the reason. `SpecRegistry<T>` is the per-kind registry both renderers use (`SpecRecorders.Kinds` lists the headless one's).

- **2026-12-21: each model declares its agent surface (`IAgentControl`).** Nothing breaks: the bridge lists and drives every control as before, protocol 2 unchanged. `ControlInfo.Of` and `ControlActions.Run` ask the model a target draws (`KodeKit.Headless.IAgentControl`: `Kind`, `Read`, `Run`) instead of a list of KodeKit's types, and `ControlInfo` gains `Range` and `Invalid`. A model of your own now joins the bridge with no edit to KodeKit: implement `IAgentControl` and put it on a commit target (`target.Model`), or register its node kind with `AgentKinds.Register(kind, needs)` and no hooks; an act that needs the real widget is `UiAgent.RegisterInput(kind, act)` (step 6, "Your own widget on the bridge").

- **2026-12-21: a window can be built headless, for a web page only.** Nothing breaks: a window built as before is what it was. `KodeWindow.HeadlessSpec(title)` makes a window with no uGUI object at all (`Root` null): the `IPart` factories record nodes with no view (`SpecRecorders`), its syncs run with `Sync()`, and the agent bridge lists and drives its controls through their models. A factory with no headless form throws `NotSupportedException` naming it; a view built through the `IPart` overloads only (`window.RootPart`, no `UIObject`, `GameObject` or `GetComponent`) builds both ways from the same code. Mark such a view `[KodeViewFor(typeof(X), Headless = true)]` (LAYOUTS.md, "Headless windows").

- **2026-12-21: widget sizes are metric tokens on the theme.** Nothing breaks: every widget has the size it had. The paddings and proportions that were literals in the factories (a button's, a pill's, a tab's and the tabs' gap, a drop-down's and its caret, a list row's, the switches' width) are `Theme.Metrics` (`Headless.ThemeMetrics`). Your own `Theme` (`new Theme()`, or a skin made from one) has `ThemeMetrics.Default`, the old values; `Theme.Compact` keeps them. To change one, set it on your theme before your windows are built: `th.Metrics.TabGap = 8;` (step 5, "Themes"; LAYOUTS.md, "Skins").

- **2026-12-21: the agent bridge reads labels, ids, values, layout and styles from the window's description.** A text your view writes raw into a TMP object (not through a factory, `SetText` or a `CharText`) no longer reaches the snapshot's read-outs and layout; a tooltip given with `Tooltips.Add` and a name given with `KodeWindow.NameButton` still do. A raw uGUI layout object your view builds that holds factory parts should be recorded (`KodeWindow.RecordIn(parent, go, SpecKinds.Row)`, or `Column`), or its contents are written as if they sat in its parent.

- **2026-12-21: a theme can restyle single parts.** Nothing breaks: an empty `Theme.Rules` gives the same looks as before. `Theme.Rules` adds your rules after the skin's (`Skins.Common`), and `Theme.AddRule` adds one to a live theme and restyles the windows; of two rules equally specific, yours wins (step 5, "Restyle one part").

- **2026-12-21: a widget kind of your own is drawn through the uGUI renderer.** Nothing breaks: the factories build what they built. `SpecRenderers.Register(kind, needs, render)` and `window.Draw(parent, kind, model, text)` record, build and (with `AgentKinds.Register`) put a widget of your own on the bridge in one call, where you recorded it by hand (`window.Record`) before; that still works (step 6, "Your own widget on the bridge").

- **2026-12-21: the agent bridge finds controls through the window's description.** A button, read-out or other control your view builds raw (not through a factory) inside a part that holds other parts is no longer listed: build it through a factory, or record it (`window.Record`). A widget of your own can join the bridge as a node kind (step 6, "Your own widget on the bridge").

- **2026-12-21: the factories take and return parts.**
  - **What changed.** Each `KodeWindow` factory that took a `UIObject parent` and returned a uGUI object (`Layout`, `UIText`, `UIButton`, `LayoutPanel`, `Toggle`, `Slider`…) has an overload that takes an `IPart` parent and returns an `IPart`. An `IPart` is a node of the window's description (`KodeKit.Headless.WindowSpec`), which both the game and the agent bridge's page read.
  - **The old overloads.** They stay for one release, marked `[Obsolete("use the IPart overload; see USING Changes")]`. They still work: your build only shows warning CS0618 where you call them. They will be removed in the release after.
  - **What to do.** Port your views as in the example below. Where your code still needs a uGUI object, take it from the part.
  - **How long it takes.** A view changes only its types and a few calls, and builds the same window.

| Old | New |
|---|---|
| `Layout row = KodeWindow.Row(window.Root);` | `IPart root = KodeWindow.PartOf(window.Root); IPart row = KodeWindow.Row(root);` |
| `UIText t = KodeWindow.Label(row, "…");` | `IPart t = KodeWindow.Label(row, "…");` |
| `UIButton b = KodeWindow.Button(row, "…", onClick);` | `IPart b = KodeWindow.Button(row, "…", onClick);` |
| `w.Visible(x.gameObject, () => …);` | `w.Visible(part, () => …);`, with three differences. A live or bound label's part is its fixed cell, which collapses when hidden: to keep the cell's space as before, hide `KodeWindow.TextOf(part).gameObject`. A `Section` or `Group` returned its body before, so hiding it left the header: the part hides both, `KodeWindow.UI(part).gameObject` hides the body alone. A toggle's part is its row (box and label) |
| `Tooltips.Add(x.gameObject, "…");` | `KodeWindow.Tooltip(part, "…");`. A toggle's part is its row: for a tooltip on the switch alone, as before, keep it on the `Toggle` (`KodeWindow.ObjectOf(part).GetComponentInChildren<Toggle>()`) |
| `w.ToneText(label, …)`, `w.Wrap(label)`, `KodeWindow.WrapToWidth(label)`, `KodeWindow.SetText(label, …)` | the same calls with the label's part |
| a helper of yours that takes a `UIObject` | pass `KodeWindow.UI(part)`: the uGUI object the part's children go in. Not for a `ScrollList`: its part's object is the scroll view, not its content (see below) |
| a uGUI object a factory gave you, used as a part | `KodeWindow.PartOf(obj)` (the nearest recorded part: for a `ScrollList`'s content, the scroll list itself, so keep that content on the old overloads; null for an object inside a `TableGrid`, a `VirtualList` or a canvas, whose model describes it) |
| `label.tmpText`, `button.gameObject` | `KodeWindow.TextOf(part)`, `KodeWindow.ObjectOf(part)`, read once when you build |
| a lazy builder `Action<Layout> b` (`Section`, `LazyPanel`) | unchanged; inside, `IPart p = KodeWindow.PartOf(b);` |

Porting a view, before:

```csharp
Layout box = KodeWindow.Panel(w.Root);
UIText status = w.BoundLabel(box, () => autopilot.Status, true);
UIButton stop = KodeWindow.Button(box, "Stop", autopilot.Stop);
w.Visible(stop.gameObject, () => autopilot.Running);
Tooltips.Add(stop.gameObject, "Stops the autopilot");
```

after:

```csharp
IPart box = KodeWindow.Panel(KodeWindow.PartOf(w.Root));
IPart status = w.BoundLabel(box, () => autopilot.Status, true);
IPart stop = KodeWindow.Button(box, "Stop", autopilot.Stop);
w.Visible(stop, () => autopilot.Running);
KodeWindow.Tooltip(stop, "Stops the autopilot");
```

Content that has no part keeps the old overloads until the next change: a popover's panel (it has no window to record in), a virtual list's rows, and the content of a `ScrollList`. Wrap those calls in `#pragma warning disable CS0618` / `restore`, with the reason, as MechJeb's own views do.
