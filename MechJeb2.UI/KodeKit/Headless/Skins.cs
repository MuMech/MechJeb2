#if !CSHARP_7_3
#nullable disable
#endif
using System.Collections.Generic;
using System.Linq;

namespace KodeKit.Headless
{
    /// <summary>
    /// The style parts KodeKit's widgets paint through a skin's <see cref="StyleSheet"/>. A '.' refines a part ("button.primary" takes
    /// "button"'s rules first); a '-' names a part of its own ("switch-knob" takes none of "switch"'s).
    /// </summary>
    public static class StyleParts
    {
        /// <summary>
        /// Every button: the rules each role refines (its state tints, its fade while disabled). A plain button (no role) paints only
        /// its fade from them (<c>StyledPart.Fade</c>), its look being the theme's.
        /// </summary>
        public const string Button = "button";

        /// <summary>The plain button (a role button whose role is Normal now, <c>BindRole</c>).</summary>
        public const string ButtonNormal = "button.normal";

        /// <summary>The main action (<c>ButtonRole.Primary</c>).</summary>
        public const string ButtonPrimary = "button.primary";

        /// <summary>A destructive action (<c>ButtonRole.Danger</c>).</summary>
        public const string ButtonDanger = "button.danger";

        /// <summary>A selected choice (<c>ButtonRole.Selected</c>: a state button whose mode is on).</summary>
        public const string ButtonSelected = "button.selected";

        /// <summary>
        /// A button that keeps the theme's look and whose fill turns green while On (IMGUI's <c>GUI.backgroundColor</c>): a selection
        /// grid's chosen cell, the current waypoint's row. Only its fill is painted (<c>StyledPart.PaintFill</c>).
        /// </summary>
        public const string ButtonChosen = "button.chosen";

        /// <summary>A switch's pill track (On: on), also <c>Switch3</c>'s (On: the right position).</summary>
        public const string Switch = "switch";

        /// <summary>A switch's knob (On as its track).</summary>
        public const string SwitchKnob = "switch-knob";

        /// <summary>A cell of a joined segmented bar (On: chosen).</summary>
        public const string Segment = "segmented";

        /// <summary>A tab of a segmented choice drawn as tabs (On: chosen).</summary>
        public const string Tab = "segmented-tab";

        /// <summary>A tab whose page asks for attention (its text in the warn tone; On: chosen).</summary>
        public const string TabAttention = "segmented-tab-attention";

        /// <summary>The chosen tab's underline (shown when On).</summary>
        public const string TabLine = "segmented-tab-line";

        /// <summary>A pill of a segmented choice drawn as pills (On: chosen).</summary>
        public const string Pill = "segmented-pill";

        /// <summary>A stepper's field, drawn on the stepper's background.</summary>
        public const string StepperField = "stepper-field";

        /// <summary>A stepper's − and + buttons.</summary>
        public const string StepperButton = "stepper-button";

        /// <summary>An on/off chip (On: on).</summary>
        public const string Chip = "chip";

        /// <summary>A chip's legend dot: its series colour (the part's own fill), dimmed while the chip is off.</summary>
        public const string ChipDot = "chip-dot";

        /// <summary>A borderless title-bar button.</summary>
        public const string TitleIcon = "title-icon";

        /// <summary>The title bar's close button (red under the pointer).</summary>
        public const string TitleClose = "title-icon.close";

        /// <summary>A title-bar button drawn as a small framed box around its text (a number): the frame always shown, brighter under the pointer.</summary>
        public const string TitleBox = "title-box";

        /// <summary>A row of a plain list (On: selected).</summary>
        public const string ListRow = "list-row";

        /// <summary>A flat clickable column header (a list row with dim text).</summary>
        public const string HeaderButton = "list-row.header";

        /// <summary>A tree's branch row: a list row whose text is in the theme's header colour, selected or not.</summary>
        public const string TreeBranch = "list-row.branch";

        /// <summary>The keyboard-focus frame of a field or a dialog's button (shown with Focus).</summary>
        public const string FocusFrame = "focus-frame";

        /// <summary>
        /// A drop-down's entry: its fill only (the skin's button draws its sprite and its pointer states), in the accent mix while
        /// Highlighted (the row the keys moved to).
        /// </summary>
        public const string ComboRow = "combo-row";

        /// <summary>A command palette's result (a list row): Highlighted as a selected row, dimmed with all it holds while Disabled.</summary>
        public const string PaletteRow = "list-row.palette";

        /// <summary>A palette result's bar on its left (shown while its row is Highlighted).</summary>
        public const string PaletteBar = "palette-bar";

        /// <summary>A range slider's thumb (Highlighted: the one the keys act on; the pointer's press while it is dragged).</summary>
        public const string RangeThumb = "range-thumb";

        /// <summary>A range slider's root (Disabled: dimmed with its thumbs and track).</summary>
        public const string RangeSlider = "range-slider";

        /// <summary>A drop-down button's caret (Invalid: its list failed to load, in the bad tone).</summary>
        public const string ComboCaret = "combo-caret";
        /// <summary>A plain slider's root: its handle painted as a range thumb (the pointer's states), the whole slider fading while Disabled.</summary>
        public const string Slider = "slider";

        /// <summary>A multi-select drop-down's chip in its button: a light pill with an x (Disabled with the drop-down).</summary>
        public const string ComboChip = "combo-chip";

        /// <summary>A multi-select drop-down row's check mark (shown while the row is On).</summary>
        public const string ComboCheck = "combo-check";

        /// <summary>A key's name as a small framed chip (a shortcut hint's key): a thin frame and dim text, the same in every state.</summary>
        public const string Kbd = "kbd";

        /// <summary>A hold-to-confirm button's fill under its label (shown while On: held), the accent at under half its strength.</summary>
        public const string HoldFill = "hold-fill";

        /// <summary>A busy meter's sliding segment (shown while Busy): the accent over the track.</summary>
        public const string BusyBar = "busy-bar";

        /// <summary>A spinner glyph beside a busy button or list state (shown while Busy), dim.</summary>
        public const string Spinner = "spinner";

        /// <summary>One pip's empty icon, the track a full pip lies on.</summary>
        public const string Pip = "pip";

        /// <summary>One pip's filled part (shown while On: full, or half its width for a half).</summary>
        public const string PipFill = "pip-fill";

        /// <summary>The frame of a colour swatch (a preset or a recent colour): the pointer's wash and a keyboard focus; the colour is its own.</summary>
        public const string Swatch = "swatch";
        /// <summary>A list's one status line (Loading, Failed, Empty, no match): the muted text; Invalid (the Failed state) gives it the bad tone.</summary>
        public const string ListStatus = "list-status";

