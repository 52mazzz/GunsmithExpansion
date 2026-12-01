using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>Printer chips for the game's attachments and guns that have none. They print the game's own items by id;
    /// no game item or factory is touched. Guns: a CNC chip prints a carcass of ours, and the game's gun part finishes it
    /// into the game's gun (GunFrameHelper.Finish creates DirectoryMaster.Item(id)), like the Nestfire and Ironcraft frames.
    /// Left out: the long SMG barrel (no source in the game), the bottle silencer (made from a bottle), the revolver (an
    /// antique) and the stun gun.</summary>
    internal static class VanillaChips
    {
        public const string PREFIX = "gsx_vchip_";
        public const string FRAME_PREFIX = "gsx_vframe_";

        // attachments
        public const string INTERNAL_SPRINGS = "gsx_vchip_internal_springs";
        public const string TRIGGER_GROUP = "gsx_vchip_trigger_group";
        public const string PISTOL_SWITCH = "gsx_vchip_pistol_switch";
        public const string MATCH_BARREL = "gsx_vchip_match_barrel";
        public const string AMMO_DISPLAY = "gsx_vchip_ammo_display";
        public const string GRIP_GEL = "gsx_vchip_grip_gel";
        public const string SILENCER2 = "gsx_vchip_silencer2";
        public const string COMPENSATOR = "gsx_vchip_compensator";
        public const string LASER2 = "gsx_vchip_laser2";
        public const string MAG_SMG = "gsx_vchip_mag_10mm_smg";
        public const string MAG_SMG_HIGH = "gsx_vchip_mag_10mm_smg_high";
        public const string MAG_SMG_BOX = "gsx_vchip_mag_10mm_smg_box";
        public const string BIPOD = "gsx_vchip_bipod";
        public const string GL = "gsx_vchip_gl";
        public const string GRIP = "gsx_vchip_grip";
        public const string STOCK = "gsx_vchip_stock";
        public const string SHORT_STOCK = "gsx_vchip_short_stock";
        // guns (frame chips)
        public const string GLOCK = "gsx_vchip_glock_receiver";
        public const string SMG = "gsx_vchip_smg";
        public const string SHOTGUN = "gsx_vchip_shotgun";

        private sealed class Mod
        {
            public string item;          // the game's attachment
            public (string id, int count)[] input;
            public int progress, count, value;
            public bool metal;
        }

        private sealed class Gun
        {
            public string gun;           // the game's gun
            public (string id, int count)[] input;
            public int progress, chipValue, frameValue, contraband;
        }

        // One print a night: at least 2 pieces a print, like the game's chips (silencer and sight 2, springs 4), output
        // worth 2.5-3.5x its material (scrap 10, filament 12, electronic 33, ingot 50), all of it in the 9x6 input grid.
        // Chips 200-500; printed gear costs a chip, the material and printer nights; sellers stay cheaper per piece.
        private static readonly Mod[] Mods =
        {
            new Mod { item = "internal_springs", input = new[] { ("scrap_metal", 3) }, progress = 24, count = 2, value = 200 },
            new Mod { item = "trigger_group", input = new[] { ("scrap_metal", 4) }, progress = 24, count = 2, value = 250 },
            // An auto sear: metal only, and not before contract II.
            new Mod { item = "pistol_switch", input = new[] { ("scrap_metal", 3) }, progress = 24, count = 2, value = 250, metal = true },
            new Mod { item = "match_barrel", input = new[] { ("metal_ingot", 1) }, progress = 36, count = 2, value = 350, metal = true },
            new Mod { item = "ammo_display", input = new[] { ("common_electronic", 1), ("printer_plastic", 1) }, progress = 30, count = 2, value = 350 },
            new Mod { item = "grip_gel", input = new[] { ("printer_plastic", 4) }, progress = 30, count = 2, value = 300 },
            new Mod { item = "silencer2", input = new[] { ("metal_ingot", 1), ("scrap_metal", 2) }, progress = 36, count = 2, value = 400, metal = true },
            new Mod { item = "compensator", input = new[] { ("scrap_metal", 4) }, progress = 24, count = 2, value = 300, metal = true },
            new Mod { item = "laser2", input = new[] { ("scrap_metal", 1), ("common_electronic", 2) }, progress = 36, count = 2, value = 400 },
            new Mod { item = "mag_10mm_smg", input = new[] { ("scrap_metal", 4) }, progress = 36, count = 2, value = 300, metal = true },
            new Mod { item = "mag_10mm_smg_high", input = new[] { ("metal_ingot", 1) }, progress = 48, count = 2, value = 350, metal = true },
            new Mod { item = "mag_10mm_smg_box", input = new[] { ("metal_ingot", 1), ("scrap_metal", 1) }, progress = 60, count = 2, value = 400, metal = true },
            new Mod { item = "bipod", input = new[] { ("scrap_metal", 3) }, progress = 24, count = 2, value = 250 },
            new Mod { item = "gl", input = new[] { ("metal_ingot", 2), ("scrap_metal", 2) }, progress = 60, count = 2, value = 500, metal = true },
            new Mod { item = "grip", input = new[] { ("printer_plastic", 2) }, progress = 24, count = 2, value = 250 },
            new Mod { item = "stock", input = new[] { ("printer_plastic", 1), ("scrap_metal", 2) }, progress = 30, count = 2, value = 250 },
            new Mod { item = "short_stock", input = new[] { ("printer_plastic", 2) }, progress = 30, count = 2, value = 250 },
        };

        // Frames about 60% of the gun like the game's (Nestfire 70 / 120, Ironcraft 100 / 160); chips about 2.5-2.7x the gun
        // (game: 2.8-2.9x). Gun 1.8-2.1x its material with the gun part (25); more nights than the Ironcraft (3).
        private static readonly Gun[] GunSpecs =
        {
            // Polymer frame, steel slide.
            new Gun { gun = "glock_receiver", input = new[] { ("metal_ingot", 1), ("printer_plastic", 3) }, progress = 70, chipValue = 500, frameValue = 120, contraband = 2 },
            new Gun { gun = "smg", input = new[] { ("metal_ingot", 2), ("scrap_metal", 1) }, progress = 100, chipValue = 750, frameValue = 170, contraband = 3 },
            new Gun { gun = "shotgun", input = new[] { ("metal_ingot", 3) }, progress = 110, chipValue = 850, frameValue = 190, contraband = 3 },
        };

        public static IEnumerable<string> ChipIds()
        {
            foreach (Mod m in Mods) yield return PREFIX + m.item;
            foreach (Gun g in GunSpecs) yield return PREFIX + g.gun;
        }

        public static IEnumerable<string> FrameIds()
        {
            foreach (Gun g in GunSpecs) yield return FRAME_PREFIX + g.gun;
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            foreach (Mod m in Mods)
            {
                Mod spec = m;
                dir.Add(PREFIX + spec.item, () => ModChip(spec));
            }
            foreach (Gun g in GunSpecs)
            {
                Gun spec = g;
                dir.Add(FRAME_PREFIX + spec.gun, () => Frame(spec));
                dir.Add(PREFIX + spec.gun, () => FrameChip(spec));
            }
        }

        // the game ends some names with a full stop ("Sentinel Mk. III.", in Chinese too): not in the middle of ours
        private static string GameName(string id) => LocHelper.GetLocalizedItem("item_" + id + "_name").TrimEnd('.', '。');

        private static void SetInput(GameItem chip, (string id, int count)[] input)
        {
            if (input.Length >= 2)
            {
                MachineProgressHelper.SetDualAdditionalRequiredItem(chip, (input[0].id, input[0].count), (input[1].id, input[1].count));
            }
            else
            {
                MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, input[0].id, input[0].count);
            }
        }

        private static GameItem ModChip(Mod spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(PREFIX + spec.item)
                .SetSpriteAndShape("Items/items_tool", spec.metal ? "printer_chip4" : "printer_chip2");
            chip.name = spec.count > 1
                ? Gsx.L("attachment_chip_count_name", GameName(spec.item), spec.count)
                : Gsx.L("attachment_chip_name", GameName(spec.item));
            chip.shortDescription = LocHelper.GetLocalizedItem("item_printer_chip_desc");
            chip.unitValue = spec.value;
            chip.EnableTag("PRINTER_CHIP_TAG");
            SetInput(chip, spec.input);
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, spec.item, useDefaultTooltip: true, spec.count,
                spec.metal ? Printing.METAL_MODULE_TAG : null);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }

        /// <summary>Printed carcass of a game gun: a gun part on it makes the game's gun (new, with the print quality).</summary>
        private static GameItem Frame(Gun spec)
        {
            string id = FRAME_PREFIX + spec.gun;
            GameItem frame = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            frame.name = Gsx.L("frame_name", GameName(spec.gun));
            frame.SetValue(spec.frameValue);
            GunFrameHelper.InitFrame(frame, spec.gun, spec.contraband);   // also the game's "add a gun part" description
            return frame;
        }

        private static GameItem FrameChip(Gun spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(PREFIX + spec.gun).SetSpriteAndShape("Items/items_tool", "printer_chip_pistol");
            chip.name = Gsx.L("chip_frame_name", GameName(spec.gun));
            var parts = new List<string>();
            foreach (var (id, count) in spec.input) parts.Add(Gsx.Mat(id, count));
            chip.shortDescription = Gsx.L("chip_frame_desc", GameName(spec.gun), string.Join(", ", parts));
            chip.unitValue = spec.chipValue;
            chip.EnableTag("PRINTER_CHIP_TAG");
            chip.EnableTag("PRINTER_FRAME_CHIP_TAG");
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, FRAME_PREFIX + spec.gun, useDefaultTooltip: true, 1, Printing.METAL_MODULE_TAG);
            MachineProgressHelper.AddRequiredMachineTag(chip, "CNC Module");
            SetInput(chip, spec.input);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }
    }
}
