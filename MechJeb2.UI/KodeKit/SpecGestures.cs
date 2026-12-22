using System;
using KodeKit.Headless;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// Attaches the pointer handling of a node's gestures (<see cref="SpecNode.Behaviours"/>) to the uGUI object drawn for it: a drag on a
    /// list's rows, their hover cards, a right-click's menu, a resize handle's drag. Each is attached once per object, as soon as the node
    /// has it, and lives on that object: one that is destroyed takes it along, and a node drawn as another one has it attached there.
    /// </summary>
    static class SpecGestures
    {
        /// <summary>Attaches the gestures of <paramref name="node"/> that nothing handles on its object yet; nothing while it has none.</summary>
        internal static void Attach(KodeWindow w, SpecNode node)
        {
            if (!(node.View is GameObject go) || go == null) return;
            for (int i = 0; i < node.Behaviours.Count; i++)
            {
                NodeBehaviour b = node.Behaviours[i];
                // a gesture on rows goes with the list, the others with the node's object
                object host = b is RowDrag || b is RowCards ? ListOf(node) : (object)go;
                b.AttachTo(host, () => Attached(w, go, b));
            }
        }

        static object Attached(KodeWindow w, GameObject go, NodeBehaviour behaviour)
        {
            switch (behaviour)
            {
                case ReorderDrag reorder:
                    IVirtualList list = ListOf(reorder.Node);
                    return new ListDrag(w, list, list, reorder);
                case TransferDrag transfer:
                    return new ListDrag(w, ListOf(transfer.Node), ListOf(transfer.Into), transfer);
                case RowCards cards:
                    Cards(ListOf(cards.Node), (Action<int, HoverCard>)cards.Fill);
                    return cards;
                case ContextMenuOf menu:
                    return KodeWindow.ContextMenu(go, menu.Label, menu.Entries);
                case RightPress press:
                    RightPressHandle handle = go.AddComponent<RightPressHandle>();
                    handle.Pressed = press.Pressed;
                    return handle;
                case ResizeDrag resize:
                    return ResizeGrip.Attach(w, go, resize);
                default:
                    throw new NotSupportedException("no renderer attaches a " + behaviour.GetType().Name);
            }
        }

        // the list drawn for a list's node, whose rows take the gesture
        static IVirtualList ListOf(SpecNode node) =>
            (node.Args as SpecArgs)?.List ?? throw new InvalidOperationException("a gesture on a list's rows is declared once KodeKit's list is drawn: " + node);

        // a hover card on each row (rows made later get one too), beside the window
        static void Cards(IVirtualList list, Action<int, HoverCard> fill)
        {
            // the row whose card is open and the index it was built for: a scroll or a rebind that gives that row another index
            // closes the card (it would show the item the row showed before)
            GameObject cardRow = null;
            int cardIndex = -1;
            void Attach(GameObject row) =>
                Tooltips.Add(row, card =>
                {
                    cardRow = row;
                    cardIndex = list.IndexOfObject(row);
                    fill(cardIndex, card);
                }, null, Tooltips.BesideWindow((RectTransform)row.transform));
            foreach (GameObject row in list.RowObjects) Attach(row);
            list.RowCreated += Attach;
            list.RowBound += (row, i) =>
            {
                if (row != cardRow || i == cardIndex) return;
                TooltipTrigger t = row.GetComponent<TooltipTrigger>();
                if (t != null && Tooltips.CardTrigger == t) Tooltips.Close(t);
                cardRow = null;
            };
        }
    }
}
