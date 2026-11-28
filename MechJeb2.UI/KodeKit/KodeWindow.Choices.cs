using System;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>How a <see cref="KodeWindow.ToggleGroup"/> is drawn: cells of one joined bar (or grid), or chips that wrap.</summary>
    public enum ToggleGroupStyle { Joined, Chips }

    /// <summary>The choices widgets (LAYOUTS.md, "Choices"): a toggle group and a selection grid on a model.</summary>
    public partial class KodeWindow
    {
        // ---- toggle group ----

        /// <summary>
        /// A group of toggle buttons (<see cref="Headless.ToggleGroupModel"/>): one on at most (or several with
        /// <paramref name="multiple"/>), drawn as the cells of a joined bar (a grid with <paramref name="columns"/>) or as chips that wrap.
        /// The state is the model's <see cref="Headless.ToggleGroupModel.Selection"/>: a host that mirrors it into a module listens to
        /// the model's <c>ValueChanged</c> (a toggle group makes no commit of its own for a player's press).
        /// <para>Pointer only in game: no key reaches the group (the arrows stay KSP's camera keys); the model's <c>Key</c> serves the
        /// agent bridge and the tests.</para>
        /// </summary>
        /// <param name="deselectable">Single only: a press on the item that is on turns it off.</param>
        /// <param name="loop">The model's arrow moves wrap at the ends of a row (for the bridge and tests).</param>
        /// <param name="label">The group's name (a '#key' or a text; null: the label right before it in its row).</param>
        public Layout ToggleGroup(UIObject parent, string[] items, out Headless.ToggleGroupModel model, bool multiple = false, bool deselectable = false,
            ToggleGroupStyle style = ToggleGroupStyle.Joined, int columns = 0, bool loop = false, string label = null)
        {
            string rowLabel = label ?? LabelBefore(parent);
            Layout box;
            if (style == ToggleGroupStyle.Joined)
            {
                LayoutPanel bar = parent.Add<LayoutPanel>("ToggleGroup");
                var grid = bar.gameObject.AddComponent<UniformGridLayout>();
                grid.Columns = columns > 0 ? columns : items.Length;
                grid.Spacing = 1;
                grid.padding = new RectOffset(1, 1, 1, 1);
                bar.FlexibleLayout(true, false);
                bar.Finish();
                Styled(bar.gameObject, th => th.Field.ApplyImage(bar.BackGround));
                box = bar;
            }
            else box = FlowWrap(parent, 4);

            // the behaviour (what is on, what a press does) is Headless.ToggleGroupModel, tested without KSP; this draws it
            var group = new Headless.ToggleGroupModel(items.Length)
            {
                Multiple = multiple, Deselectable = deselectable, Loop = loop, Columns = columns, ItemLabels = new string[items.Length]
            };
            model = group;
            void ItemLabels()
            {
                for (int i = 0; i < items.Length; i++) group.ItemLabels[i] = ShownLabel(items[i]) ?? "";
            }
            ItemLabels();
            // an agent reads and sets it by its items' names; no commit is recorded for a player's press (view state of the group)
            Headless.CommitTarget<string> target = Target("ToggleGroup", () => group.NamesText, s => group.SetNames(s, Pointer));
            target.Control = box;
            target.Model = group;
            LabelTarget(target, rowLabel);
            Behaviour.AddRelocalize(ItemLabels);

            var binder = new Headless.PartBinder(group);
            for (int i = 0; i < items.Length; i++)
            {
                int k = i;
                UIButton b = Button(box, items[i], () => group.Press(Headless.ToggleGroupModel.ItemSlot, k, Pointer));
                if (style == ToggleGroupStyle.Chips) b.Content.Padding(9, 9, 1, 1);
                // a toggle needs no flash: its new fill already says it happened
                UnityEngine.Object.Destroy(b.GetComponent<ClickFlash>());
                string part = style == ToggleGroupStyle.Joined ? Headless.StyleParts.Segment : Headless.StyleParts.Chip;
                StyledPart cell = Part(b.GetComponent<Button>(), b.GetComponent<Image>(), part, new[] { b.GetComponentInChildren<TMP_Text>() });
                binder.Bind(Headless.ToggleGroupModel.ItemSlot, i, cell, b.GetComponent<Button>());
            }

            // a change from outside (the host's own selection) repaints at once, through the binder
            syncs.Add(() => group.Sync());
            return box;
        }

        // ---- selection grid on a model ----

        /// <summary>
        /// <see cref="SelectionGrid(UIObject, string[], Func{int}, Action{int}, int, string)"/> in <paramref name="columns"/> columns, with
        /// the model it draws (<see cref="Headless.ChoiceModel.Columns"/> is the columns: the model's arrows move by cell, for the agent
        /// bridge and the tests; the view routes no key).
        /// </summary>
        public Layout SelectionGrid(UIObject parent, string[] items, Func<int> get, Action<int> set, int columns, out Headless.ChoiceModel model,
            int padding = 0, string label = null)
        {
            string shown = label ?? LabelBefore(parent);
            Layout grid = UniformGrid(parent, Math.Max(1, columns));
            int before = Commits.Targets.Count;
            SelectionGrid(grid, items, get, set, padding, shown);
            model = Commits.Targets[Commits.Targets.Count - 1].Model as Headless.ChoiceModel;
            if (Commits.Targets.Count <= before || model == null) throw new InvalidOperationException("the selection grid made no choice model");
            model.Columns = Math.Max(1, columns);
            return grid;
        }
    }
}
