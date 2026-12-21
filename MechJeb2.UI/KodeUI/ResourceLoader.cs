using System;
using System.Collections;
using UnityEngine;

namespace KodeUI {

	/// <summary>
	/// Loads KodeUI's sprites and images (the KodeUI_Sprite and KodeUI_Image nodes of GameData) the first
	/// time one of them is asked for, in one go. KodeUI has no KSPAddon and no step on KSP's loading screen: two mods that each
	/// compile KodeUI into their own assembly each load into their own copy, and a mod that never asks for them loads nothing.
	/// </summary>
	public static class ResourceLoader
	{
		static bool loaded;

		public static void EnsureLoaded ()
		{
			if (loaded) {
				return;
			}
			// the game database is loaded long before any window opens; before that, there is nothing to load yet
			if (GameDatabase.Instance == null || !GameDatabase.Instance.IsReady ()) {
				return;
			}
			// set first: a loader that asks for a sprite must not start a second load
			loaded = true;
			Run ("sprites", SpriteLoader.LoadSprites ());
			Run ("images", ImageLoader.LoadImages ());
		}

		// The loaders only wait a frame between items (yield return null): run them to their end now. A node that throws ends
		// its own loader only (what it loaded before stays), and the other loaders still run.
		static void Run (string what, IEnumerator load)
		{
			try {
				while (load.MoveNext ()) {
				}
			} catch (Exception e) {
				Debug.LogError ($"[KodeUI.ResourceLoader] loading the {what} threw; the rest of them are not loaded:");
				Debug.LogException (e);
			}
		}
	}
}