        /// <summary>
        /// A menu entry, and a menu bar's trigger: a list row (its rules) that is dimmed while Disabled and shows the selected look
        /// while On (a checked entry) or Highlighted (a submenu's entry or a bar's trigger whose menu is open: the binder paints
        /// Expanded as Highlighted).
        /// </summary>
        public const string MenuEntry = "list-row.menu";

        /// <summary>A checked menu entry's bar at the left of its row (shown while the entry is On).</summary>
        public const string MenuBar = "menu-bar";
        /// <summary>A split's handle between two panels: a faint bar, stronger under the pointer, in the accent while it is dragged (Press).</summary>
        public const string SplitHandle = "split-handle";

        /// <summary>A tree row's check box (On: all its leaves checked, Highlighted: some: its Mixed).</summary>
        public const string TreeCheck = "tree-check";

        /// <summary>A check box's tick (shown while its box is On) and dash (shown while it is Highlighted, partly checked).</summary>
        public const string TreeCheckTick = "tree-check-tick", TreeCheckDash = "tree-check-dash";

        /// <summary>A breadcrumb's crumb: a link in the accent, the place now (On) in the text colour and bold.</summary>
        public const string Crumb = "crumb";

        /// <summary>
        /// A check box's box (its tick inside, not its label): only its fade while Disabled (<c>StyledPart.Fade</c>), its look and its
        /// pointer states being the theme's.
        /// </summary>
        public const string CheckBox = "check-box";

        /// <summary>
        /// A text field, its text inside: only its fade while Disabled (<c>StyledPart.Fade</c>), its look and its pointer states being
        /// the theme's.
        /// </summary>
        public const string Field = "field";

        /// <summary>
        /// A text field's text: the theme's field text, the bad tone while the field's text is refused (Invalid), painted from the field's
        /// part flags.
        /// </summary>
        public const string FieldText = "field-text";

        /// <summary>
        /// An inline edit's text: a field's text while it is edited (Focus; the bad tone while Invalid), the theme's text as a read-out
        /// (a read-out's own colour is the part's own text).
        /// </summary>
        public const string InlineText = "field-text.inline";

        /// <summary>A table's cell text: the theme's text, the accent on the row of now (Highlighted: the row's PartFlags.Current).</summary>
        public const string TableCell = "table-cell";

        /// <summary>A folding section's chevron: the header colour, pointing right while folded and down while open (Highlighted: the binder paints Expanded as it).</summary>
        public const string FoldHeader = "fold-header";

        /// <summary>A node canvas's background.</summary>
        public const string CanvasArea = "canvas-area";

        /// <summary>A canvas node (On: selected).</summary>
        public const string CanvasNode = "canvas-node";

        /// <summary>A canvas node's port (On: it starts the link being made).</summary>
        public const string CanvasPort = "canvas-port";

        /// <summary>A canvas link's line (On: selected).</summary>
        public const string CanvasLink = "canvas-link";

        /// <summary>
        /// A status bar's tinted background, in the accent; a tone's variant (<see cref="Toned"/>: "status.good"…) in that tone's colour.
        /// The variants stand for the tones because the flags hold no more states.
        /// </summary>
        public const string Status = "status";

        /// <summary>A status bar's edge on its left, in the accent or its tone's colour (<see cref="Toned"/>).</summary>
        public const string StatusEdge = "status-edge";

        /// <summary>A badge's pill and its text, in the accent or its tone's colour (<see cref="Toned"/>).</summary>
        public const string Badge = "badge";

        /// <summary>A text in a tone's colour (<see cref="Toned"/>), the plain text colour as Normal.</summary>
        public const string ToneText = "tone-text";

        /// <summary>A button's text in a tone's colour (<see cref="Toned"/>), the button's text colour as Normal (a waypoint row's label).</summary>
        public const string ButtonToneText = "button-tone-text";

        /// <summary>The parts whose variants stand for the tones (<see cref="Toned"/>).</summary>
        public static readonly string[] TonedParts = { Status, StatusEdge, Badge, ToneText, ButtonToneText };

        // the variants' names by part and tone, made once (a tone change allocates nothing)
        static readonly Dictionary<string, string[]> toned = new Dictionary<string, string[]>();

        /// <summary>
        /// <paramref name="part"/>'s variant for <paramref name="tone"/>: the part itself for Normal, else "part.good", "part.warn",
        /// "part.bad", "part.dim" or "part.caution", which takes the part's rules first and its tone's colour over them.
        /// </summary>
        public static string Toned(string part, StatusTone tone)
        {
            if (!toned.TryGetValue(part, out string[] names))
            {
                // by the tone's value (Normal 0 to Caution 5)
                names = new string[Tones.Length];
                foreach (StatusTone t in Tones) names[(int)t] = t == StatusTone.Normal ? part : part + "." + t.ToString().ToLowerInvariant();
                toned[part] = names;
            }
            int k = (int)tone;
            return k >= 0 && k < names.Length ? names[k] : part;
        }

        /// <summary>The tones a toned part has a variant for, Normal (the part itself) first.</summary>
        public static readonly StatusTone[] Tones = { StatusTone.Normal, StatusTone.Good, StatusTone.Warn, StatusTone.Bad, StatusTone.Dim, StatusTone.Caution };

        /// <summary>
        /// Every tone's variant of the toned parts but Normal's (the part itself, in <see cref="All"/>): "status.good"… A skin gives each
        /// its rules; a widget paints one by switching its part's name.
        /// </summary>
        public static readonly string[] Variants = TonedParts.SelectMany(p => Tones.Where(t => t != StatusTone.Normal).Select(t => Toned(p, t))).ToArray();

        /// <summary>Every part a KodeKit widget paints through a sheet.</summary>
        public static readonly string[] All =
        {
            Button, ButtonNormal, ButtonPrimary, ButtonDanger, ButtonSelected, Switch, SwitchKnob, Segment, Tab, TabAttention, TabLine, Pill, StepperField,
            StepperButton, Chip, TitleIcon, TitleClose, TitleBox, ListRow, HeaderButton, TreeBranch, FocusFrame, ComboRow, PaletteRow, PaletteBar,
            RangeThumb, RangeSlider, Slider, ComboChip, ComboCheck, Kbd, HoldFill, ListStatus, MenuEntry, MenuBar, BusyBar, Spinner, Pip, PipFill, Swatch, SplitHandle,
            TreeCheck, TreeCheckTick, TreeCheckDash, Crumb, CheckBox, Field, FieldText, FoldHeader, ComboCaret, CanvasArea, CanvasNode, CanvasPort,
            CanvasLink, ButtonChosen, ChipDot, InlineText, TableCell, Status, StatusEdge, Badge, ToneText, ButtonToneText
        };
    }

