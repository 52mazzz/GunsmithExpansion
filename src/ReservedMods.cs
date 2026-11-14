using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>The game's reserved attachments (private ALLOW_GUN_* lists, GunModHelper.AllowOnlyWeapon) also fit the
    /// mod's guns built the same way. Each list is closed over by the item's mayInventoryAddItemFunc, so the public
    /// GunModDirectory.factoryDictionary entries are wrapped to accept our guns too: no Harmony patch, no new slot.</summary>
    internal static class ReservedMods
    {
        private static readonly string[] PISTOLS = { Guns.SERVICE_10, Guns.MALORIAN, Guns.FRIES, Guns.FIVE_SEVEN };   // semi-auto pistols
        private static readonly string[] FRIES = { Guns.FRIES };                                      // magazine well like the game's 10mm pistols
        private static readonly string[] CARBINE = { Guns.CARBINE };                                  // 10mm, SMG-like
        private static readonly string[] FIVE_SEVEN = { Guns.FIVE_SEVEN };                            // .22
        private static readonly string[] BARREL = { Guns.CARBINE, Guns.COMPACT_SMG };                 // the Hornet's muzzle too

        /// <summary>Game attachment id -> mod guns it fits, on top of the game's list.</summary>
        private static readonly Dictionary<string, string[]> EXTRA = new Dictionary<string, string[]>
        {
            { "pistol_switch", PISTOLS },        // ALLOW_GUN_PISTOL
            { "barrel", BARREL },                // ALLOW_GUN_BARREL
            { "bipod", CARBINE },                // ALLOW_GUN_UNDERBARREL
            { "grip", CARBINE },                 // ALLOW_GUN_GRIP (the mod's GRIP_GUNS)
            { "mag_10mm_smg", CARBINE },         // ALLOW_GUN_SMG
            { "mag_10mm_smg_high", CARBINE },
            { "mag_10mm_smg_box", CARBINE },
            { "mag_10mm", FRIES },               // ALLOW_GUN_10MM_PISTOL
            { "mag_10mm_high", FRIES },
            { "mag_10mm_ext", FRIES },
            { "mag_22", FIVE_SEVEN },            // ALLOW_GUN_22 (Guns.CALIBER_22 gives it a magazine slot)
            { "mag_22_high", FIVE_SEVEN },
            { "mag_22_ext", FIVE_SEVEN },
        };

        private static object wrappedDict;   // the game makes one per directory instance (Directory.Awake)
        private static readonly HashSet<string> wrappedKeys = new HashSet<string>();

        public static void Register()
        {
            ModHook.OnGameLoadedInit += Apply;   // before a save's items are made
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGameLoadedLate += ReturnUnfit;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedInit -= Apply;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGameLoadedLate -= ReturnUnfit;
        }

        /// <summary>Attachments an older version allowed on guns they do not fit (see also UnfitSlide).</summary>
        private static readonly (string mod, string gun)[] UNFIT = { ("gl", Guns.CARBINE) };

        /// <summary>Mod guns a game attachment fits on top of the game's list (null if none).</summary>
        internal static string[] ExtraGuns(string mod) => mod != null && EXTRA.TryGetValue(mod, out string[] guns) ? guns : null;

        /// <summary>True when a game attachment is taken off this gun at load (an older version let it in).</summary>
        internal static bool IsUnfit(string mod, string gun) => Array.Exists(UNFIT, u => u.mod == mod && u.gun == gun) || UnfitSlide(mod, gun);

        /// <summary>Anything under a gun whose drawing already has an underbarrel part (Guns.BUILT_IN_UNDERBARREL).</summary>
        private static bool UnfitUnderbarrel(GameItem item, string gun) =>
            gun != null && item.IsTag(GunModHelper.MOD_UNDER_RAIL_TAG) && Array.IndexOf(Guns.BUILT_IN_UNDERBARREL, gun) >= 0;

        /// <summary>Polished slide on non-slide guns, the game's and ours only (other mods' guns keep theirs).</summary>
        private static bool UnfitSlide(string mod, string gun)
        {
            if (mod != GunMods.POLISHED_SLIDE || gun == null || Array.IndexOf(Guns.SLIDE_GUNS, gun) >= 0) return false;
            return gun.StartsWith("gsx_") || Array.IndexOf(VANILLA_GUNS, gun) >= 0;
        }

        private static readonly string[] VANILLA_GUNS = { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "glock_receiver", "smg", "shotgun", "revolver", "stun_gun" };

        /// <summary>Takes each unfit attachment off its gun into the store; with no room it stays and retries next load.</summary>
        private static void ReturnUnfit()
        {
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                if (store == null) return;
                var found = new List<(GameItem item, GameSlotInventory slot)>();
                foreach (GameItem item in store.GetAllOwnedItems())
                {
                    if (item?.identifier == null || !(item.parentInventory is GameSlotInventory slot)) continue;
                    string gun = slot.GetParentItem()?.identifier;
                    if (IsUnfit(item.identifier, gun) || UnfitUnderbarrel(item, gun)) found.Add((item, slot));
                }
                foreach (var (item, slot) in found)
                {
                    if (!slot.Expel(item)) continue;
                    try
                    {
                        // TryAcceptAll returns what it could not place: 0 = placed.
                        if ((GraphUtils.TryAcceptAll(store.backInvinvElement, item) == 0 || GraphUtils.TryAcceptAll(store.invElement, item) == 0)
                            && item.parentInventory != null)
                        {
                            Gsx.Log.Log("Unfit attachment " + item.identifier + " taken off the " + slot.GetParentItem()?.identifier + " into the store.");
                            continue;
                        }
                        slot.UncheckedAccept(item);   // no room: back on the gun, as it was
                        Gsx.Log.Log("Unfit attachment " + item.identifier + " kept on its gun: no room in the store.");
                    }
                    catch (Exception e)
                    {
                        if (item.parentInventory == null) slot.UncheckedAccept(item);   // never left without a place (lost at the next save)
                        Gsx.Log.Error("Unfit attachment " + item.identifier + ": " + e);
                    }
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Unfit attachments: " + e);
            }
        }

        private static void OnNewGame(string _) => Apply();

        /// <summary>Wraps each factory once per directory instance (a new one starts with the game's). Keyed by instance,
        /// not by "is it still mine", so another mod wrapping after us is not wrapped again at each load.</summary>
        public static void Apply()
        {
            GunModDirectory dir = UnityEngine.Object.FindObjectOfType<GunModDirectory>();
            if (dir?.factoryDictionary == null)
            {
                Gsx.Log.Log("Reserved attachments: GunModDirectory not found.");
                return;
            }
            if (!ReferenceEquals(dir.factoryDictionary, wrappedDict))
            {
                wrappedDict = dir.factoryDictionary;
                wrappedKeys.Clear();
            }
            int done = 0;
            foreach (var kv in EXTRA)
            {
                if (wrappedKeys.Contains(kv.Key) || !dir.factoryDictionary.TryGetValue(kv.Key, out Func<GameItem> factory) || factory == null) continue;
                string[] guns = kv.Value;
                dir.factoryDictionary[kv.Key] = Gsx.GameFactory(() => Widen(factory(), guns));   // stays the game's item (tooltip, other mods)
                wrappedKeys.Add(kv.Key);
                done++;
            }
            if (done > 0) Gsx.Log.Log($"Reserved attachments: {done} game attachment(s) now fit the mod's guns.");
        }

        private static GameItem Widen(GameItem item, string[] guns)
        {
            if (item == null) return null;
            var accepts = item.mayInventoryAddItemFunc;
            item.mayInventoryAddItemFunc = (mod, inv) =>
            {
                GameItem gun = inv?.GetParentItem();
                if (gun != null && Array.IndexOf(guns, gun.identifier) >= 0 && GunModHelper.MayModGun(gun)) return true;
                return accepts == null || accepts(mod, inv);
            };
            return item;
        }
    }
}
