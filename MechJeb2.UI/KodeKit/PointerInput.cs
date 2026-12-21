using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeKit
{
    /// <summary>
    /// The pointer as uGUI's input module sees it, for code that runs every frame with no event (hover, follow-the-mouse, a press caught
    /// in <c>Update</c>): Unity 2019 has no pointer-move event. It reads the current module's <see cref="BaseInput"/>, so the module's
    /// <c>inputOverride</c> (fake input in tests, another mod's override) is seen by every read, as it is by uGUI's own events. Code started
    /// by a uGUI event uses that event's <c>position</c> or <c>pressPosition</c> and its camera instead.
    /// </summary>
    public static class PointerInput
    {
        static BaseInput Source
        {
            get
            {
                EventSystem es = EventSystem.current;
                BaseInputModule module = es != null ? es.currentInputModule : null;
                return module != null ? module.input : null;
            }
        }

        /// <summary>The pointer's screen position (the global <c>Input</c> when there is no event system or input module yet).</summary>
        public static Vector2 Position
        {
            get
            {
                BaseInput input = Source;
                return input != null ? input.mousePosition : (Vector2)Input.mousePosition;
            }
        }

        /// <summary>Whether mouse button <paramref name="button"/> went down this frame.</summary>
        public static bool ButtonDown(int button)
        {
            BaseInput input = Source;
            return input != null ? input.GetMouseButtonDown(button) : Input.GetMouseButtonDown(button);
        }

        /// <summary>Whether mouse button <paramref name="button"/> is held.</summary>
        public static bool Button(int button)
        {
            BaseInput input = Source;
            return input != null ? input.GetMouseButton(button) : Input.GetMouseButton(button);
        }

        /// <summary>Whether any mouse button (0 to 6) went down this frame.</summary>
        public static bool AnyButtonDown()
        {
            BaseInput input = Source;
            for (int b = 0; b < 7; b++)
                if (input != null ? input.GetMouseButtonDown(b) : Input.GetMouseButtonDown(b)) return true;
            return false;
        }
    }
}
