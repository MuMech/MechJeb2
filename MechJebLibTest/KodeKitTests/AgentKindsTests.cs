/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Globalization;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    [Collection("SpecKinds")]
    public class AgentKindsTests
    {
        // a mod's widget: a dial with a level its model holds, turned by "set <n>"
        sealed class Dial
        {
            public int Level;
        }

        static readonly string[] DialActions = { "set" };

        static void RegisterDial(string kind) =>
            AgentKinds.Register(kind, SpecNeeds.Model | SpecNeeds.Text,
                (node, into) =>
                {
                    var d = (Dial)node.Model;
                    into.Value = d.Level.ToString(CultureInfo.InvariantCulture);
                    into.Actions = DialActions;
                    into.Enabled = d.Level >= 0;
                },
                (node, action, args) =>
                {
                    if (action != "set") return "a dial takes set";
                    if (args.Length < 1 || !int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return "set takes a number";
                    ((Dial)node.Model).Level = n;
                    return null;
                });

        [Fact]
        public void ARegisteredKindIsDescribedThroughItsHookFromItsNode()
        {
            RegisterDial("agent-test-dial");
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-dial");
            n.Model = new Dial { Level = 3 };
            n.Text = "#dial";
            n.Part = StyleParts.Button;

            Assert.True(AgentKinds.Has("agent-test-dial"));
            Assert.True(AgentKinds.Lists(n));
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Text, SpecKinds.Needs("agent-test-dial"));
            Assert.Equal(SpecNeeds.None, n.Missing);
            var info = new ControlInfo { Description = "stale", Items = new[] { "stale" }, Error = "stale" };
            Assert.True(AgentKinds.Describe(n, info));
            Assert.Equal("agent-test-dial", info.Kind);
            Assert.Equal("#dial", info.Label);
            Assert.Equal("#dial", info.Id);
            Assert.Equal("3", info.Value);
            Assert.Equal(DialActions, info.Actions);
            Assert.True(info.Enabled);
            Assert.Null(info.Description);
            Assert.Null(info.Items);
            Assert.Null(info.Error);
        }

        [Fact]
        public void ARegisteredKindIsActedOnThroughItsHookAndItsRefusalsComeBack()
        {
            RegisterDial("agent-test-dial2");
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-dial2");
            var d = new Dial { Level = 1 };
            n.Model = d;

            Assert.Null(AgentKinds.Act(n, "set", new[] { "7" }));
            Assert.Equal(7, d.Level);
            Assert.Equal("a dial takes set", AgentKinds.Act(n, "press", new string[0]));
            Assert.Equal("set takes a number", AgentKinds.Act(n, "set", null));
            var info = new ControlInfo();
            d.Level = -1;
            AgentKinds.Describe(n, info);
            Assert.False(info.Enabled);
            Assert.Equal("-1", info.Value);
        }

        [Fact]
        public void AKindWithNoHookIsNotListedAndAnActOnItSaysSo()
        {
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-unknown");
            SpecNode button = spec.Root.Add(SpecKinds.Button);
            var info = new ControlInfo();

            Assert.False(AgentKinds.Has("agent-test-unknown"));
            Assert.False(AgentKinds.Lists(n));
            Assert.False(AgentKinds.Lists(button));
            Assert.False(AgentKinds.Describe(n, info));
            Assert.Null(info.Kind);
            Assert.Equal("no hook for the kind \"agent-test-unknown\"", AgentKinds.Act(n, "press", new string[0]));
        }

        [Fact]
        public void AReadOnlyKindDefaultsToItsNodesTextAndValueAndRefusesActs()
        {
            AgentKinds.Register("agent-test-lamp", SpecNeeds.Value, (node, into) => { });
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-lamp");
            n.Text = "Lamp";
            n.ReadsValue(() => "on");
            var info = new ControlInfo();

            Assert.True(AgentKinds.Describe(n, info));
            Assert.Equal("Lamp", info.Label);
            Assert.Null(info.Id);
            Assert.Equal("on", info.Value);
            Assert.Empty(info.Actions);
            Assert.Equal("a agent-test-lamp has no action", AgentKinds.Act(n, "press", new string[0]));
        }

        [Fact]
        public void AHookThatThrowsLeavesAnErrorAndANodeWithATargetOrRemovedIsNotListed()
        {
            AgentKinds.Register("agent-test-faulty", SpecNeeds.None, (node, into) => throw new InvalidOperationException("broken"));
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-faulty");
            var info = new ControlInfo();

            Assert.True(AgentKinds.Describe(n, info));
            Assert.Equal("agent-test-faulty: broken", info.Error);
            Assert.Equal("agent-test-faulty", info.Kind);

            SpecNode withTarget = spec.Root.Add("agent-test-faulty");
            bool v = false;
            withTarget.Target = new CommitPath("w", () => 0).Target("Switch", () => v, x => v = x);
            Assert.False(AgentKinds.Lists(withTarget));

            n.Remove();
            Assert.False(AgentKinds.Lists(n));
            Assert.Equal("the agent-test-faulty is gone", AgentKinds.Act(n, "set", new string[0]));
        }

        [Fact]
        public void KodeKitsOwnKindsCannotBeTakenAndASecondRegistrationReplacesTheHooks()
        {
            Assert.Throws<ArgumentException>(() => AgentKinds.Register(SpecKinds.Button, SpecNeeds.None, (node, into) => { }));
            Assert.Throws<ArgumentException>(() => AgentKinds.Register("", SpecNeeds.None, (node, into) => { }));
            Assert.Throws<ArgumentNullException>(() => AgentKinds.Register("agent-test-null", SpecNeeds.None, null));
            Assert.True(SpecKinds.IsBuiltIn(SpecKinds.Button));

            AgentKinds.Register("agent-test-twice", SpecNeeds.None, (node, into) => into.Value = "first");
            AgentKinds.Register("agent-test-twice", SpecNeeds.None, (node, into) => into.Value = "second");
            Assert.False(SpecKinds.IsBuiltIn("agent-test-twice"));
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add("agent-test-twice");
            var info = new ControlInfo();
            AgentKinds.Describe(n, info);
            Assert.Equal("second", info.Value);

            AgentKinds.Unregister("agent-test-twice");
            Assert.False(AgentKinds.Lists(n));
        }

        [Fact]
        public void EachNodeHasItsOwnSerialInItsWindow()
        {
            var spec = new WindowSpec("w");
            SpecNode a = spec.Root.Add(SpecKinds.Row);
            SpecNode b = a.Add(SpecKinds.Label);
            a.Remove();
            SpecNode c = spec.Root.Add(SpecKinds.Row);
            Assert.Equal(0, spec.Root.Serial);
            Assert.Equal(new[] { 1, 2, 3 }, new[] { a.Serial, b.Serial, c.Serial });
        }
    }
}
