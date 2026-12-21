// SideViewClient.cs: copy this file into your mod (see USING.md). It is not part of SideView.dll.
//
// It reaches SideView through reflection only, so your mod has no reference to SideView.dll, loads and runs without it,
// and every call answers null, false or zero while SideView is missing, too old or has no extra window. Nothing here throws.
// No namespace: put it in your own if you like. Each mod's copy keeps its own state.

using System;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MuMech.UI
{
    internal static class SideViewClient
    {
        /// <summary>The SideView.Api.InterfaceVersion this file was written for. SideView must offer at least this one.</summary>
        public const int ClientVersion = 1;

        const string AssemblyName = "SideView";
        const string ApiTypeName = "SideView.Api";

        // Searching: SideView is not in the loaded assemblies yet (and KSP may still be loading them): look again at most once a second.
        // Bound: found, delegates made. Unusable: gone for good (not there once KSP has loaded its assemblies, or an interface older
        // than ClientVersion, or a method missing); no lookup is ever made again.
        enum State { Searching, Bound, Unusable }

        static State state = State.Searching;
        static long nextLookup; // Stopwatch ticks; 0: look now
        static int lookups;
        static string unusableReason;

        static Func<bool> isAvailable;
        static Func<string, int, RectTransform> getCanvas;
        static Action<string> releaseCanvas;
        static Func<bool> isPointerOnWindow;
        static Func<Vector2> pointerPosition;
        static Func<Vector2, Vector2> toWindowPosition;
        static Action<string, bool> setLockSkipped;

        /// <summary>True while SideView has its extra window open and can make canvases on it. Poll it, or just call GetCanvas.</summary>
        public static bool IsAvailable
        {
            get
            {
                if (!Ready()) return false;
                try { return isAvailable(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>
        ///     The root RectTransform of your canvas on SideView's window (made on the first call for this id, then the same one):
        ///     a screen-space overlay canvas on the extra display, scaled by KSP's UI scale. Put your uGUI under it. Higher
        ///     <paramref name="priority" /> draws above and gets clicks first. Null while SideView is not there, not active, or the id is
        ///     null or empty: ask again later (once <see cref="IsAvailable" /> is true).
        /// </summary>
        public static RectTransform GetCanvas(string id, int priority = 0)
        {
            if (!Ready()) return null;
            try { return getCanvas(id, priority); }
            catch (Exception) { return null; }
        }

        /// <summary>Destroys your canvas and everything under it. Does nothing when there is none.</summary>
        public static void ReleaseCanvas(string id)
        {
            if (!Ready()) return;
            try { releaseCanvas(id); }
            catch (Exception) { }
        }

        /// <summary>True while the real mouse pointer is over SideView's window. Use it, not Input.mousePosition, to know that.</summary>
        public static bool IsPointerOnWindow
        {
            get
            {
                if (!Ready()) return false;
                try { return isPointerOnWindow(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>The real mouse pointer in the window's pixels from its bottom-left corner; zero when it is not over the window.</summary>
        public static Vector2 PointerPosition
        {
            get
            {
                if (!Ready()) return Vector2.zero;
                try { return pointerPosition(); }
                catch (Exception) { return Vector2.zero; }
            }
        }

        /// <summary>
        ///     Turns a uGUI event position (<c>PointerEventData.position</c>, already corrected by SideView) into the window's pixels from
        ///     its bottom-left corner: for tooltips, popups and map clicks. Zero when it is not on SideView's window. Not for
        ///     <c>Input.mousePosition</c>, which is not corrected: use <see cref="PointerPosition" />.
        /// </summary>
        public static Vector2 ToWindowPosition(Vector2 eventPosition)
        {
            if (!Ready()) return Vector2.zero;
            try { return toWindowPosition(eventPosition); }
            catch (Exception) { return Vector2.zero; }
        }

        /// <summary>
        ///     While any id asks to skip, SideView does not lock KSP's camera controls under the pointer (for a window that draws a 3D
        ///     view, or wants the wheel). Always pair <c>true</c> with a later <c>false</c> for the same id.
        /// </summary>
        public static void SetLockSkipped(string id, bool skip)
        {
            if (!Ready()) return;
            try { setLockSkipped(id, skip); }
            catch (Exception) { }
        }

        /// <summary>How many times the loaded assemblies were searched for SideView (a test's view of the retry rule).</summary>
        internal static int LookupCount => lookups;

        /// <summary>Why the client will never find a usable SideView, or null while it can still (or does).</summary>
        internal static string UnusableReason => unusableReason;

        // The cheap path: one field read once bound or given up on. While searching, a lookup at most once a second, never one per call.
        static bool Ready()
        {
            if (state == State.Bound) return true;
            if (state == State.Unusable) return false;
            Assembly sideView = null;
            try
            {
                long now = Stopwatch.GetTimestamp();
                if (now < nextLookup) return false;
                nextLookup = now + Stopwatch.Frequency;
                lookups++;
                sideView = Find();
                if (sideView == null)
                {
                    // Mods' assemblies are all loaded before any of their code runs, so once KSP has left its loading screen a missing
                    // SideView will not come: stop looking for good (quietly: not having SideView is normal)
                    if (LoaderFinished()) GiveUp("SideView.dll is not installed", false);
                    return false;
                }
            }
            catch (Exception)
            {
                return false; // the lookup itself failed: the next one is a second away
            }

            try
            {
                Bind(sideView);
            }
            catch (Exception e)
            {
                GiveUp("could not bind to SideView: " + e.GetType().Name + ": " + e.Message, true);
            }

            return state == State.Bound;
        }

        static bool LoaderFinished()
        {
            GameScenes scene = HighLogic.LoadedScene;
            return scene != GameScenes.LOADING && scene != GameScenes.LOADINGBUFFER;
        }

        static Assembly Find()
        {
            foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
            {
                Assembly assembly = loaded?.assembly;
                if (assembly != null && assembly.GetName().Name == AssemblyName) return assembly;
            }

            return null;
        }

        static void Bind(Assembly sideView)
        {
            Type api = sideView.GetType(ApiTypeName);
            if (api == null)
            {
                GiveUp(ApiTypeName + " is not in SideView.dll", true);
                return;
            }

            FieldInfo version = api.GetField("InterfaceVersion", BindingFlags.Public | BindingFlags.Static);
            // a const is read from its metadata, a static readonly field from the field itself
            int have = 0;
            if (version != null)
                have = version.IsLiteral ? Convert.ToInt32(version.GetRawConstantValue()) : Convert.ToInt32(version.GetValue(null));
            if (have < ClientVersion)
            {
                GiveUp($"SideView's interface version is {have}, this client needs {ClientVersion}: update SideView", true);
                return;
            }

            // all or nothing: a missing method throws here and nothing is left half bound
            var bIsAvailable = Make<Func<bool>>(api, "IsAvailable");
            var bGetCanvas = Make<Func<string, int, RectTransform>>(api, "GetCanvas");
            var bReleaseCanvas = Make<Action<string>>(api, "ReleaseCanvas");
            var bIsPointerOnWindow = Make<Func<bool>>(api, "IsPointerOnWindow");
            var bPointerPosition = Make<Func<Vector2>>(api, "PointerPosition");
            var bToWindowPosition = Make<Func<Vector2, Vector2>>(api, "ToWindowPosition");
            var bSetLockSkipped = Make<Action<string, bool>>(api, "SetLockSkipped");
            isAvailable = bIsAvailable;
            getCanvas = bGetCanvas;
            releaseCanvas = bReleaseCanvas;
            isPointerOnWindow = bIsPointerOnWindow;
            pointerPosition = bPointerPosition;
            toWindowPosition = bToWindowPosition;
            setLockSkipped = bSetLockSkipped;
            state = State.Bound;
        }

        static T Make<T>(Type api, string name) where T : class
        {
            // by exact signature (the delegate's), never by name alone: a later overload must not make the lookup ambiguous
            MethodInfo invoke = typeof(T).GetMethod("Invoke");
            ParameterInfo[] parameters = invoke.GetParameters();
            var types = new Type[parameters.Length];
            for (int i = 0; i < types.Length; i++) types[i] = parameters[i].ParameterType;
            MethodInfo method = api.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, types, null);
            if (method == null || method.ReturnType != invoke.ReturnType) throw new MissingMethodException(ApiTypeName, name);
            return (T)(object)Delegate.CreateDelegate(typeof(T), method);
        }

        static void GiveUp(string reason, bool log)
        {
            if (state == State.Unusable) return;
            state = State.Unusable;
            unusableReason = reason;
            if (!log) return;
            try { Debug.LogWarning("[SideViewClient] not using SideView: " + reason); }
            catch (Exception) { }
        }
    }
}
