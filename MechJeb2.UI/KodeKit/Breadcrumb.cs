// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// A breadcrumb as the window draws it (<see cref="KodeWindow.Breadcrumb"/>): a row of links to the places on a path, the last one
    /// the place now, with a "…" entry for the places a long path folds, which opens a menu of them. The behaviour is
    /// <see cref="Model"/> (<see cref="BreadcrumbModel"/>); this lays out the crumbs and the separators from it once a frame.
    /// <list type="bullet">
    /// <item>The crumbs, the separators and the folded entry are made once and shown or hidden, never destroyed: a path that changes
    /// builds nothing and registers no restyle.</item>
    /// <item>Each crumb is painted from the model's part flags through a <see cref="PartBinder"/> (<see cref="StyleParts.Crumb"/>: the
    /// place now is On); a press is the model's <see cref="BreadcrumbModel.Press"/>.</item>
    /// <item>The folded entry opens the shared context menu (<see cref="ContextMenus"/>) with <see cref="BreadcrumbModel.FoldedEntries"/>
    /// and tells the model while it is open.</item>
    /// </list>
    /// </summary>
    public sealed class BreadcrumbView
    {
        readonly List<UIButton> crumbs = new List<UIButton>();
        readonly List<UIText> separators = new List<UIText>();
        readonly PartBinder binder;
        UIButton more;
        ContextMenuTrigger menu;
        int shownVersion = -1;

        public BreadcrumbModel Model { get; }

        /// <summary>The row that holds the crumbs.</summary>
        public Layout Row { get; }

        internal BreadcrumbView(KodeWindow w, Layout row, BreadcrumbModel model)
        {
            Row = row;
            Model = model;
            binder = new PartBinder(model, StyleStates.FromModel, StyleFlags.Highlighted);
            model.MoreRequested += OpenMore;
            // the model outlives the view (a file picker's, a host's): the window closing detaches both
            DestroyHook.On(row.gameObject, () =>
            {
                model.MoreRequested -= OpenMore;
                binder.Detach();
            });
            w.AddSync(Sync);
        }

        /// <summary>The button of the <paramref name="shown"/>th crumb drawn (a test or the agent presses it), or null when there are fewer.</summary>
        public UIButton CrumbButton(int shown) => shown >= 0 && shown < Model.ShownCount && shown < crumbs.Count ? crumbs[shown] : null;

        /// <summary>The folded entry's button, or null while the path isn't folded.</summary>
        public UIButton MoreButton => Model.IsFolded ? more : null;

        void Sync()
        {
            if (Row == null) return;
            Model.Sync();
            bool open = more != null && menu != null && ContextMenus.Model.IsOpen && ContextMenus.Trigger == menu;
            Model.SetMoreOpen(open);
            if (shownVersion == Model.Version) return;
            shownVersion = Model.Version;
            Arrange();
        }

        UIButton CrumbAt(int shown)
        {
            while (crumbs.Count <= shown)
            {
                int k = crumbs.Count;
                UIButton b = KodeWindow.ListRow(Row, "", () => Model.Press(BreadcrumbModel.CrumbSlot, k, KodeWindow.Pointer));
                Style(b);
                binder.Bind(BreadcrumbModel.CrumbSlot, k, b.GetComponent<StyledPart>(), b.GetComponent<Button>());
                crumbs.Add(b);
            }
            return crumbs[shown];
        }

        static void Style(UIButton b)
        {
            b.FlexibleLayout(false, false);
            b.Content.Padding(4, 4, 2, 2);
            var label = b.GetComponentInChildren<TMP_Text>();
            Image img = b.GetComponent<Image>();
            // the skin's crumb rules replace the list row's look; the row's own binder only ever sets On from its own button model (never)
            StyledPart.Add(b.gameObject, StyleParts.Crumb, img, b.GetComponent<Button>(), new[] { label });
        }

        UIButton MoreAt()
        {
            if (more != null) return more;
            more = KodeWindow.ListRow(Row, KodeWindow.Loc(KodeKitHost.LocPrefix + "BreadcrumbMore"), () => Model.Press(BreadcrumbModel.MoreSlot, 0, KodeWindow.Pointer));
            Style(more);
            // its id is the same in every language (the text is the localized "…")
            KodeWindow.NameButton(more, KodeKitHost.LocPrefix + "BreadcrumbMore");
            Tooltips.Add(more.gameObject, KodeKitHost.LocPrefix + "BreadcrumbMoreTip");
            binder.Bind(BreadcrumbModel.MoreSlot, 0, more.GetComponent<StyledPart>(), more.GetComponent<Button>());
            menu = more.gameObject.AddComponent<ContextMenuTrigger>();
            menu.Entries = () =>
            {
                var entries = new List<MenuEntry>();
                Model.FoldedEntries(entries);
                return entries;
            };
            menu.Label = () => Model.Label;
            return more;
        }

        UIText SeparatorAt(int n)
        {
            while (separators.Count <= n)
            {
                UIText t = KodeWindow.Label(Row, "›");
                // a separator is part of the breadcrumb, not a label of the window
                KodeWindow.UnrecordIn(Row, t.gameObject);
                KodeWindow.Styled(t.gameObject, th => t.tmpText.color = th.Dim);
                separators.Add(t);
            }
            return separators[n];
        }

        // the crumbs, the separators between them and the folded entry after the first crumb, in order; the rest hidden
        void Arrange()
        {
            int shown = Model.ShownCount, pos = 0, sep = 0;
            bool fold = Model.IsFolded;
            for (int k = 0; k < shown; k++)
            {
                if (k > 0) Place(SeparatorAt(sep++).gameObject, ref pos);
                if (k == 1 && fold)
                {
                    Place(MoreAt().gameObject, ref pos);
                    Place(SeparatorAt(sep++).gameObject, ref pos);
                }
                UIButton b = CrumbAt(k);
                b.Text(Model.LabelOf(BreadcrumbModel.CrumbSlot, k) ?? "");
                Place(b.gameObject, ref pos);
            }
            if (shown == 1 && fold)
            {
                Place(SeparatorAt(sep++).gameObject, ref pos);
                Place(MoreAt().gameObject, ref pos);
            }
            for (int k = shown; k < crumbs.Count; k++) Hide(crumbs[k].gameObject);
            for (int k = sep; k < separators.Count; k++) Hide(separators[k].gameObject);
            if (more != null && !fold) Hide(more.gameObject);
            binder.Repaint();
        }

        static void Place(GameObject go, ref int pos)
        {
            if (!go.activeSelf) go.SetActive(true);
            go.transform.SetSiblingIndex(pos++);
        }

        static void Hide(GameObject go)
        {
            if (go.activeSelf) go.SetActive(false);
        }

        void OpenMore(ChangeSource source)
        {
            if (more == null || menu == null) return;
            // the menu hangs under the entry: its bottom-left corner
            var corners = new Vector3[4];
            ((RectTransform)more.transform).GetWorldCorners(corners);
            Canvas canvas = more.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            if (ContextMenus.Model.IsOpen && ContextMenus.Trigger == menu) ContextMenus.Close();
            else ContextMenus.Open(menu, screen, KodeWindow.Source(source));
        }
    }

    public partial class KodeWindow
    {
        /// <summary>
        /// A breadcrumb: the path <see cref="BreadcrumbModel.SetPath(IReadOnlyList{string}, IReadOnlyList{string})"/> (or
        /// <see cref="BreadcrumbModel.SetPath{T}"/>) gives, as links to its places; a press on one is <see cref="BreadcrumbModel.Go"/>,
        /// reported by <see cref="BreadcrumbModel.ValueChanged"/>. A path longer than <paramref name="maxShown"/> entries folds its middle
        /// into a "…" entry that opens a menu of the places folded. The crumbs are pointer-only in game, as a tree's rows.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public BreadcrumbView Breadcrumb(UIObject parent, out BreadcrumbModel model, int maxShown = 4, string label = null, Func<bool> enabled = null)
        {
            var made = new BreadcrumbModel(maxShown, enabled);
            made.Label = ShownLabel(label ?? LabelBefore(parent)) ?? Behaviour.Frame.Label;
            model = made;
            return Breadcrumb(parent, made);
        }

        /// <summary>A breadcrumb drawn from a model the host made (a file picker's <c>Path</c>).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public BreadcrumbView Breadcrumb(UIObject parent, BreadcrumbModel model)
        {
            if (string.IsNullOrEmpty(model.Label)) model.Label = Behaviour.Frame.Label;
            model.MoreLabel = Loc(KodeKitHost.LocPrefix + "BreadcrumbMore");
            Layout row = Row(parent);
            row.Spacing(2);
            // the row is the breadcrumb's node; its crumbs are the model's places
            UnrecordIn(parent, row.gameObject);
            Record(parent, row.gameObject, KodeKit.Headless.SpecKinds.Custom, model);
            return new BreadcrumbView(this, row, model);
        }
    }
}
