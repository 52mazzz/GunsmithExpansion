using System;
using System.Collections.Generic;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>High-end guns and attachments are printed from Perfect Purity metal ingots (the game's IngotPurityHelper:
    /// a furnace run on ore with flux and a high quality bonus), with common electronic parts. Their chips need a machine
    /// tag that the printer gets only when every ingot in its input grid is Perfect Purity (SyncTag, right before the
    /// cycle), so the game's own CanStart refuses a print that would eat a lesser ingot.
    /// Sources besides the furnace: Vex's tagged parcel (Security stock, a crime when opened), a small chance in the
    /// sealed weapon crate. A high-end gun taken apart gives no perfect metal back.</summary>
    internal static class RareMaterials
    {
        public const string INGOT = "metal_ingot";
        public const string ELECTRONIC = "common_electronic";
        public const string PERFECT = IngotPurityHelper.INGOT_PURITY_PERFECT;

        /// <summary>Printer tag: every ingot in the input grid is Perfect Purity. Required by the high-end chips.</summary>
        public const string PERFECT_TAG = "GSX_PERFECT_INGOTS";

        /// <summary>Stock key of perfect ingots in the Chip Pouch's count (beside the plain item ids).</summary>
        public const string PERFECT_KEY = "gsx:perfect_ingot";
        /// <summary>Chip Pouch: a lesser ingot sits in the input grid (a high-end print cannot start).</summary>
        public const string LESSER_KEY = "gsx:lesser_ingot_in_grid";

        /// <summary>Vex's tagged parcel: Security's own stock, a full lot in one buy, but Security logs the seal breaking.</summary>
        public const string PARCEL = "gsx_tagged_parcel";
        public const int PARCEL_INGOTS = 4;
        public const int PARCEL_ELECTRONIC = 4;
        public const int PARCEL_VALUE = 732;   // its contents: 4 x 150 (ingot 50, +200% perfect) + 4 x 33
        public const int PARCEL_CRIME = 300;
        /// <summary>Security ships weekly: Vex hangs a parcel again only this many days after the last one bought.</summary>
        public const int PARCEL_DAYS = 7;
        private const string KEY_PARCEL_DAY = "parcel_bought_day";

        internal static bool ParcelForSale() =>
            StoreStation.GetDayCounter() - ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_PARCEL_DAY, -PARCEL_DAYS) >= PARCEL_DAYS;

        internal static void ParcelBought() => ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_PARCEL_DAY, StoreStation.GetDayCounter());

        // Sealed weapon crate only: the parts crate is already near Vex's price floor.
        public const int WEAPON_CRATE_CHANCE = 10;   // % of one perfect ingot
        public const int SELLER_CHANCE = 20;         // % of a rank-3 mod gun seller bringing a high-end gun instead

        public static readonly string[] GUNS = { Guns.LANCET, Guns.STAMPEDE, Guns.BASTION };

        public static bool IsRareGun(string id) => id != null && Array.IndexOf(GUNS, id) >= 0;

        /// <summary>No one sells the high-end chips: the first gun of each model taken apart gives its chip.</summary>
        internal static void ChipFromFirstTeardown(string gunId, GameInventory inventory)
        {
            string key = "chip_from_" + gunId;
            if (!IsRareGun(gunId) || ModHelper.GetModDataInt(Gsx.MOD_ID, key, 0) != 0) return;
            GameItem chip = Gsx.Make(Printing.ChipId(gunId));
            if (chip == null) return;
            GraphUtils.EmporiumTryAdd(inventory, chip);
            if (chip.parentInventory != null) ModHelper.SetModDataInt(Gsx.MOD_ID, key, 1);   // store full: next one gives it
        }

        public static bool IsRareFrame(string id) => id != null && Array.Exists(GUNS, g => Printing.FrameId(g) == id);

        public static bool IsPerfect(GameItem item) =>
            item != null && item.IsID(INGOT) && item.IsTag("INGOT_PURITY_TAG") && IngotPurityHelper.GetPurity(item) == PERFECT;

        /// <summary>The chip prints only from perfect ingots.</summary>
        public static bool NeedsPerfect(GameItem chip) =>
            chip != null && MachineProgressHelper.GetRequiredMachineTags(chip).Contains(PERFECT_TAG);

        /// <summary>Whether this item counts toward the chip's materials (a lesser ingot does not count for a high-end chip).</summary>
        public static bool Counts(GameItem chip, GameItem item) => !(item != null && item.IsID(INGOT) && !IsPerfect(item) && NeedsPerfect(chip));

        /// <summary>The game's CanStart without the perfect-ingot tag: for the Autoloader and the Chip Pouch, which look
        /// before the ingots are in the grid.</summary>
        public static bool CanStartBeforeLoading(GameItem chip, GameItem printer)
        {
            if (chip == null || printer == null) return false;
            foreach (string tag in MachineProgressHelper.GetRequiredMachineTags(chip))
            {
                if (tag != PERFECT_TAG && !printer.IsTag(tag)) return false;
            }
            return true;
        }

        /// <summary>Right before a printer's cycle: the tag is on only when the grid holds ingots and all are perfect.</summary>
        public static void SyncTag(GameItem printer, GameGridInventory grid)
        {
            try
            {
                if (printer == null) return;
                bool any = false, all = true;
                if (grid?.childItems != null)
                {
                    foreach (GameItem item in grid.childItems)
                    {
                        if (item == null || !item.IsID(INGOT)) continue;
                        any = true;
                        if (!IsPerfect(item)) all = false;
                    }
                }
                if (any && all) printer.EnableTag(PERFECT_TAG);
                else printer.DisableTag(PERFECT_TAG);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Perfect ingot tag: " + e);
            }
        }

        /// <summary>Perfect ingots, one item each like the furnace makes them.</summary>
        public static List<GameItem> MakePerfect(int count)
        {
            var list = new List<GameItem>();
            for (int i = 0; i < count; i++)
            {
                GameItem ingot = Gsx.Make(INGOT);
                if (ingot == null) continue;
                IngotPurityHelper.SetPurity(ingot, PERFECT);
                list.Add(ingot);
            }
            return list;
        }

        public static void Register() =>
            MachineProgressHelper.SetMachineTagDisplayName(PERFECT_TAG, Gsx.Localized("rare_tag_perfect"));

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(PARCEL, () => Crates.MakeCrate(PARCEL, PARCEL_VALUE, OpenParcel));
        }

        private static bool openFailed;

        /// <summary>Runs in the game's double-click. On a failure the player gets a new parcel back and no crime.</summary>
        private static List<GameItem> OpenParcel()
        {
            openFailed = false;
            try
            {
                List<GameItem> loot = MakePerfect(PARCEL_INGOTS);
                for (int i = 0; i < PARCEL_ELECTRONIC; i++)   // one item each: a chip counts items, not a stack's units
                {
                    GameItem parts = Gsx.Make(ELECTRONIC);
                    if (parts != null) loot.Add(parts);
                }
                return loot;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Tagged parcel contents: " + e);
                openFailed = true;
                GameItem again = Gsx.Make(PARCEL);
                if (again != null) GeneralHelper.SetItemOwned(again);
                return new List<GameItem> { again };
            }
        }

        /// <summary>Extra rolls of a crate, added to what it already holds.</summary>
        public static void CrateBonus(List<GameItem> loot, string crate)
        {
            if (loot == null || crate != Crates.WEAPON) return;
            try
            {
                if (RNG.Roll(WEAPON_CRATE_CHANCE)) loot.AddRange(MakePerfect(1));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Rare crate roll: " + e);
            }
        }

        /// <summary>The odds line added to a crate's description.</summary>
        public static string CrateLine(string crate)
        {
            return crate == Crates.WEAPON ? " " + Gsx.L("rare_crate_weapon", WEAPON_CRATE_CHANCE) : "";
        }

        /// <summary>Called once a crate's contents are placed: the tagged parcel counts as fencing.</summary>
        public static void OnCrateOpened(string crate)
        {
            if (crate != PARCEL) return;
            if (openFailed)
            {
                openFailed = false;
                return;
            }
            try
            {
                SecData sec = PlayerStore.Instance?.secData;
                if (sec == null) return;
                sec.CommitCrime(SecData.FENCING, PARCEL_CRIME);
                Gsx.Log.Log("Tagged parcel opened: fencing +" + PARCEL_CRIME + ".");
                GenericConfirmationUIManager ui = GenericConfirmationUIManager.Instance;
                if (ui != null)
                {
                    ui.OpenPanelSingleButton(Gsx.L("parcel_opened"), LocHelper.GetLocalizedMainMenu("confirm"), () => ui.ClosePanel());
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Tagged parcel: " + e);
            }
        }

        /// <summary>A rank-3 seller sometimes brings a worn high-end gun.</summary>
        public static bool MaybeSell(int tier)
        {
            if (tier < 3 || PlayerStore.Instance == null || !RNG.Roll(SELLER_CHANCE)) return false;
            try
            {
                string id = GUNS[RNG.GetRandomIntExculsive(0, GUNS.Length)];
                GameItem gun = Guns.Make(id, RNG.Roll(50) ? Cond.Poor : Cond.Fair);
                if (gun == null) return false;
                PlayerStore.Instance.AddDirectSellingItemToTable(gun);
                return true;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("High-end seller gun: " + e);
                return true;   // no second gun on top of a half-made one
            }
        }
    }
}
