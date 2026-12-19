#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest, whose build would fail on
// a Unity type. Widgets' behaviour lives here and is tested without KSP; KodeKit's factories only draw it.
namespace KodeKit.Headless
{
    /// <summary>A size step chosen automatically by the host, or by hand: <see cref="Step"/> is the hand's step, kept while automatic.</summary>
    public readonly struct ZoomSteps : IEquatable<ZoomSteps>
    {
        public readonly bool Auto;
        public readonly int Step;

        public ZoomSteps(bool auto, int step)
        {
            Auto = auto;
            Step = step;
        }

        public bool Equals(ZoomSteps o) => Auto == o.Auto && Step == o.Step;
        public override bool Equals(object o) => o is ZoomSteps v && Equals(v);
        public override int GetHashCode() => Step * 2 + (Auto ? 1 : 0);
        public static bool operator ==(ZoomSteps a, ZoomSteps b) => a.Equals(b);
        public static bool operator !=(ZoomSteps a, ZoomSteps b) => !a.Equals(b);

        /// <summary>"auto" or the step's number: the agent's value.</summary>
        public override string ToString() => Auto ? "auto" : Step.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A figure's size in steps, with an automatic mode, without Unity: the "+", the toggle and the "−" over a map (the Topographic
    /// Map's sizes). Step 0 is the smallest area shown (the closest view), <see cref="Count"/> − 1 the largest. View state: no commit;
    /// the host keeps the value where it likes (a module's settings) through <see cref="ValueChanged"/>.
    /// <list type="bullet">
    /// <item>Automatic: the host picks the step and tells the model through <see cref="Shown"/>; by hand the step stays where
    /// <see cref="In"/> and <see cref="Out"/> put it.</item>
    /// <item><see cref="In"/> ("+") goes one step smaller and <see cref="Out"/> ("−") one larger, from the step shown, and both
    /// switch to by-hand; neither goes past the ends (<see cref="CanIn"/>, <see cref="CanOut"/>: the buttons' Disabled).</item>
    /// <item><see cref="ToggleAuto"/>: by hand to automatic (the host's step at once), or automatic to by hand at the step shown.</item>
    /// <item><see cref="ValueChanged"/> fires after each change, with its source and reason, and not when nothing changed. A
    /// disabled model changes nothing.</item>
    /// </list>
    /// </summary>
    public sealed class ZoomStepsModel : IDescribeParts
    {
        public ZoomStepsModel(int count, ZoomSteps value = default)
        {
            Count = Math.Max(1, count);
            Value = Held(value);
            Shown = Value.Step;
        }

        /// <summary>How many steps there are.</summary>
        public int Count { get; }

        public ZoomSteps Value { get; private set; }

        /// <summary>The step the host's automatic rule shows now (set by the host; ignored by hand).</summary>
        public int Shown { get; set; }

        /// <summary>The step shown: the host's when automatic, else the hand's.</summary>
        public int Current => Value.Auto ? Clamp(Shown) : Value.Step;

        public bool Enabled { get; set; } = true;

        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>Raised after the value changed.</summary>
        public event Action<ValueChange<ZoomSteps>> ValueChanged;

        /// <summary>What the size control is called (null: none given).</summary>
        public string Label { get; set; }

        /// <summary>The three parts' labels, for <see cref="IDescribeParts"/> (null: none given).</summary>
        public string InLabel { get; set; }

        public string AutoLabel { get; set; }

        public string OutLabel { get; set; }

        /// <summary>A smaller step is there ("+" not greyed).</summary>
        public bool CanIn => Enabled && Current > 0;

        /// <summary>A larger step is there ("−" not greyed).</summary>
        public bool CanOut => Enabled && Current < Count - 1;

        /// <summary>"+": in, a button (Disabled at the smallest step); "auto": a switch (On while automatic); "−": out (Disabled at the largest).</summary>
        public void Describe(List<PartDescription> into)
        {
            into.Add(new PartDescription { Name = "in", Role = PartRole.Button, Label = InLabel, Flags = CanIn ? PartFlags.None : PartFlags.Disabled });
            into.Add(new PartDescription
            {
                Name = "auto", Role = PartRole.Switch, Label = AutoLabel,
                Flags = (Value.Auto ? PartFlags.On : PartFlags.None) | (Enabled ? PartFlags.None : PartFlags.Disabled)
            });
            into.Add(new PartDescription { Name = "out", Role = PartRole.Button, Label = OutLabel, Flags = CanOut ? PartFlags.None : PartFlags.Disabled });
        }

        /// <summary>Sets the value, its step held to [0, Count − 1]. True when it changed.</summary>
        public bool Set(ZoomSteps value, ChangeSource source, ChangeReason reason = ChangeReason.Programmatic) =>
            Enabled && Change(Held(value), source, reason);

        /// <summary>"+": one step smaller, by hand.</summary>
        public bool In(ChangeSource source) => CanIn && Set(new ZoomSteps(false, Current - 1), source, ChangeReason.Step);

        /// <summary>"−": one step larger, by hand.</summary>
        public bool Out(ChangeSource source) => CanOut && Set(new ZoomSteps(false, Current + 1), source, ChangeReason.Step);

        /// <summary>The toggle: automatic to by hand (at the step shown), or by hand to automatic.</summary>
        public bool ToggleAuto(ChangeSource source) =>
            Set(Value.Auto ? new ZoomSteps(false, Current) : new ZoomSteps(true, Value.Step), source, ChangeReason.ItemPress);

        bool Change(ZoomSteps v, ChangeSource source, ChangeReason reason)
        {
            if (v == Value) return false;
            ZoomSteps old = Value;
            Value = v;
            LastSource = source;
            LastReason = reason;
            ValueChanged?.Invoke(new ValueChange<ZoomSteps>(old, v, source, reason));
            return true;
        }

        ZoomSteps Held(ZoomSteps v) => new ZoomSteps(v.Auto, Clamp(v.Step));

        int Clamp(int s) => Math.Max(0, Math.Min(Count - 1, s));
    }
}
