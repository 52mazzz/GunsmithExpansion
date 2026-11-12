using System;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// ModLoader runs harmony.PatchAll in a single try, so one patch broken by a game update would take down every
    /// patch, Init and OnEnable. Each patch class has <c>Cleanup(error) => PatchGuard.Skip(error, nameof(Class))</c>;
    /// returning null drops only that patch. No reflection here (the mod scanner would flag it).
    /// </summary>
    internal static class PatchGuard
    {
        public static Exception Skip(Exception error, string patch)
        {
            if (error == null) return null;
            // Gsx.Log does not exist yet (Init runs after PatchAll): log through Unity.
            Debug.LogWarning("[Gunsmith Expansion]: patch " + patch + " skipped, its game method changed ("
                + (error.InnerException ?? error).Message + "). The mod still loads; this feature is off until the mod is updated.");
            return null;
        }

        private static readonly System.Collections.Generic.HashSet<string> failed = new System.Collections.Generic.HashSet<string>();

        /// <summary>
        /// A patch body threw: swallowed so the game and other mods' patches go on. Logged once per patch.
        /// </summary>
        public static void Fail(string patch, Exception error)
        {
            if (!failed.Add(patch)) return;
            Debug.LogError("[Gunsmith Expansion]: patch " + patch + " failed; the game's code goes on without it. " + error);
        }
    }
}
