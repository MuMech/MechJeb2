// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using System.IO;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// A file picker in a dialog (<see cref="Open(KodeWindow, string, string, Action{string})"/>): the breadcrumb of the folder in use, the
    /// tree of folders and files (a <see cref="TreeList{T}"/> on <see cref="FilePickerModel.Tree"/>) and OK and Cancel. The behaviour is
    /// <see cref="FilePickerModel"/>; the dialog is a <see cref="DialogModel"/> whose Confirm works once a file is selected.
    /// <list type="bullet">
    /// <item>A folder lists when it first opens. The default host reads the disk (<see cref="Disk"/>: names only, read-only, nothing is
    /// written); a host that has another source (an archive, a test) gives its own listing.</item>
    /// <item>The selected file's row is painted from the model's part flags (On) through a <see cref="PartBinder"/>, as its rows scroll
    /// in and out of the list.</item>
    /// </list>
    /// </summary>
    public static class FilePicker
    {
        /// <summary>The height of the tree, in canvas units.</summary>
        public const float TreeHeight = 200;

        /// <summary>The dialog's width, in canvas units.</summary>
        public const float DialogWidth = 420;

        /// <summary>
        /// Asks for a file under <paramref name="root"/> in a dialog: <paramref name="filter"/> is the extension of the files shown
        /// (<c>".craft"</c>; several separated by <c>;</c>; empty: all), <paramref name="onPick"/> gets the path of the file confirmed.
        /// Returns the dialog, or null when it was refused (the same question already asked).
        /// </summary>
        public static DialogModel Open(KodeWindow win, string root, string filter, Action<string> onPick) =>
            Open(win, root, filter, onPick, out _, null, null);

        /// <summary><see cref="Open(KodeWindow, string, string, Action{string})"/> with a host's listing (null: the disk) and title (null: the default), and the picker's model.</summary>
        public static DialogModel Open(KodeWindow win, string root, string filter, Action<string> onPick, out FilePickerModel model,
            Func<string, IEnumerable<FileEntry>> list, string title)
        {
            string shownTitle = title ?? KodeKitHost.LocPrefix + "FilePickerTitle";
            var picker = new FilePickerModel(root, list ?? Disk, filter) { Label = KodeWindow.Loc(shownTitle), ConfirmLabel = KodeWindow.Loc(KodeKitHost.LocPrefix + "OK") };
            picker.Path.Label = KodeWindow.Loc(KodeKitHost.LocPrefix + "FilePickerPath");
            model = picker;
            var d = new DialogModel(shownTitle, null)
            {
                ConfirmText = KodeKitHost.LocPrefix + "OK",
                CancelText = KodeKitHost.LocPrefix + "Cancel",
                Width = DialogWidth,
                ConfirmWhen = () => picker.CanConfirm
            };
            d.Content = (Action<KodeWindow, UIObject>)((w, body) => Build(w, body, picker));
            // the agent bridge drives the picker through the dialog's control (select, open, go)
            d.Subject = picker;
            // Confirm's Disabled flag follows the selection
            picker.ValueChanged += _ => d.Refresh();
            picker.Picked += (path, source) => onPick?.Invoke(path);
            d.OnConfirm = () => picker.Confirm(d.LastSource);
            return Dialogs.Show(d, win.Root.gameObject) ? d : null;
        }

        /// <summary>The disk's listing of a folder: its folders, then its files, by name (read-only).</summary>
        public static IEnumerable<FileEntry> Disk(string folder)
        {
            foreach (string d in Directory.GetDirectories(folder)) yield return new FileEntry(System.IO.Path.GetFileName(d), true);
            foreach (string f in Directory.GetFiles(folder)) yield return new FileEntry(System.IO.Path.GetFileName(f), false);
        }

        /// <summary>The picker's content: the path, then the tree. For a dialog or a window of the host's own.</summary>
        public static TreeList<FileEntry> Build(KodeWindow w, UIObject body, FilePickerModel picker)
        {
            w.Breadcrumb(body, picker.Path);
            var tree = new TreeList<FileEntry>(w, body, TreeHeight, picker.Tree, row => row.Node.Label, (node, row) => picker.Select(node.Key, KodeWindow.Pointer));
            tree.List.EmptyLabel(KodeKitHost.LocPrefix + "FilePickerEmpty");
            // the selected file's row, from the picker's part flags: painted when it scrolls in and when the selection moves
            var binder = new PartBinder(picker, StyleFlags.On);
            binder.BindRows(FilePickerModel.NodeSlot, k => RowPart(tree, k));
            tree.List.RowBound += (go, i) => binder.PaintItem(FilePickerModel.NodeSlot, i, go.GetComponent<StyledPart>());
            return tree;
        }

        static StyledPart RowPart(TreeList<FileEntry> tree, int k)
        {
            UIButton row = tree.List.RowAt(k);
            return row != null ? row.GetComponent<StyledPart>() : null;
        }
    }
}