    /// <summary>The sprite ids a sheet names; KodeKit maps each to a sprite of the theme the sheet belongs to.</summary>
    public static class SpriteIds
    {
        /// <summary>A pill (a switch's track, a pill or chip that is on).</summary>
        public const string Pill = "pill";

        /// <summary>A pill's outline (a pill or chip that is off).</summary>
        public const string PillOutline = "pill-outline";

        /// <summary>A small rounded box (a title-bar button's hover).</summary>
        public const string Rounded = "rounded";

        /// <summary>A 2 px frame, rounded like a field (the focus frame).</summary>
        public const string Frame = "frame";

        /// <summary>The skin's button by role: its own sprite, or the plain button's (KodeKit's <c>Theme.Role</c>).</summary>
        public const string RoleNormal = "role.normal", RolePrimary = "role.primary", RoleDanger = "role.danger", RoleSelected = "role.selected";

        /// <summary>
        /// The skin's plain and danger buttons under the pointer and pressed: the role's own hover and press sprites, or its sprite at
        /// rest where it has none (KodeKit's <c>Styling</c>).
        /// </summary>
        public const string RoleNormalHover = "role.normal-hover", RoleNormalPress = "role.normal-press", RoleDangerHover = "role.danger-hover",
            RoleDangerPress = "role.danger-press";

        /// <summary>A chevron pointing down (an open section) and the same one pointing right (a folded one).</summary>
        public const string ChevronDown = "chevron-down", ChevronRight = "chevron-right";

        public static readonly string[] All =
        {
            Pill, PillOutline, Rounded, Frame, RoleNormal, RolePrimary, RoleDanger, RoleSelected, RoleNormalHover, RoleNormalPress, RoleDangerHover,
            RoleDangerPress, ChevronDown, ChevronRight
        };
    }

    /// <summary>
    /// The colours a skin's rules take from its theme: text, accent and the buttons by role (fill and text). KodeKit reads them from
    /// the live theme (<c>Styling.PaletteOf</c>); the static ones here are what MechJeb's skins give (<c>KodeHost.ThemeFor</c>), for
    /// the tests, and Spike 159 checks that they match the game's.
    /// </summary>
    [NotAWidget("data: the colours a skin's rules are built from")]
    public sealed class SkinPalette
    {
        public string Name;
        public StyleColor Text, Dim, Accent, AccentText;

        /// <summary>The colour of a tree's branch labels (the theme's header colour; the dim text for a skin's own palette).</summary>
        public StyleColor Header;

        /// <summary>The fill (its Image colour) and text of a button by role.</summary>
        public StyleColor NormalFill, NormalText, PrimaryFill, PrimaryText, DangerFill, DangerText, SelectedFill, SelectedText;

        /// <summary>A text field's text (the theme's field text; MechJeb's skins give the text colour).</summary>
        public StyleColor FieldText;

        /// <summary>The bad tone (the theme's: a refused field's text).</summary>
        public StyleColor Bad = Skins.BadText;

        /// <summary>The good, warning and caution tones (the theme's: Unity's green and yellow, KSP's orange).</summary>
        public StyleColor Good = new StyleColor(0f, 1f, 0f), Warn = new StyleColor(1f, 0.92156863f, 0.015686275f), Caution = new StyleColor(0.976f, 0.451f, 0.024f);

        /// <summary>A tone's colour; <paramref name="normal"/> for Normal (the text, a button's text or the accent).</summary>
        public StyleColor ToneColor(StatusTone tone, StyleColor normal) =>
            tone == StatusTone.Good ? Good : tone == StatusTone.Warn ? Warn : tone == StatusTone.Bad ? Bad : tone == StatusTone.Dim ? Dim
            : tone == StatusTone.Caution ? Caution : normal;

        public SkinPalette Copy(string name)
        {
            var p = (SkinPalette)MemberwiseClone();
            p.Name = name;
            return p;
        }

        /// <summary>The plain button's fill and text by role, for a skin whose roles are its plain button tinted (Classic).</summary>
        static SkinPalette Tinted(string name, StyleColor text, StyleColor dim, StyleColor accent, StyleColor accentText, StyleColor buttonText)
        {
            StyleColor white = StyleColor.White;
            return new SkinPalette
            {
                Name = name, Text = text, Dim = dim, Header = dim, Accent = accent, AccentText = accentText, FieldText = text,
                NormalFill = white, NormalText = buttonText,
                PrimaryFill = white *new StyleColor(0.62f, 0.8f, 1f), PrimaryText = buttonText,
                DangerFill = white * new StyleColor(1f, 0.6f, 0.55f), DangerText = buttonText,
                SelectedFill = white * new StyleColor(0.6f, 1f, 0.65f), SelectedText = buttonText
            };
        }

        /// <summary>The roles of a drawn skin: their own sprites carry the colour, so the fill is white.</summary>
        static SkinPalette Drawn(string name, StyleColor text, StyleColor dim, StyleColor accent, StyleColor accentText, StyleColor buttonText,
            StyleColor dangerText)
        {
            StyleColor white = StyleColor.White;
            return new SkinPalette
            {
                Name = name, Text = text, Dim = dim, Header = dim, Accent = accent, AccentText = accentText, FieldText = text,
                NormalFill = white, NormalText = buttonText,
                PrimaryFill = white,PrimaryText = accentText,
                DangerFill = white, DangerText = dangerText,
                SelectedFill = white, SelectedText = accentText
            };
        }

        // KSP's stock button text (UISkinManager.defaultSkin.button.normal.textColor, as the game reads it), which Classic's buttons keep
        static readonly StyleColor KspButtonText = new StyleColor(0.8295834f, 0.9583512f, 0.9925373f);

        /// <summary>Skin A: KSP's stock sprites, MechJeb's text, the plain button tinted by role.</summary>
        public static SkinPalette Classic() =>
            Tinted("Classic", StyleColor.Grey(0.9f), StyleColor.Grey(0.75f), new StyleColor(0.31f, 0.66f, 0.39f), StyleColor.White, KspButtonText);

        /// <summary>Skin B: solid dark panels, one green accent.</summary>
        public static SkinPalette Flat()
        {
            var text = new StyleColor(0.87f, 0.9f, 0.93f);
            return Drawn("Flat", text, new StyleColor(0.6f, 0.66f, 0.72f), new StyleColor(0.18f, 0.75f, 0.48f), new StyleColor(0.02f, 0.08f, 0.05f),
                text, new StyleColor(1f, 0.54f, 0.48f));
        }

