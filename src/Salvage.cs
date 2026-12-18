using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>Gunsmith's half of the salvage link with Neon Undertow: the game's screwdriver also takes apart a loose
    /// gun attachment (any WEAPON_MOD_TAG item, from any mod), like it does guns (GunHelper.DisassembleWeapon) and machines
    /// (ToolDirectory.CreateScrewdriver). Neon's own salvage (WorkshopCatalogue) leaves gun parts to this mod.
    /// Yield: about 40% of the attachment's value (YIELD), rounded down, capped at 67% (MAX_YIELD), in gun parts (25),
    /// electronics (33; sights, lasers and the ammo counter only) and scrap metal (10). Salvage always loses value, so
    /// printing then salvaging cannot create material. An attachment worth under 25 (MIN_ONE_SCRAP_VALUE) gives nothing
    /// and is refused.</summary>
    internal static class Salvage
    {
        public const double YIELD = 0.40;
        public const double MAX_YIELD = 0.67;
        private const int PART = 25, ELECTRONIC = 33, SCRAP = 10;
        private const long MIN_ONE_SCRAP_VALUE = 25;

        private static readonly HashSet<string> Electronic = new HashSet<string>
        {
            "rds", "laser", "laser2", "ammo_display", "sight_ar_reflex",
        };

        public static bool CanSalvage(GameItem tool, GameItem target) =>
            target != null && target.IsTag(GunModHelper.WEAPON_MOD_TAG)
            && GeneralHelper.IsItemOwned(target)
            && target.parentInventory is GameGridInventory
            && GraphUtils.FindParentType<GameItem>(target, i => i.IsTag("ADV_GUN_TAG"), null) == null   // not mounted on a gun
            && !LockHelper.IsCurrentlyLocked(target)
            && Yield(target).Count > 0;

        public static List<(string id, int count)> Yield(GameItem item)
        {
            var list = new List<(string, int)>();
            long value = item.unitValue;
            double budget = value * YIELD;
            int total = 0;
            if (Electronic.Contains(item.identifier) && budget >= ELECTRONIC)
            {
                list.Add(("common_electronic", 1));
                budget -= ELECTRONIC;
                total += ELECTRONIC;
            }
            int parts = Math.Max(0, (int)(budget / PART));
            budget -= parts * PART;
            int scrap = (int)Math.Floor(Math.Max(0, budget) / SCRAP);
            if (list.Count == 0 && parts == 0 && scrap == 0 && value >= MIN_ONE_SCRAP_VALUE) scrap = 1;
            total += parts * PART + scrap * SCRAP;
            while (scrap > 0 && total > value * MAX_YIELD) { scrap--; total -= SCRAP; }
            if (parts > 0) list.Add(("gun_part", parts));
            if (scrap > 0) list.Add(("scrap_metal", scrap));
            return list;
        }

        public static void Use(GameItem tool, GameItem target)
        {
            if (!CanSalvage(tool, target)) return;
            GameInventory inventory = target.parentInventory;
            List<(string id, int count)> yield = Yield(target);
            if (target.unitCount > 1) target.SetAmount(target.unitCount - 1);
            else target.Destroy();
            foreach (var (id, count) in yield)
            {
                for (int i = 0; i < count; i++) GraphUtils.EmporiumTryAdd(inventory, Gsx.Make(id));
            }
            AudioManager.Instance?.Play2("modding1");   // the game's gun repair sound, like Workshop.Disassemble
        }
    }

    /// <summary>Adds the attachment target to every screwdriver the game makes. The game ORs a tool's target predicates
    /// and calls every action; ours only acts on attachments.</summary>
    [HarmonyPatch(typeof(ToolDirectory), "CreateScrewdriver")]
    internal static class ScrewdriverSalvagePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(ScrewdriverSalvagePatch));

        private static void Postfix(GameItem __result)
        {
            try
            {
                if (__result == null) return;
                __result.mayThisTargetItemFunc += Salvage.CanSalvage;
                __result.canThisTargetItemFunc += Salvage.CanSalvage;
                __result.onThisTargetItemFunc += Salvage.Use;
                __result.shortDescription += "\n" + Gsx.L("salvage_screwdriver_desc");
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(ScrewdriverSalvagePatch), e);
            }
        }
    }
}
