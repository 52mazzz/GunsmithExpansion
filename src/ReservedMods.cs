using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Extends the fit rules of reserved game attachments on the finished item.</summary>
    internal static class ReservedMods
    {
        private static readonly string[] PISTOLS = { Guns.SERVICE_10, Guns.MALORIAN, Guns.FRIES, Guns.FIVE_SEVEN };   // semi-auto pistols
        private static readonly string[] FRIES = { Guns.FRIES };                                      // magazine well like the game's 10mm pistols
        private static readonly string[] CARBINE = { Guns.CARBINE };                                  // 10mm, SMG-like
        private static readonly string[] FIVE_SEVEN = { Guns.FIVE_SEVEN };                            // .22
        private static readonly string[] BARREL = { Guns.CARBINE, Guns.COMPACT_SMG };                 // the Hornet's muzzle too

        private static readonly string[] RARE_STOCK = { Guns.LANCET, Guns.STAMPEDE };
        private static readonly string[] BIPOD = { Guns.CARBINE, Guns.LANCET };                     // rifles
        private static readonly string[] GL = { Guns.LANCET };
        private static readonly string[] GRIP = Array.FindAll(Guns.GRIP_GUNS, g => g.StartsWith("gsx_", StringComparison.Ordinal));

        /// <summary>Game attachment id -> mod guns it fits, on top of the game's list.</summary>
        private static readonly Dictionary<string, string[]> EXTRA = new Dictionary<string, string[]>
        {
            { "pistol_switch", PISTOLS },        // ALLOW_GUN_PISTOL
            { "barrel", BARREL },                // ALLOW_GUN_BARREL
            { "bipod", BIPOD },                  // ALLOW_GUN_UNDERBARREL
            { "grip", GRIP },                    // ALLOW_GUN_GRIP (the mod's GRIP_GUNS)
            { "mag_10mm_smg", CARBINE },         // ALLOW_GUN_SMG
            { "mag_10mm_smg_high", CARBINE },
            { "mag_10mm_smg_box", CARBINE },
            { "stock", RARE_STOCK },             // ALLOW_GUN_STOCK (Guns.STOCK_GUNS gives them the slot)
            { "short_stock", RARE_STOCK },
            { "gl", GL },                        // ALLOW_GUN_UNDERBARREL
            { "mag_10mm", FRIES },               // ALLOW_GUN_10MM_PISTOL
            { "mag_10mm_high", FRIES },
            { "mag_10mm_ext", FRIES },
            { "mag_22", FIVE_SEVEN },            // ALLOW_GUN_22 (Guns.CALIBER_22 gives it a magazine slot)
            { "mag_22_high", FIVE_SEVEN },
            { "mag_22_ext", FIVE_SEVEN },
        };

        public static void Register()
        {
            ModHook.OnGameLoadedLate += ReturnUnfit;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= ReturnUnfit;
        }

        /// <summary>Attachments an older version allowed on guns they do not fit (see also UnfitSlide).</summary>
        private static readonly (string mod, string gun)[] UNFIT =
        {
            ("gl", Guns.CARBINE),
        };

        /// <summary>Mod guns a game attachment fits on top of the game's list (null if none).</summary>
        internal static string[] ExtraGuns(string mod) => mod != null && EXTRA.TryGetValue(mod, out string[] guns) ? guns : null;

        /// <summary>True when a game attachment is taken off this gun at load (an older version let it in).</summary>
        internal static bool IsUnfit(string mod, string gun) => Array.Exists(UNFIT, u => u.mod == mod && u.gun == gun) || UnfitSlide(mod, gun);

        private static readonly string[] VANILLA_GUNS = { "printed_gun", "handmade_pistol", "heavy_handmade_pistol", "glock_receiver", "smg", "shotgun", "revolver", "stun_gun" };

        /// <summary>Polished slide on non-slide guns, the game's and ours only (other mods' guns keep theirs).</summary>
        private static bool UnfitSlide(string mod, string gun)
        {
            if (mod != GunMods.POLISHED_SLIDE || gun == null || Array.IndexOf(Guns.SLIDE_GUNS, gun) >= 0) return false;
            return gun.StartsWith("gsx_") || Array.IndexOf(VANILLA_GUNS, gun) >= 0;
        }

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
                    if (Array.Exists(UNFIT, u => u.mod == item.identifier && u.gun == gun)) found.Add((item, slot));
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

        internal static void Fit(GameItem item)
        {
            string[] guns = ExtraGuns(item.identifier);
            if (guns == null || item.mayInventoryAddItemFunc == null || item.IsTag(ModHelper.MOD_ID_TAG)) return;
            var accepts = item.mayInventoryAddItemFunc;
            item.mayInventoryAddItemFunc = (mod, inv) =>
            {
                GameItem gun = inv?.GetParentItem();
                if (gun != null && Array.IndexOf(guns, gun.identifier) >= 0 && GunModHelper.MayModGun(gun)) return true;
                return accepts.InvokeAllReduce(mod, inv, InvokeFuncExtensions.BoolReduceOR);
            };
        }
    }
}