        /// <summary>Skin C: translucent panels, cyan.</summary>
        public static SkinPalette Glass() =>
            Drawn("Glass", new StyleColor(0.86f, 0.96f, 0.99f), new StyleColor(0.55f, 0.72f, 0.79f), new StyleColor(0.333f, 0.816f, 0.949f),
                new StyleColor(0.012f, 0.082f, 0.11f), new StyleColor(0.8f, 0.95f, 0.98f), new StyleColor(1f, 0.76f, 0.72f));

        /// <summary>Skin D: ZTheme's greys and green.</summary>
        public static SkinPalette ZTheme()
        {
            StyleColor text = StyleColor.Rgb(0xDCDCE0);
            return Drawn("ZTheme", text, StyleColor.Rgb(0x9C9C9C), StyleColor.Rgb(0x4CAC50), StyleColor.Rgb(0x141418), text, new StyleColor(1f, 0.54f, 0.48f));
        }
    }

    /// <summary>
    /// MechJeb's skins as rule sets. Every skin has the same rules over its own palette, so a state looks alike in all of them (the
    /// accent where a choice is on, the same hover and press tints); a skin that needs another look adds rules after
    /// <see cref="Common"/>. Compact is a spacing, not a look: its sheet is its skin's (<see cref="Compact"/>).
    /// <list type="bullet">
    /// <item>The state tints follow uGUI's order, as <c>InstantTint</c> did: disabled over pressed over focused over hovered. A focused
    /// part (uGUI's selected: a button just clicked) shows its normal tint, not the hover one.</item>
    /// <item>A part whose tints change when it is on has its "on" tints in rules that need On, one flag more than the "off" ones, so they
    /// win in every state.</item>
    /// </list>
    /// </summary>
    public static class Skins
    {
        /// <summary>The skins' names, as MechJeb's setting lists them.</summary>
        public static readonly string[] Names = { "Classic", "Flat", "Glass", "ZTheme" };

        /// <summary>The palette MechJeb's skin <paramref name="name"/> gives (null: no such skin).</summary>
        public static SkinPalette PaletteFor(string name)
        {
            switch (name)
            {
                case "Classic": return SkinPalette.Classic();
                case "Flat": return SkinPalette.Flat();
                case "Glass": return SkinPalette.Glass();
                case "ZTheme": return SkinPalette.ZTheme();
                default: return null;
            }
        }

        /// <summary>The sheet of MechJeb's skin <paramref name="name"/> with its own palette.</summary>
        public static StyleSheet For(string name) => Build(PaletteFor(name) ?? SkinPalette.Classic().Copy(name));

        /// <summary>The sheet of a skin at MechJeb's COMPACT spacing: its rules, named after it.</summary>
        public static StyleSheet Compact(string name) => Build((PaletteFor(name) ?? SkinPalette.Classic()).Copy("Compact (" + name + ")"));

        /// <summary>A skin's sheet over <paramref name="p"/>.</summary>
        public static StyleSheet Build(SkinPalette p)
        {
            var s = new StyleSheet(p.Name);
            Common(s, p);
            return s;
        }

        // the tints of uGUI's transitions that KodeKit used: a grey at rest so hover can brighten to white, a white wash over a clear cell
        static readonly StyleColor Dimmed = StyleColor.Grey(0.8f), Pressed = StyleColor.Grey(0.7f), Grey92 = StyleColor.Grey(0.92f),
            Grey80 = StyleColor.Grey(0.8f), Grey78 = StyleColor.Grey(0.78f), Grey85 = StyleColor.Grey(0.85f),
            HoverWash = new StyleColor(1, 1, 1, 0.1f), PressWash = new StyleColor(1, 1, 1, 0.18f),
            // the wash of the cell the keys highlight, as light as a press, and its hover and press a step above
            HighlightHoverWash = new StyleColor(1, 1, 1, 0.26f), HighlightPressWash = new StyleColor(1, 1, 1, 0.34f),
            RowHover = new StyleColor(1, 1, 1, 0.12f), RowPress = new StyleColor(1, 1, 1, 0.2f),
            CloseRed = new StyleColor(0.85f, 0.25f, 0.2f, 0.85f), RowSelected = new StyleColor(0.95f, 0.82f, 0.35f),
            // IMGUI's GUI.backgroundColor green of a chosen button
            ChosenFill = new StyleColor(0.5f, 1f, 0.5f);

        /// <summary>The alpha of a chip's legend dot while the chip is off.</summary>
        public const float LegendOffAlpha = 0.35f;

        /// <summary>How far a drop-down's highlighted entry's fill moves toward the accent.</summary>
        public const float ComboHighlightMix = 0.6f;

        /// <summary>How far the fill of a drop-down's entry that is the value now moves toward the accent.</summary>
        public const float ComboOnMix = 0.3f;

        /// <summary>How far the fill of the highlighted entry that is the value now moves toward the accent.</summary>
        public const float ComboOnHighlightMix = 0.85f;

        /// <summary>The opacity of what can't be used now: a disabled button, a menu entry, a palette's unavailable command.</summary>
        public const float UnavailableAlpha = 0.45f;

        /// <summary>The text of an invalid status line: the bad tone of KodeKit's theme.</summary>
        public static readonly StyleColor BadText = new StyleColor(1f, 0.35f, 0.35f);

        /// <summary>The text of a part that asks for attention (a tab): the warn tone of KodeKit's theme.</summary>
        public static readonly StyleColor WarnText = new StyleColor(1f, 0.92f, 0.016f);

        /// <summary>
        /// The opacity of the dim colour on a switch's track that is off: at rest, under the pointer, pressed (under the pressed tint, so
        /// darker than the hover and lighter than the rest).
        /// </summary>
        public const float SwitchOffRest = 0.35f, SwitchOffHover = 0.5f, SwitchOffPress = 0.6f;

        /// <summary>The opacity of a disabled range slider.</summary>
        public const float DisabledSliderAlpha = 0.5f;

        /// <summary>
        /// The disabled tint of a part whose tint at rest is <paramref name="normal"/>: uGUI's grey (200, 200, 200, 128), as see-through
        /// as <paramref name="normal"/>, so a cell clear at rest stays clear when disabled.
        /// </summary>
        public static StyleColor DisabledTint(StyleColor normal)
        {
            StyleColor d = StyleColor.FromBytes(200, 200, 200, 128);
            return d.WithAlpha(d.A * normal.A);
        }

