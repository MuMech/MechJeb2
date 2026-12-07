using System.Collections;

namespace KodeUI {

	/// <summary>
	/// Loads KodeUI's sprites, images and skins (the KodeUI_Sprite, KodeUI_Image and KodeUI_Skin nodes of GameData) the first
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
			// set first: a skin's styles ask for their sprites while the skins load
			loaded = true;
			Run (SpriteLoader.LoadSprites ());
			Run (ImageLoader.LoadImages ());
			Run (Skin.LoadSkins ());
		}

		// The loaders only wait a frame between items (yield return null): run them to their end now.
		static void Run (IEnumerator load)
		{
			while (load.MoveNext ()) {
			}
		}
	}
}
