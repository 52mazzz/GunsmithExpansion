using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Shared constants and small helpers.</summary>
    internal static class Gsx
    {
        public const string MOD_ID = "gunsmith_expansion";
        public static ModLog Log;

        /// <summary>Dialogue end action that does nothing: the game ends a conversation only when the last line has one.</summary>
        public static readonly Action EndConversation = () => { };

        /// <summary>Night report colors: green for good news, orange for a notice.</summary>
        public const string NIGHTLOG_GOOD = "55aa66", NIGHTLOG_NOTICE = "cc7755";

        /// <summary>The mod as loaded by the game (sprites, sounds); null before the loader lists it.</summary>
        public static LoadedMod Mod => ModLoader.Mods.Find(m => m.Manifest != null && m.Manifest.ID == MOD_ID);

        public static string L(string key, params object[] args) => ModHelper.GetLocalized(MOD_ID, key, args);

        public static Func<string> Localized(string key) => () => L(key);

        /// <summary>"Metal Ingot x1": the game's item name and count, as its chip tooltips write them (no plural to get wrong).</summary>
        public static string Mat(string id, int count) =>
            LocHelper.GetLocalizedOrDefault("Item", "item_" + id + "_name", id) + " x" + count;

        public static string Sprite(string key) => MOD_ID + ":" + key;

        /// <summary>A sprite some mod loaded (Sprites/, Paper/): a game sprite found by name may be another mod's.</summary>
        public static bool IsModSprite(UnityEngine.Sprite s)
        {
            if (s == null) return false;
            foreach (LoadedMod m in ModLoader.Mods)
            {
                if (m?.Sprites != null && m.Sprites.ContainsValue(s)) return true;
                if (m?.PaperSprites != null && m.PaperSprites.ContainsValue(s)) return true;
            }
            return false;
        }

        public static GameItem Make(string id) => DirectoryMaster.Item(id);

        /// <summary>Destroys a temporary item that was never placed. Not GraphUtils.DestroyIfUnplaced: it reports a loss, and anti-loss mods hook it and give the item back as a copy.</summary>
        public static void Discard(GameItem item)
        {
            if (item != null && item.parentInventory == null) item.Destroy();
        }

        public static T Pick<T>(IList<(T value, int weight)> table)
        {
            int total = 0;
            foreach (var e in table) total += e.weight;
            int roll = RNG.GetRandomInt(1, total);
            foreach (var e in table)
            {
                roll -= e.weight;
                if (roll <= 0) return e.value;
            }
            return table[table.Count - 1].value;
        }

        /// <summary>Puts an item somewhere in the store (or the afterhour bag when outside), like the game does.</summary>
        public static void Give(GameItem item)
        {
            if (item == null) return;
            GraphUtils.EmporiumTryAdd(item);
        }

        /// <summary>Turns off the localisation components on a copied UI object so they do not overwrite the mod's texts.</summary>
        public static void DisableLocalizers(UnityEngine.GameObject root)
        {
            foreach (UnityEngine.Behaviour b in root.GetComponentsInChildren<UnityEngine.Behaviour>(true))
            {
                if (b != null && b.GetType().Name.IndexOf("Locali", StringComparison.OrdinalIgnoreCase) >= 0) b.enabled = false;
            }
        }

        /// <summary>I, II, III: the game's permit and contract numbers.</summary>
        public static string Roman(int n) => n == 1 ? "I" : n == 2 ? "II" : n == 3 ? "III" : n.ToString();

        public static int Cash =>PlayerStore.Instance != null ? PlayerStore.Instance.GetCash() : 0;
    }
}
