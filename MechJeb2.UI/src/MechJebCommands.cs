using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KSP.Localization;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJeb's flight commands as actions of the shared registry (<see cref="Shortcuts.Actions"/>), which the keyboard shortcuts
    /// and the command palette both run: the ascent autopilot, Smart A.S.S., Smart RCS, the maneuver nodes, Translatron, the landing
    /// autopilot and PANIC. Registered once, at the host's start; each acts on the core of now (<see cref="Follow"/>), so a vessel
    /// switch never leaves one on the old vessel.
    /// <list type="bullet">
    /// <item>A command can run only in flight, on the active vessel, with its module there and unlocked by the tech tree, as the
    /// action groups and the toolbar: the ascent commands need Ascent Guidance, Smart A.S.S.'s need Smart A.S.S., Smart RCS's need
    /// Smart RCS (module and window), Execute next node, Execute all nodes and Remove all nodes need the Maneuver Planner unlocked
    /// (the toolbar's Execute Node button), Translatron's and PANIC need Translatron, the landing commands Landing Guidance.
    /// Abort node execution is never locked: stopping an autopilot is always allowed.</item>
    /// <item>A command with no meaning now (Disengage while nothing is engaged) is not listed: the palette leaves it out, a key says
    /// why.</item>
    /// <item>Every command here changes the flight, so each has a preview (<see cref="UiAction.Preview"/>): the palette runs it on a
    /// second Enter.</item>
    /// <item>A key pressed for a command that can't run now shows why, in a toast (one per press).</item>
    /// </list>
    /// </summary>
    internal static class MechJebCommands
    {
        // the groups, in the order the lists show them
        public const string GroupAscent = "ascent", GroupSmartAss = "smartass", GroupSmartRcs = "smartrcs", GroupNodes = "nodes",
            GroupTranslatron = "translatron", GroupLanding = "landing", GroupPanic = "panic";

        /// <summary>The groups of flight commands, in their order.</summary>
        public static readonly string[] Groups = { GroupAscent, GroupSmartAss, GroupSmartRcs, GroupNodes, GroupTranslatron, GroupLanding, GroupPanic };

        /// <summary>Whether an action is one of these commands.</summary>
        public static bool IsFlightCommand(UiAction a) => a != null && a.Kind == UiActionKind.Command && a.Group != null;

        // the core the commands act on, and its modules, found once per core
        static MechJebCore                  core;
        static MechJebModuleAscentMenu      ascentMenu;
        static MechJebModuleSmartRcs        smartRcs;
        static MechJebModuleSmartRcsWindow  smartRcsWindow;
        static MechJebModuleManeuverPlanner planner;
        static MechJebModuleTranslatron     translatron;
        static MechJebModuleLandingGuidance landingGuidance;

        static bool registered;

        /// <summary>Once, at the host's start: every command in the registry, and the toasts for a refused key.</summary>
        public static void Start()
        {
            if (registered) return;
            registered = true;
            var list = new List<UiAction>();
            Ascent(list);
            SmartAss(list);
            SmartRcs(list);
            Nodes(list);
            Translatron(list);
            Landing(list);
            Panic(list);
            foreach (UiAction a in list)
            {
                KeyRules(a);
                Shortcuts.Actions.Add(a);
            }
            Shortcuts.Pressed += OnPressed;
        }

        /// <summary>
        /// What a key does with each command: a second press by default for what engages an autopilot or can't be brought back
        /// (PANIC decouples), never for a stop (Abort, Disengage, Off), none for Remove all nodes (a key asks in a dialog), and at once
        /// by default for Translatron's small steps, whose speed steps may repeat while held. The player can change the defaults per key.
        /// </summary>
        static void KeyRules(UiAction a)
        {
            switch (a.Id)
            {
                case "ascent:disengage":
                case "smartass:off":
                case "smartrcs:off":
                case "node:abort":
                case "node:remove-all":
                case "translatron:off":
                    return;
                case "translatron:keep-vertical":
                case "translatron:zero-speed":
                case "translatron:kill-h":
                    a.PressedTwice(false);
                    return;
                case "translatron:speed-up":
                case "translatron:speed-down":
                    a.PressedTwice(false).RepeatsWhileHeld();
                    return;
                default:
                    a.PressedTwice(true);
                    return;
            }
        }

        static MechJebModuleSettings followedSettings;

        /// <summary>
        /// Each frame, from the host: the core the commands act on. Its modules are found again when the core changes, and when its
        /// settings module does ("Restore factory default settings" recreates every module of the same core).
        /// </summary>
        public static void Follow(MechJebCore c, MechJebModuleSettings s)
        {
            if (ReferenceEquals(c, core) && ReferenceEquals(s, followedSettings)) return;
            // a first press made for the other vessel's command must not run on this one
            if (!ReferenceEquals(c, core)) Shortcuts.Map.Disarm();
            followedSettings = s;
            core             = c;
            ascentMenu      = c?.GetComputerModule<MechJebModuleAscentMenu>();
            smartRcs        = c?.GetComputerModule<MechJebModuleSmartRcs>();
            smartRcsWindow  = c?.GetComputerModule<MechJebModuleSmartRcsWindow>();
            planner         = c?.GetComputerModule<MechJebModuleManeuverPlanner>();
            translatron     = c?.GetComputerModule<MechJebModuleTranslatron>();
            landingGuidance = c?.GetComputerModule<MechJebModuleLandingGuidance>();
        }

        /// <summary>The host is gone: no core held across the scene change.</summary>
        public static void Stop() => Follow(null, null);

        /// <summary>The texts are read again (a language switch, a palette opening).</summary>
        public static void ForgetTexts() => texts.Clear();

        // a key pressed for a command: why it can't run now, or what it will do on the second press (once per press)
        static void OnPressed(ShortcutResult r)
        {
            if (r.Outcome != ShortcutOutcome.Unavailable && r.Outcome != ShortcutOutcome.Armed) return;
            UiAction a = Shortcuts.Actions.Find(r.ActionId);
            if (!IsFlightCommand(a) || !UiShown) return;
            if (r.Outcome == ShortcutOutcome.Armed)
            {
                Toasts.Show(Localizer.Format("#MechJeb_NewUI_ShortcutPressAgain", a.Preview, Shortcuts.Show(Shortcuts.Map.ChordOf(a.Id))));
                return;
            }
            string why = a.Reason;
            if (string.IsNullOrEmpty(why)) return;
            Toasts.Show(Localizer.Format("#MechJeb_NewUI_ShortcutCantRun", a.Label, why), ToastSeverity.Warning);
        }

        // MechJeb's UI is shown for this core (a hidden UI says nothing)
        static bool UiShown => core != null && core.ShowGui;

        static bool InFlight => HighLogic.LoadedSceneIsFlight && core != null && core.vessel != null && core.vessel == FlightGlobals.ActiveVessel &&
                                core.part != null && core.part.State != PartStates.DEAD;

        static string FlightOnly() => L("#MechJeb_NewUI_ShortcutFlightOnly");

        // the texts read once (a row's tag is asked at every keystroke of the palette); cleared on a language switch
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>();

        static string L(string key)
        {
            if (!texts.TryGetValue(key, out string s)) texts[key] = s = Localizer.Format(key);
            return s;
        }

        static string AutopilotTag() => L("#MechJeb_NewUI_PaletteTagAutopilot");

        static string TechLocked() => L("#MechJeb_NewUI_PaletteTechLocked");

        static string ActiveTag() => L("#MechJeb_NewUI_PaletteTagActive");

        // ---- ascent ----

        static bool AscentEngaged() => core != null && core.Ascent != null && core.Ascent.Enabled;

        static void Ascent(List<UiAction> list)
        {
            bool Usable() => InFlight && ascentMenu != null;
            string NotUsable() => !InFlight ? FlightOnly() : null;

            list.Add(new UiAction("ascent:engage", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteAscentEngage"), () => ascentMenu?.Engage())
                .InGroup(GroupAscent, "Engage ascent autopilot")
                .ListedWhen(() => Usable() && !AscentEngaged(), () => Usable() ? L("#MechJeb_NewUI_PaletteAscentEngaged") : NotUsable())
                .When(() => !ascentMenu.TechLocked && ascentMenu.LaunchChoiceReady,
                    () => ascentMenu.TechLocked ? TechLocked() : L("#MechJeb_NewUI_PaletteNeedTarget"))
                .Previewing(() => EngagePreview(ascentMenu))
                .Tagged(AutopilotTag));
            list.Add(new UiAction("ascent:disengage", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteAscentDisengage"), () => core?.Ascent?.Users.Clear())
                .InGroup(GroupAscent, "Disengage ascent autopilot")
                .ListedWhen(() => Usable() && AscentEngaged(), () => Usable() ? L("#MechJeb_NewUI_PaletteAscentNotEngaged") : NotUsable())
                .Previewing(() => L("#MechJeb_NewUI_PaletteAscentDisengagePreview"))
                .Tagged(AutopilotTag));
        }

        // what Engage will do: at once, or a timed launch's countdown first (the launch choice of Ascent Guidance, while landed)
        static string EngagePreview(MechJebModuleAscentMenu menu)
        {
            string altitude = (core.AscentSettings.DesiredOrbitAltitude.Val / 1000).ToString("0.#");
            string inclination = core.AscentSettings.DesiredInclination.Val.ToString("0.##");
            string choice = null;
            switch (menu.EffectiveLaunchChoice)
            {
                case MechJebModuleAscentMenu.LaunchKind.PLANE_OF_TARGET:
                    choice = "#MechJeb_NewUI_LaunchPlaneOfTarget";
                    break;
                case MechJebModuleAscentMenu.LaunchKind.TARGET_LAN:
                    choice = "#MechJeb_NewUI_LaunchTargetLan";
                    break;
                case MechJebModuleAscentMenu.LaunchKind.LAN:
                    choice = "#MechJeb_NewUI_LaunchLan";
                    break;
            }
            return choice == null
                ? Localizer.Format("#MechJeb_NewUI_PaletteAscentEngagePreview", altitude, inclination)
                : Localizer.Format("#MechJeb_NewUI_PaletteAscentEngageTimed", altitude, inclination, Localizer.Format(choice));
        }

        // ---- Smart A.S.S. ----

        // Smart A.S.S.'s targets offered, with their English names (the ones of its kOS names, #MechJeb_SmartASS_button34 on)
        static readonly MechJebModuleSmartASS.Target[] assTargets =
        {
            MechJebModuleSmartASS.Target.OFF, MechJebModuleSmartASS.Target.KILLROT, MechJebModuleSmartASS.Target.NODE,
            MechJebModuleSmartASS.Target.PROGRADE, MechJebModuleSmartASS.Target.RETROGRADE, MechJebModuleSmartASS.Target.NORMAL_PLUS,
            MechJebModuleSmartASS.Target.NORMAL_MINUS, MechJebModuleSmartASS.Target.RADIAL_PLUS, MechJebModuleSmartASS.Target.RADIAL_MINUS,
            MechJebModuleSmartASS.Target.SURFACE_PROGRADE, MechJebModuleSmartASS.Target.SURFACE_RETROGRADE, MechJebModuleSmartASS.Target.VERTICAL_PLUS
        };

        static readonly string[] assEnglish =
        {
            "Off", "Kill Rotation", "Node", "Prograde", "Retrograde", "Normal+", "Normal-", "Radial+", "Radial-", "Surface Velocity+", "Surface Velocity-", "Up"
        };

        static string TargetName(MechJebModuleSmartASS.Target t) => L("#MechJeb_SmartASS_button" + (34 + (int)t));

        static void SmartAss(List<UiAction> list)
        {
            MechJebModuleSmartASS Ass() => core?.SmartASS;
            for (int i = 0; i < assTargets.Length; i++)
            {
                MechJebModuleSmartASS.Target t = assTargets[i];
                bool off = t == MechJebModuleSmartASS.Target.OFF;
                list.Add(new UiAction("smartass:" + t.ToString().ToLowerInvariant(), UiActionKind.Command,
                        () => Localizer.Format("#MechJeb_NewUI_PaletteSmartASS", TargetName(t)), () =>
                        {
                            MechJebModuleSmartASS ss = Ass();
                            if (ss == null) return;
                            ss.mode = MechJebModuleSmartASS.Target2Mode[(int)t];
                            ss.target = t;
                            ss.Engage();
                        })
                    .InGroup(GroupSmartAss, "Smart ASS " + assEnglish[i])
                    .ListedWhen(() => InFlight && Ass() != null, FlightOnly)
                    // as the Smart A.S.S. action groups: nothing while the module is tech-locked
                    .When(() => !Ass().TechLocked && !Ass().OtherUsersControlAttitude && (t != MechJebModuleSmartASS.Target.NODE || HasNode()),
                        () => Ass().TechLocked ? TechLocked() : Ass().OtherUsersControlAttitude ? L("#MechJeb_NewUI_PaletteOtherSteers") : L("#MechJeb_NewUI_PaletteNoNode"))
                    .Previewing(() => off ? L("#MechJeb_NewUI_PaletteSmartASSOffPreview") : Localizer.Format("#MechJeb_NewUI_PaletteSmartASSPreview", TargetName(t)))
                    .Tagged(() => Ass() != null && Ass().target == t ? ActiveTag() : AutopilotTag()));
            }
        }

        // ---- Smart RCS ----

        static void SmartRcs(List<UiAction> list)
        {
            bool Usable() => InFlight && smartRcs != null;
            bool Locked() => smartRcs.TechLocked || smartRcsWindow != null && smartRcsWindow.TechLocked;
            bool HasTarget() => core != null && core.Target != null && core.Target.NormalTargetExists;
            void Set(MechJebModuleSmartRcs.Target t)
            {
                if (smartRcs == null) return;
                smartRcs.target = t;
                smartRcs.Engage();
            }

            // as the window: while another module uses the RCS controller, Smart RCS shows only AUTO
            bool Free() => !Locked() && !smartRcs.RcsUsedByOtherModule;
            string OtherUses() => Locked() ? TechLocked() : L("#MechJeb_NewUI_PaletteOtherRcs");

            list.Add(new UiAction("smartrcs:off", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteSmartRcsOff"), () => Set(MechJebModuleSmartRcs.Target.OFF))
                .InGroup(GroupSmartRcs, "Smart RCS Off")
                .ListedWhen(Usable, FlightOnly)
                .When(Free, OtherUses)
                .Previewing(() => L("#MechJeb_NewUI_PaletteSmartRcsOffPreview"))
                .Tagged(() => smartRcs != null && smartRcs.target == MechJebModuleSmartRcs.Target.OFF ? ActiveTag() : AutopilotTag()));
            list.Add(new UiAction("smartrcs:zero-rvel", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteSmartRcsZero"),
                    () => Set(MechJebModuleSmartRcs.Target.ZERO_RVEL))
                .InGroup(GroupSmartRcs, "Smart RCS Zero relative velocity")
                .ListedWhen(Usable, FlightOnly)
                .When(() => Free() && HasTarget(), () => Free() ? L("#MechJeb_NewUI_PaletteNoTarget") : OtherUses())
                .Previewing(() => L("#MechJeb_NewUI_PaletteSmartRcsZeroPreview"))
                .Tagged(() => smartRcs != null && smartRcs.target == MechJebModuleSmartRcs.Target.ZERO_RVEL ? ActiveTag() : AutopilotTag()));
        }

        // ---- maneuver nodes ----

        static int NodeCount()
        {
            if (!InFlight) return 0;
            PatchedConicSolver solver = core.vessel.patchedConicSolver;
            return solver != null ? solver.maneuverNodes.Count : 0;
        }

        static bool HasNode() => NodeCount() > 0;

        static ManeuverNode NextNode() => HasNode() ? core.vessel.patchedConicSolver.maneuverNodes[0] : null;

        static bool Executing() => core != null && core.Node != null && core.Node.Enabled;

        // the Δv of the next node is set (the toolbar's Execute button refuses an empty node too)
        static bool NextNodeSet() => NextNode() != null && NextNode().DeltaV.magnitude > 0.0001;

        static string NoNodeReason() => HasNode() ? L("#MechJeb_NewUI_PaletteNodeEmpty") : L("#MechJeb_NewUI_PaletteNoNode");

        static string NodeTag() => L("#MechJeb_NewUI_PaletteTagNode");

        static void Nodes(List<UiAction> list)
        {
            bool Usable() => InFlight && core.Node != null;
            // as the toolbar's Execute Node button: only with the Maneuver Planner unlocked
            bool Locked() => planner == null || planner.TechLocked;
            bool CanExecute() => !Locked() && NextNodeSet();
            string CantExecute() => Locked() ? TechLocked() : NoNodeReason();
            string NotUsable() => !Usable() ? FlightOnly() : null;

            list.Add(new UiAction("node:execute-one", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteNodeOne"), () => core.Node.ExecuteOneNode(planner))
                .InGroup(GroupNodes, "Execute next node")
                .ListedWhen(() => Usable() && !Executing(), () => NotUsable() ?? L("#MechJeb_NewUI_PaletteNodeRunning"))
                .When(CanExecute, CantExecute)
                .Previewing(() =>
                {
                    ManeuverNode n = NextNode();
                    double dv = n != null ? n.DeltaV.magnitude : 0;
                    double dt = n != null ? n.UT - Planetarium.GetUniversalTime() : 0;
                    return Localizer.Format("#MechJeb_NewUI_PaletteNodeOnePreview", dv.ToString("0.0"), GuiUtils.TimeToDHMS(Mathf.Max(0, (float)dt)));
                })
                .Tagged(NodeTag));
            list.Add(new UiAction("node:execute-all", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteNodeAll"), () => core.Node.ExecuteAllNodes(planner))
                .InGroup(GroupNodes, "Execute all nodes")
                .ListedWhen(() => Usable() && !Executing(), () => NotUsable() ?? L("#MechJeb_NewUI_PaletteNodeRunning"))
                .When(CanExecute, CantExecute)
                .Previewing(() => Localizer.Format("#MechJeb_NewUI_PaletteNodeAllPreview", NodeCount()))
                .Tagged(NodeTag));
            list.Add(new UiAction("node:abort", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteNodeAbort"), () => core.Node.Abort())
                .InGroup(GroupNodes, "Abort node execution")
                .ListedWhen(() => Usable() && Executing(), () => NotUsable() ?? L("#MechJeb_NewUI_PaletteNodeNotRunning"))
                .Previewing(() => L("#MechJeb_NewUI_PaletteNodeAbortPreview"))
                .Tagged(NodeTag));
            list.Add(new UiAction("node:remove-all", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteNodeRemove"), () => core.vessel.RemoveAllManeuverNodes())
                .InGroup(GroupNodes, "Remove all maneuver nodes")
                .ListedWhen(Usable, FlightOnly)
                .When(() => !Locked() && HasNode() && !Executing(),
                    () => Locked() ? TechLocked() : Executing() ? L("#MechJeb_NewUI_PaletteNodeRunning") : L("#MechJeb_NewUI_PaletteNoNode"))
                .Previewing(() => Localizer.Format("#MechJeb_NewUI_PaletteNodeRemovePreview", NodeCount()))
                .Tagged(NodeTag)
                // it can't be undone: a key asks once, in a dialog (the palette's second Enter is its question)
                .ByKey(() => Dialogs.Confirm(null, "#MechJeb_NewUI_RemoveNodesTitle",
                    Localizer.Format("#MechJeb_NewUI_PaletteNodeRemovePreview", NodeCount()), "#MechJeb_NewUI_PaletteNodeRemove",
                    () =>
                    {
                        if (InFlight && HasNode() && !Executing()) core.vessel.RemoveAllManeuverNodes();
                    })));
        }

        // ---- Translatron (as its action groups, MechJebCore.OnTranslatron*Action) ----

        static bool TranslatronUsable() => InFlight && translatron != null;

        // other modules have the throttle: Translatron's action groups don't take it then (MechJebCore.EngageTranslatronControl)
        static bool ThrottleTaken() => core.Thrust.Users.Count > 1 && !core.Thrust.Users.Contains(translatron);

        static void Translatron(List<UiAction> list)
        {
            bool Free() => !translatron.TechLocked && !ThrottleTaken();
            string NotFree() => translatron.TechLocked ? TechLocked() : L("#MechJeb_NewUI_PaletteOtherThrottle");
            string Speed(float s) => s.ToString("0.#");
            string TranslatronTag(MechJebModuleThrustController.TMode m) =>
                core != null && core.Thrust.Tmode == m && core.Thrust.Users.Contains(translatron) ? ActiveTag() : AutopilotTag();

            list.Add(new UiAction("translatron:off", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransOff"), () => core.OnTranslatronOffAction(null))
                .InGroup(GroupTranslatron, "Translatron Off")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(Free, NotFree)
                .Previewing(() => L("#MechJeb_NewUI_PaletteTransOffPreview"))
                .Tagged(() => TranslatronTag(MechJebModuleThrustController.TMode.OFF)));
            list.Add(new UiAction("translatron:keep-vertical", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransKeepVert"),
                    () => core.OnTranslatronKeepVertAction(null))
                .InGroup(GroupTranslatron, "Translatron Keep vertical")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(Free, NotFree)
                .Previewing(() => Localizer.Format("#MechJeb_NewUI_PaletteTransKeepVertPreview", Speed(core.Thrust.TransSpdAct)))
                .Tagged(() => TranslatronTag(MechJebModuleThrustController.TMode.KEEP_VERTICAL)));
            list.Add(new UiAction("translatron:zero-speed", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransZero"),
                    () => core.OnTranslatronZeroSpeedAction(null))
                .InGroup(GroupTranslatron, "Translatron Zero speed")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(() => !translatron.TechLocked, TechLocked)
                .Previewing(() => L("#MechJeb_NewUI_PaletteTransZeroPreview"))
                .Tagged(AutopilotTag));
            list.Add(new UiAction("translatron:speed-up", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransPlus"),
                    () => core.OnTranslatronPlusOneSpeedAction(null))
                .InGroup(GroupTranslatron, "Translatron Speed +1")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(() => !translatron.TechLocked, TechLocked)
                .Previewing(() => Localizer.Format("#MechJeb_NewUI_PaletteTransSpeedPreview", Speed(core.Thrust.TransSpdAct + 1)))
                .Tagged(AutopilotTag));
            list.Add(new UiAction("translatron:speed-down", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransMinus"),
                    () => core.OnTranslatronMinusOneSpeedAction(null))
                .InGroup(GroupTranslatron, "Translatron Speed -1")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(() => !translatron.TechLocked, TechLocked)
                .Previewing(() => Localizer.Format("#MechJeb_NewUI_PaletteTransSpeedPreview", Speed(core.Thrust.TransSpdAct - 1)))
                .Tagged(AutopilotTag));
            list.Add(new UiAction("translatron:kill-h", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteTransKillH"),
                    () => core.OnTranslatronToggleHSAction(null))
                .InGroup(GroupTranslatron, "Translatron Kill horizontal speed")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(() => !translatron.TechLocked, TechLocked)
                .Previewing(() => L(core.Thrust.TransKillH ? "#MechJeb_NewUI_PaletteTransKillHOffPreview" : "#MechJeb_NewUI_PaletteTransKillHOnPreview"))
                .Tagged(() => core != null && core.Thrust.TransKillH ? ActiveTag() : AutopilotTag()));
        }

        // ---- landing (as its action groups) ----

        static void Landing(List<UiAction> list)
        {
            bool Usable() => InFlight && landingGuidance != null;
            bool Can() => !landingGuidance.TechLocked && !core.vessel.LandedOrSplashed;
            string Cant() => landingGuidance.TechLocked ? TechLocked() : L("#MechJeb_NewUI_PaletteLanded");

            list.Add(new UiAction("landing:ksc", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteLandKsc"), () => core.OnLandTargetAction(null))
                .InGroup(GroupLanding, "Land at KSC")
                .ListedWhen(Usable, FlightOnly)
                .When(Can, Cant)
                .Previewing(() => L("#MechJeb_NewUI_PaletteLandKscPreview"))
                .Tagged(AutopilotTag));
            list.Add(new UiAction("landing:somewhere", UiActionKind.Command, () => L("#MechJeb_NewUI_PaletteLandSomewhere"), () => core.OnLandsomewhereAction(null))
                .InGroup(GroupLanding, "Land somewhere")
                .ListedWhen(Usable, FlightOnly)
                .When(Can, Cant)
                .Previewing(() => L("#MechJeb_NewUI_PaletteLandSomewherePreview"))
                .Tagged(AutopilotTag));
        }

        // ---- PANIC (Translatron's abort: thrust off, the autopilots stopped, then the lower stages decoupled and a landing) ----

        static void Panic(List<UiAction> list)
        {
            list.Add(new UiAction("panic", UiActionKind.Command, () => L("#MechJeb_NewUI_PalettePanic"), () => core.OnPanicAction(null))
                .InGroup(GroupPanic, "PANIC abort")
                .ListedWhen(TranslatronUsable, FlightOnly)
                .When(() => !translatron.TechLocked, TechLocked)
                .Previewing(() => L(translatron.Aborting ? "#MechJeb_NewUI_PalettePanicStopPreview" : "#MechJeb_NewUI_PalettePanicPreview"))
                .Tagged(() => translatron != null && translatron.Aborting ? ActiveTag() : AutopilotTag()));
        }
    }
}
