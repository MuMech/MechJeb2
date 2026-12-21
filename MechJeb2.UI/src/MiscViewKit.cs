using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>Small private helpers shared by the Translatron, Warp Helper, RCS Balancer, SmartRcs, Flight Recorder and Menu views.</summary>
    internal static class MiscViewKit
    {
        /// <summary>A button whose text changes (cached strings: the getter is called every frame) and optionally follows a state.</summary>
        public static UIButton BoundButton(KodeWindow w, IPart parent, Func<string> text, Action click, Func<KodeWindow.Tone> tone = null, bool flexible = false)
        {
            UIButton b = KodeWindow.ObjectOf(KodeWindow.Button(parent, text(), click, flexible)).GetComponent<UIButton>();
            string last = text();
            w.AddSync(() =>
            {
                string s = text();
                if (s == last) return;
                last = s;
                b.Text(s);
            });
            if (tone != null) w.ToneText(b.GetComponentInChildren<TMP_Text>(), tone, true);
            return b;
        }


    }
}