        /// <summary>The state tints of <paramref name="part"/> when the flags of <paramref name="need"/> are set (None: every state).</summary>
        public static void Tints(StyleSheet s, string part, StyleFlags need, StyleColor normal, StyleColor hover, StyleColor press) =>
            Tints(s, part, need, normal, hover, press, DisabledTint(normal));

        /// <summary>
        /// The state tints of a part that fades while disabled (<see cref="Fades"/>): as <see cref="Tints(StyleSheet, string, StyleFlags, StyleColor, StyleColor, StyleColor)"/>,
        /// but disabled it keeps its tint at rest, so only the fade dims it (as a role button's cell does).
        /// </summary>
        public static void FadedTints(StyleSheet s, string part, StyleFlags need, StyleColor normal, StyleColor hover, StyleColor press) =>
            Tints(s, part, need, normal, hover, press, normal);

        static void Tints(StyleSheet s, string part, StyleFlags need, StyleColor normal, StyleColor hover, StyleColor press, StyleColor disabled)
        {
            s.Rule(part, need).Tint(normal);
            s.Rule(part, need | StyleFlags.Hover).Tint(hover);
            s.Rule(part, need | StyleFlags.Focus).Tint(normal);
            s.Rule(part, need | StyleFlags.Press).Tint(press);
            s.Rule(part, need | StyleFlags.Disabled).Tint(disabled);
        }

        /// <summary>The opacity of <paramref name="part"/>: opaque at rest, <see cref="UnavailableAlpha"/> while disabled (the rest rule ends the fade with the state).</summary>
        public static void Fades(StyleSheet s, string part)
        {
            s.Rule(part).Alpha(1);
            s.Rule(part, StyleFlags.Disabled).Alpha(UnavailableAlpha);
        }

