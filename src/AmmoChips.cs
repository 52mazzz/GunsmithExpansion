using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Presses for special rounds. These presses print the game's armor-piercing and less-lethal
    /// .22 / 10mm rounds by id (the game's own route is the ammo press). Two contraband rounds of the mod: 10mm subsonic (contraband 2)
    /// and 12 gauge flechette (contraband 3); a gun permit of the same level covers them like the game's rounds
    /// (PermitHelper.OnNewItemCreated: FIREARM and AMMUNITION of that exact level). Outlets are the game's: ammo buyers,
    /// the buyer who stays after a delivered order (same caliber), and the contraband markup when sold uncovered.</summary>
    internal static class AmmoChips
    {
        public const string SUBSONIC_10 = "gsx_ammo_10_subsonic";
        public const string FLECHETTE_12 = "gsx_ammo_12_flechette";

        public const string PRESS_22_NL = "gsx_press_22_nl";
        public const string PRESS_10_NL = "gsx_press_10_nl";
        public const string PRESS_22_AP = "gsx_press_22_ap";
        public const string PRESS_10_AP = "gsx_press_10_ap";
        public const string PRESS_10_SUBSONIC = "gsx_press_10_subsonic";
        public const string PRESS_12_FLECHETTE = "gsx_press_12_flechette";

        private sealed class Spec
        {
            public string id, output;
            public (string id, int count)[] input;
            public int count, progress, value;
            public bool metal;
        }

        // Output 2.5-3.5x its material (scrap 10, filament 12, ingot 50), profit per base cycle (speed 24) about +25 to
        // +34, like the reloading presses (+26). A hardened core (AP, flechettes) costs an ingot and an extra night.
        private static readonly Spec[] Presses =
        {
            new Spec { id = PRESS_22_NL, output = "small_pistol_ammo_nl", input = new[] { ("printer_plastic", 1) }, count = 3, progress = 20, value = 220 },
            new Spec { id = PRESS_10_NL, output = "heavy_pistol_ammo_nl", input = new[] { ("printer_plastic", 1), ("scrap_metal", 1) }, count = 3, progress = 30, value = 300, metal = true },
            new Spec { id = PRESS_22_AP, output = "small_pistol_ammo_p", input = new[] { ("metal_ingot", 1) }, count = 5, progress = 50, value = 340, metal = true },
            new Spec { id = PRESS_10_AP, output = "heavy_pistol_ammo_p", input = new[] { ("metal_ingot", 1) }, count = 4, progress = 50, value = 420, metal = true },
            new Spec { id = PRESS_10_SUBSONIC, output = SUBSONIC_10, input = new[] { ("scrap_metal", 4) }, count = 3, progress = 36, value = 420, metal = true },
            new Spec { id = PRESS_12_FLECHETTE, output = FLECHETTE_12, input = new[] { ("metal_ingot", 1), ("printer_plastic", 1) }, count = 3, progress = 60, value = 520, metal = true },
        };

        /// <summary>The Serial Reloading Module adds rounds to these too (Workshop.IsPress).</summary>
        public static bool IsPress(string id) => id != null && Array.Exists(Presses, p => p.id == id);

        public static IEnumerable<string> PressIds()
        {
            foreach (Spec p in Presses) yield return p.id;
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            // Value: the game's 10mm (30) and the mod's 12 gauge (40) + 6 per contraband level above 1, the game's AP gap.
            dir.Add(SUBSONIC_10, () => Round(SUBSONIC_10, 36, 10, "NORMAL_AMMO", 2));
            dir.Add(FLECHETTE_12, () => Round(FLECHETTE_12, 52, 12, "ARMOR_PIERCING_AMMO", 3));
            foreach (Spec p in Presses)
            {
                Spec spec = p;
                dir.Add(spec.id, () => Press(spec));
            }
        }

        private static GameItem Round(string id, long value, int caliber, string ammoType, int contraband)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.flavorText = Gsx.L(id + "_flavor");
            item.EnableManufacturer("spacer");
            item.SetValue(value);
            ContrabandHelper.InitContrabandItem(item, contraband);
            item.SetGameItemType("AMMUNITION");
            item.ModifyTag("GUN_CALIBER_TAG", state => state.Enable().SetInt(caliber));
            item.ModifyTag("AMMO_TYPE_TAG", state => state.Enable().SetString(ammoType));
            return item;
        }

        private static string RoundName(string id) =>
            id.StartsWith("gsx_", StringComparison.Ordinal) ? Gsx.L(id + "_name") : LocHelper.GetLocalizedItem("item_" + id + "_name");

        private static GameItem Press(Spec spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(spec.id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, Workshop.PRESS_CHIP_SPRITE);
            string round = RoundName(spec.output);
            var parts = new List<string>();
            foreach (var (id, count) in spec.input) parts.Add(Gsx.Mat(id, count));
            chip.name = Gsx.L("ammochip_press_name", round);
            chip.shortDescription = Gsx.L(spec.metal ? "ammochip_press_desc_metal" : "ammochip_press_desc", round, string.Join(", ", parts), spec.count);
            chip.unitValue = spec.value;
            chip.EnableTag("PRINTER_CHIP_TAG");
            if (spec.input.Length >= 2)
            {
                MachineProgressHelper.SetDualAdditionalRequiredItem(chip, (spec.input[0].id, spec.input[0].count), (spec.input[1].id, spec.input[1].count));
            }
            else
            {
                MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, spec.input[0].id, spec.input[0].count);
            }
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, spec.output, useDefaultTooltip: true, spec.count,
                spec.metal ? Printing.METAL_MODULE_TAG : null);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }
    }
}
