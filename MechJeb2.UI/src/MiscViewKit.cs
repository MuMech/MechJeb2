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
        public static IPart BoundButton(KodeWindow w, IPart parent, Func<string> text, Action click, Func<KodeWindow.Tone> tone = null, bool flexible = false)
        {
            IPart b = w.BoundButton(parent, text, click, flexible);
            if (tone != null && !KodeWindow.InHeadless(b)) w.ToneText(KodeWindow.TextOf(b), tone, true);
            return b;
        }


    }
}