        /// <summary>The rules every skin has.</summary>
        public static void Common(StyleSheet s, SkinPalette p)
        {
            StyleColor white = StyleColor.White, clear = StyleColor.Clear;

            // buttons with a role: the skin's sprite by role, its fill and text (icons too); one set of tints for every role
            Tints(s, StyleParts.Button, StyleFlags.None, white, Grey92, Grey78);
            // a button whose menu or panel is open (a split button's arrow, a popover's trigger; the binder paints Expanded as Highlighted)
            // stays in the pressed tint
            s.Rule(StyleParts.Button, StyleFlags.Highlighted).Tint(Grey78);
            s.Rule(StyleParts.ButtonNormal).Sprite(SpriteIds.RoleNormal).Fill(p.NormalFill).Text(p.NormalText);
            s.Rule(StyleParts.ButtonPrimary).Sprite(SpriteIds.RolePrimary).Fill(p.PrimaryFill).Text(p.PrimaryText);
            s.Rule(StyleParts.ButtonDanger).Sprite(SpriteIds.RoleDanger).Fill(p.DangerFill).Text(p.DangerText);
            s.Rule(StyleParts.ButtonSelected).Sprite(SpriteIds.RoleSelected).Fill(p.SelectedFill).Text(p.SelectedText);
            // the plain and danger roles under the pointer and pressed: the skin's own sprites for them (a tint barely shows on a dark
            // fill), in uGUI's order: none while disabled, none for a focused part the pointer is over
            s.Rule(StyleParts.ButtonNormal, StyleFlags.Hover, StyleFlags.Press | StyleFlags.Focus | StyleFlags.Disabled).Sprite(SpriteIds.RoleNormalHover);
            s.Rule(StyleParts.ButtonNormal, StyleFlags.Press, StyleFlags.Disabled).Sprite(SpriteIds.RoleNormalPress);
            s.Rule(StyleParts.ButtonDanger, StyleFlags.Hover, StyleFlags.Press | StyleFlags.Focus | StyleFlags.Disabled).Sprite(SpriteIds.RoleDangerHover);
            s.Rule(StyleParts.ButtonDanger, StyleFlags.Press, StyleFlags.Disabled).Sprite(SpriteIds.RoleDangerPress);
            // a disabled button fades whole, its label and icon with its cell, as a menu entry does: the disabled tint alone greys only
            // the cell, which on a dark window reads as enabled. The fade (a CanvasGroup) keeps a toned label's colour. A role's cell keeps
            // its look at rest under it (the white tint replaces the disabled one), so the two don't compound; a plain button keeps
            // the theme's own disabled look under the fade
            s.Rule(StyleParts.Button).Alpha(1);
            s.Rule(StyleParts.Button, StyleFlags.Disabled).Tint(white).Alpha(UnavailableAlpha);

            // switch: a pill track, dim when off, the accent when on; its knob white when on
            s.Rule(StyleParts.Switch).Sprite(SpriteIds.Pill).Fill(p.Dim.WithAlpha(SwitchOffRest));
            s.Rule(StyleParts.Switch, StyleFlags.On).Fill(p.Accent);
            Tints(s, StyleParts.Switch, StyleFlags.None, Dimmed, white, Pressed);
            // the track that is off is faint: the pointer makes it stronger, as the tints alone can't (in their order)
            s.Rule(StyleParts.Switch, StyleFlags.Hover, StyleFlags.On | StyleFlags.Press | StyleFlags.Focus | StyleFlags.Disabled).Fill(p.Dim.WithAlpha(SwitchOffHover));
            s.Rule(StyleParts.Switch, StyleFlags.Press, StyleFlags.On | StyleFlags.Disabled).Fill(p.Dim.WithAlpha(SwitchOffPress));
            s.Rule(StyleParts.SwitchKnob).Fill(p.Text.WithAlpha(0.9f));
            s.Rule(StyleParts.SwitchKnob, StyleFlags.On).Fill(white);

            // a check box and a text field keep the theme's look and pointer states; they fade whole while disabled, as a plain button
            Fades(s, StyleParts.CheckBox);
            Fades(s, StyleParts.Field);
            // a field's text: the theme's field text, the bad tone while its text is refused
            s.Rule(StyleParts.FieldText).Text(p.FieldText);
            s.Rule(StyleParts.FieldText, StyleFlags.Invalid).Text(p.Bad);
            // a folding section's chevron: the header colour, pointing down while the section is open
            s.Rule(StyleParts.FoldHeader).Sprite(SpriteIds.ChevronRight).Fill(p.Header);
            s.Rule(StyleParts.FoldHeader, StyleFlags.Highlighted).Sprite(SpriteIds.ChevronDown);

            // a joined segmented bar: clear cells with a white wash under the pointer; the chosen one in the selected role's look
            s.Rule(StyleParts.Segment).Sprite(null).Fill(white).Text(p.Text);
            Tints(s, StyleParts.Segment, StyleFlags.None, clear, HoverWash, PressWash);
            s.Rule(StyleParts.Segment, StyleFlags.On).Sprite(SpriteIds.RoleSelected).Fill(p.SelectedFill).Text(p.SelectedText);
            FadedTints(s, StyleParts.Segment, StyleFlags.On, white, Grey92, Grey80);
            // the cell the keys highlight: a stronger wash, the chosen one's fill a step darker
            FadedTints(s, StyleParts.Segment, StyleFlags.Highlighted, PressWash, HighlightHoverWash, HighlightPressWash);
            FadedTints(s, StyleParts.Segment, StyleFlags.On | StyleFlags.Highlighted, Grey85, Grey92, Grey80);
            Fades(s, StyleParts.Segment);

            // tabs: no cell at all, the chosen one's text bold and bright over an accent underline
            s.Rule(StyleParts.Tab).Sprite(null).Fill(white).Text(p.Dim).Bold(false);
            s.Rule(StyleParts.Tab, StyleFlags.On).Text(p.Text).Bold(true);
            Tints(s, StyleParts.Tab, StyleFlags.None, clear, clear, clear);
            // a tab whose page asks for attention: the same, its text in the warn tone
            s.Rule(StyleParts.TabAttention).Sprite(null).Fill(white).Text(WarnText).Bold(false);
            s.Rule(StyleParts.TabAttention, StyleFlags.On).Bold(true);
            Tints(s, StyleParts.TabAttention, StyleFlags.None, clear, clear, clear);
            s.Rule(StyleParts.TabLine).Fill(p.Accent).Hidden(true);
            s.Rule(StyleParts.TabLine, StyleFlags.On).Hidden(false);
            Fades(s, StyleParts.Tab);
            Fades(s, StyleParts.TabAttention);

            // pills: an outline when off, the accent when chosen
            s.Rule(StyleParts.Pill).Sprite(SpriteIds.PillOutline).Fill(p.Dim.WithAlpha(0.8f)).Text(p.Text);
            FadedTints(s, StyleParts.Pill, StyleFlags.None, Dimmed, white, white);
            s.Rule(StyleParts.Pill, StyleFlags.On).Sprite(SpriteIds.Pill).Fill(p.Accent).Text(p.AccentText);
            FadedTints(s, StyleParts.Pill, StyleFlags.On, white, Grey92, Grey80);
            FadedTints(s, StyleParts.Pill, StyleFlags.Highlighted, Grey92, white, white);
            FadedTints(s, StyleParts.Pill, StyleFlags.On | StyleFlags.Highlighted, Grey85, Grey92, Grey80);
            Fades(s, StyleParts.Pill);

            // a stepper: its field and buttons drawn on its background, washed under the pointer
            s.Rule(StyleParts.StepperField).Sprite(null).Fill(white);
            Tints(s, StyleParts.StepperField, StyleFlags.None, clear, HoverWash, clear);
            s.Rule(StyleParts.StepperButton).Sprite(null).Fill(white).Text(p.Text).Bold(true);
            Tints(s, StyleParts.StepperButton, StyleFlags.None, clear, HoverWash, PressWash);
            Fades(s, StyleParts.StepperField);
            Fades(s, StyleParts.StepperButton);

            // chips: an outline and dim text when off, a light pill when on; the one the keys highlight brighter: its outline and text
            // in the text colour when off, a denser pill when on
            s.Rule(StyleParts.Chip).Sprite(SpriteIds.PillOutline).Fill(p.Dim.WithAlpha(0.55f)).Text(p.Dim);
            s.Rule(StyleParts.Chip, StyleFlags.On).Sprite(SpriteIds.Pill).Fill(p.Text.WithAlpha(0.2f)).Text(p.Text);
            s.Rule(StyleParts.Chip, StyleFlags.Highlighted).Fill(p.Text.WithAlpha(0.8f)).Text(p.Text);
            s.Rule(StyleParts.Chip, StyleFlags.On | StyleFlags.Highlighted).Fill(p.Text.WithAlpha(0.35f));
            FadedTints(s, StyleParts.Chip, StyleFlags.None, Dimmed, white, white);
            FadedTints(s, StyleParts.Chip, StyleFlags.Highlighted, Grey92, white, white);
            Fades(s, StyleParts.Chip);

            // title-bar buttons: nothing at rest, a light box under the pointer; the close button's is red
            StyleColor iconHover = p.Text.WithAlpha(0.15f);
            s.Rule(StyleParts.TitleIcon).Sprite(SpriteIds.Rounded).Fill(white).Text(p.Text.WithAlpha(0.85f)).Bold(true);
            Tints(s, StyleParts.TitleIcon, StyleFlags.None, clear, iconHover, iconHover);
            Tints(s, StyleParts.TitleClose, StyleFlags.None, clear, CloseRed, CloseRed);
            Fades(s, StyleParts.TitleIcon);
            // a framed title-bar button: a thin frame and the title icons' text, the frame dimmed at rest, full under the pointer
            s.Rule(StyleParts.TitleBox).Sprite(SpriteIds.Frame).Fill(p.Text.WithAlpha(0.6f)).Text(p.Text.WithAlpha(0.85f)).Bold(true);
            Tints(s, StyleParts.TitleBox, StyleFlags.None, Dimmed, white, Pressed);
            Fades(s, StyleParts.TitleBox);

            // list rows: a wash under the pointer, the selected row's text in its bar's colour, dimmed while they can't be picked (selected
            // or not); column headers dim
            s.Rule(StyleParts.ListRow).Sprite(null).Fill(white).Text(p.Text).Alpha(1);
            s.Rule(StyleParts.ListRow, StyleFlags.On).Text(RowSelected);
            s.Rule(StyleParts.ListRow, StyleFlags.Disabled).Alpha(UnavailableAlpha);
            Tints(s, StyleParts.ListRow, StyleFlags.None, clear, RowHover, RowPress);
            s.Rule(StyleParts.HeaderButton).Text(p.Dim);
            s.Rule(StyleParts.HeaderButton, StyleFlags.On).Text(RowSelected);
            s.Rule(StyleParts.TreeBranch).Text(p.Header);

            // a menu entry is a list row (dimmed while it can't be picked), and an entry or a bar's trigger whose menu is open keeps the
            // pointer's wash and the selected text (Highlighted: the binder paints Expanded as it)
            s.Rule(StyleParts.MenuEntry, StyleFlags.Highlighted).Text(RowSelected).Tint(RowHover);
            s.Rule(StyleParts.MenuBar).Fill(RowSelected).Hidden(true);
            s.Rule(StyleParts.MenuBar, StyleFlags.On).Hidden(false);

            // the keyboard focus: one frame in the accent, for fields and dialog buttons alike
            s.Rule(StyleParts.FocusFrame).Sprite(SpriteIds.Frame).Fill(p.Accent).Hidden(true);
            s.Rule(StyleParts.FocusFrame, StyleFlags.Focus).Hidden(false);

            // a drop-down's entry: the button's fill, mixed toward the accent: a little on the entry that is the value now, more on the row
            // the keys highlight, most on both. The entry that is the value now has the selected row's text, and the highlighted one the
            // button's hover sprite, as the pointer's
            s.Rule(StyleParts.ComboRow).Sprite(SpriteIds.RoleNormal).Fill(p.NormalFill).Text(p.NormalText);
            s.Rule(StyleParts.ComboRow, StyleFlags.On).Fill(p.NormalFill * StyleColor.Lerp(white, p.Accent, ComboOnMix)).Text(RowSelected);
            s.Rule(StyleParts.ComboRow, StyleFlags.Highlighted).Sprite(SpriteIds.RoleNormalHover)
                .Fill(p.NormalFill * StyleColor.Lerp(white, p.Accent, ComboHighlightMix));
            s.Rule(StyleParts.ComboRow, StyleFlags.On | StyleFlags.Highlighted).Fill(p.NormalFill * StyleColor.Lerp(white, p.Accent, ComboOnHighlightMix));

            // a drop-down's caret: the text colour, the bad tone while its list failed to load (Invalid)
            s.Rule(StyleParts.ComboCaret).Fill(p.Text);
            s.Rule(StyleParts.ComboCaret, StyleFlags.Invalid).Fill(BadText);

            // a multi-select drop-down: a chip is a light pill; a row's check mark shows while it is on
            s.Rule(StyleParts.ComboChip).Sprite(SpriteIds.Pill).Fill(p.Text.WithAlpha(0.2f)).Text(p.Text);
            FadedTints(s, StyleParts.ComboChip, StyleFlags.None, white, Grey92, Grey80);
            Fades(s, StyleParts.ComboChip);
            s.Rule(StyleParts.ComboCheck).Fill(p.Accent).Hidden(true);
            s.Rule(StyleParts.ComboCheck, StyleFlags.On).Hidden(false);

            // a list's status line: muted, and the bad tone (Theme's Bad) while it is Invalid
            s.Rule(StyleParts.ListStatus).Text(p.Dim);
            s.Rule(StyleParts.ListStatus, StyleFlags.Invalid).Text(BadText);

            // a palette's result: the highlighted one as a selected row with its bar; an unavailable one at 45 % with its tag and
            // lines, keeping the pointer's wash
            s.Rule(StyleParts.PaletteRow).Alpha(1);
            s.Rule(StyleParts.PaletteRow, StyleFlags.Highlighted).Text(RowSelected);
            s.Rule(StyleParts.PaletteRow, StyleFlags.Disabled).Alpha(UnavailableAlpha).Tint(clear);
            s.Rule(StyleParts.PaletteRow, StyleFlags.Disabled | StyleFlags.Hover).Tint(RowHover);
            s.Rule(StyleParts.PaletteRow, StyleFlags.Disabled | StyleFlags.Press).Tint(RowPress);
            s.Rule(StyleParts.PaletteBar).Fill(RowSelected).Hidden(true);
            s.Rule(StyleParts.PaletteBar, StyleFlags.Highlighted).Hidden(false);

            // a range slider's thumb: the text colour (as the slider's handle), the accent while it is the one the keys act on, washed
            // under the pointer and while it is pressed
            s.Rule(StyleParts.RangeThumb).Fill(p.Text);
            s.Rule(StyleParts.RangeThumb, StyleFlags.Highlighted).Fill(p.Accent);
            Tints(s, StyleParts.RangeThumb, StyleFlags.None, white, Grey92, Pressed);

            // a range slider as a whole: half see-through while it is disabled
            s.Rule(StyleParts.RangeSlider).Alpha(1);
            s.Rule(StyleParts.RangeSlider, StyleFlags.Disabled).Alpha(DisabledSliderAlpha);

            // a plain slider: its handle as a range thumb, but disabled it keeps its tint at rest and the whole slider fades once
            s.Rule(StyleParts.Slider).Fill(p.Text);
            FadedTints(s, StyleParts.Slider, StyleFlags.None, white, Grey92, Pressed);
            Fades(s, StyleParts.Slider);

            // a key chip: a thin frame and dim text, a part that takes no pointer (no state tints)
            s.Rule(StyleParts.Kbd).Sprite(SpriteIds.Frame).Fill(p.Dim.WithAlpha(0.7f)).Text(p.Dim);

            // a hold-to-confirm button's fill: the accent, part of its strength, only while held
            s.Rule(StyleParts.HoldFill).Fill(p.Accent.WithAlpha(0.45f)).Hidden(true);
            s.Rule(StyleParts.HoldFill, StyleFlags.On).Hidden(false);

            // feedback: a busy meter's sliding segment and a spinner show only while Busy; a pip is a dim track with the accent on it
            // while full; a swatch's frame is a thin outline that the pointer and the focus wash
            s.Rule(StyleParts.BusyBar).Fill(p.Accent).Hidden(true);
            s.Rule(StyleParts.BusyBar, StyleFlags.Busy).Hidden(false);
            s.Rule(StyleParts.Spinner).Fill(p.Dim).Hidden(true);
            s.Rule(StyleParts.Spinner, StyleFlags.Busy).Hidden(false);
            s.Rule(StyleParts.Pip).Fill(p.Text.WithAlpha(0.2f));
            s.Rule(StyleParts.PipFill).Fill(p.Accent).Hidden(true);
            s.Rule(StyleParts.PipFill, StyleFlags.On).Hidden(false);
            s.Rule(StyleParts.Swatch).Sprite(SpriteIds.Frame).Fill(p.Dim.WithAlpha(0.7f));
            s.Rule(StyleParts.Swatch, StyleFlags.Hover).Fill(p.Text);
            s.Rule(StyleParts.Swatch, StyleFlags.Focus).Fill(p.Accent);
            Fades(s, StyleParts.Swatch);
            // a split's handle: a faint bar of the text colour, stronger under the pointer, the accent while it is dragged
            s.Rule(StyleParts.SplitHandle).Fill(p.Text.WithAlpha(0.18f)).Alpha(1);
            s.Rule(StyleParts.SplitHandle, StyleFlags.Hover).Fill(p.Text.WithAlpha(0.45f));
            s.Rule(StyleParts.SplitHandle, StyleFlags.Press).Fill(p.Accent);
            Fades(s, StyleParts.SplitHandle);

            // a tree row's check box: an outline at rest, filled with the accent when all its leaves are checked or only some are (the
            // tick for all, the dash for some)
            s.Rule(StyleParts.TreeCheck).Sprite(SpriteIds.Frame).Fill(p.Dim);
            s.Rule(StyleParts.TreeCheck, StyleFlags.Hover).Fill(p.Text);
            s.Rule(StyleParts.TreeCheck, StyleFlags.On).Sprite(SpriteIds.Rounded).Fill(p.Accent);
            s.Rule(StyleParts.TreeCheck, StyleFlags.Highlighted).Sprite(SpriteIds.Rounded).Fill(p.Accent);
            Fades(s, StyleParts.TreeCheck);
            s.Rule(StyleParts.TreeCheckTick).Fill(p.AccentText).Hidden(true);
            s.Rule(StyleParts.TreeCheckTick, StyleFlags.On).Hidden(false);
            s.Rule(StyleParts.TreeCheckDash).Fill(p.AccentText).Hidden(true);
            s.Rule(StyleParts.TreeCheckDash, StyleFlags.Highlighted).Hidden(false);

            // a breadcrumb's crumb: the accent as a link, a wash under the pointer; the place now is plain bold text and no link
            s.Rule(StyleParts.Crumb).Sprite(null).Fill(white).Text(p.Accent).Bold(false);
            Tints(s, StyleParts.Crumb, StyleFlags.None, clear, HoverWash, PressWash);
            s.Rule(StyleParts.Crumb, StyleFlags.On).Text(p.Text).Bold(true);
            Tints(s, StyleParts.Crumb, StyleFlags.On, clear, clear, clear);
            // the crumb whose menu is open keeps a stronger wash (Highlighted: the binder paints Expanded as it)
            FadedTints(s, StyleParts.Crumb, StyleFlags.Highlighted, PressWash, HighlightHoverWash, HighlightPressWash);
            Fades(s, StyleParts.Crumb);

            // a node canvas: a faint field, nodes as the skin's buttons (the selected one as a selected button), ports lit by the pointer
            // and while a link starts at them, links in the dim colour and the accent when selected; a node faded while the canvas is
            // disabled or a group above it is off, its ports (its children) with it
            s.Rule(StyleParts.CanvasArea).Sprite(null).Fill(p.Text.WithAlpha(0.06f));
            s.Rule(StyleParts.CanvasNode).Sprite(SpriteIds.RoleNormal).Fill(p.NormalFill).Text(p.NormalText).Alpha(1);
            Tints(s, StyleParts.CanvasNode, StyleFlags.None, white, Grey92, Grey80);
            s.Rule(StyleParts.CanvasNode, StyleFlags.On).Sprite(SpriteIds.RoleSelected).Fill(p.SelectedFill).Text(p.SelectedText);
            Tints(s, StyleParts.CanvasNode, StyleFlags.On, white, Grey92, Grey80);
            s.Rule(StyleParts.CanvasNode, StyleFlags.Disabled).Alpha(UnavailableAlpha);
            s.Rule(StyleParts.CanvasPort).Sprite(SpriteIds.Pill).Fill(p.Dim);
            s.Rule(StyleParts.CanvasPort, StyleFlags.Hover).Fill(p.Text);
            s.Rule(StyleParts.CanvasPort, StyleFlags.On).Fill(p.Accent);
            s.Rule(StyleParts.CanvasLink).Fill(p.Dim.WithAlpha(0.9f));
            s.Rule(StyleParts.CanvasLink, StyleFlags.On).Fill(p.Accent);

            // a chosen cell or the current waypoint: the plain button's fill, green while On (its sprite, tints and fade stay the button's)
            s.Rule(StyleParts.ButtonChosen).Fill(p.NormalFill);
            s.Rule(StyleParts.ButtonChosen, StyleFlags.On).Fill(ChosenFill);
            // a chip's legend dot: its own colour, at 35 % while the chip is off
            s.Rule(StyleParts.ChipDot).Fill(white.WithAlpha(LegendOffAlpha));
            s.Rule(StyleParts.ChipDot, StyleFlags.On).Fill(white);
            // an inline edit's text: a field's text while edited (Focus), the plain text as a read-out
            s.Rule(StyleParts.InlineText, StyleFlags.None, StyleFlags.Focus).Text(p.Text);
            s.Rule(StyleParts.InlineText, StyleFlags.Invalid).Text(p.Bad);
            // a table's cells: the text colour, the accent on the row of now
            s.Rule(StyleParts.TableCell).Text(p.Text);
            s.Rule(StyleParts.TableCell, StyleFlags.Highlighted).Text(p.Accent);

            // the tones (a status bar, a badge, a toned text): a variant per tone, its colour over the part's own
            foreach (StatusTone tone in StyleParts.Tones)
            {
                StyleColor accent = p.ToneColor(tone, p.Accent);
                // a status bar: its background a 14 % tint of the tone on a rounded box, its edge the tone itself
                s.Rule(StyleParts.Toned(StyleParts.Status, tone)).Sprite(SpriteIds.Rounded).Fill(accent.WithAlpha(StatusTint)).Hidden(false);
                s.Rule(StyleParts.Toned(StyleParts.StatusEdge, tone)).Fill(accent);
                // a badge: a 20 % pill of the tone, its text the tone
                s.Rule(StyleParts.Toned(StyleParts.Badge, tone)).Sprite(SpriteIds.Pill).Fill(accent.WithAlpha(BadgeTint)).Text(accent).Hidden(false);
                s.Rule(StyleParts.Toned(StyleParts.ToneText, tone)).Text(p.ToneColor(tone, p.Text));
                s.Rule(StyleParts.Toned(StyleParts.ButtonToneText, tone)).Text(p.ToneColor(tone, p.NormalText));
            }
        }

        // a status bar's background and a badge's pill: the tone at this opacity
        const float StatusTint = 0.14f, BadgeTint = 0.2f;

        /// <summary>Every skin's sheet, normal and COMPACT, with the default palettes (for tests).</summary>
        public static List<StyleSheet> All()
        {
            var all = new List<StyleSheet>();
            foreach (string n in Names)
            {
                all.Add(For(n));
                all.Add(Compact(n));
            }
            return all;
        }
    }
}
