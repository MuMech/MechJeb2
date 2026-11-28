using System;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// Tells a view that its object was destroyed (its window closed): a view whose binder listens to a model that outlives it
    /// (<see cref="KodeKit.Headless.PartBinder"/> on a host's tree, path or canvas) detaches it here, since the window's own per-frame
    /// sync stops with the window. One per object; <see cref="Destroyed"/> runs once.
    /// </summary>
    public sealed class DestroyHook : MonoBehaviour
    {
        public event Action Destroyed;

        /// <summary>The hook of <paramref name="go"/> (made when it has none), and <paramref name="onDestroy"/> added to it.</summary>
        public static void On(GameObject go, Action onDestroy)
        {
            DestroyHook h = go.GetComponent<DestroyHook>() ?? go.AddComponent<DestroyHook>();
            h.Destroyed += onDestroy;
        }

        void OnDestroy()
        {
            Action a = Destroyed;
            Destroyed = null;
            a?.Invoke();
        }
    }
}
