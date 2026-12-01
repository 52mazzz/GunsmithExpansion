namespace GunsmithExpansion
{
    /// <summary>3D printing of the mod's guns through the vanilla printer. Metal guns: a CNC chip prints a carcass (Metal
    /// Printing Module + CNC Module) that a gun part finishes into the gun (GunFrameHelper), like the vanilla Nestfire /
    /// Ironcraft frames. Plastic guns: a chip prints the finished gun from filament. The Aurora is a collector's piece
    /// and cannot be printed.</summary>
    internal static class Printing
    {
        public const string METAL_MODULE_TAG = "Metal Printing Module";

        public static string FrameId(string gunId) => gunId + "_frame";
        public static string ChipId(string gunId) => "gsx_chip_" + gunId.Substring("gsx_".Length);

        private sealed class MetalSpec
        {
            public string gun; public long frameValue; public int contraband; public int chipPrice, progress;
            public (string id, int count)[] materials;
        }

        private sealed class PlasticSpec
        {
            public string gun; public int chipPrice, progress, plastic, count;
        }

        private static readonly MetalSpec[] Metal =
        {
            // Ingots only: no scrap to mix in by hand. Rebalance updates saved chips.
            new MetalSpec { gun = Guns.SLUG_GUN, frameValue = 100, contraband = 2, chipPrice = 400, progress = 65,
                            materials = new[] { ("metal_ingot", 1) } },
            new MetalSpec { gun = Guns.SERVICE_10, frameValue = 110, contraband = 2, chipPrice = 500, progress = 70,
                            materials = new[] { ("metal_ingot", 2) } },
            // Pile Driver: 3 ingots (2 alone would make the gun worth 3.2 x its material).
            new MetalSpec { gun = Guns.HAND_CANNON, frameValue = 170, contraband = 3, chipPrice = 750, progress = 90,
                            materials = new[] { ("metal_ingot", 3) } },
            new MetalSpec { gun = Guns.CARBINE, frameValue = 220, contraband = 3, chipPrice = 950, progress = 110,
                            materials = new[] { ("metal_ingot", 3) } },
            // Bulldog (value 360): rank 3 chip, 4 nights.
            new MetalSpec { gun = Guns.SNUB_REVOLVER, frameValue = 150, contraband = 3, chipPrice = 650, progress = 80,
                            materials = new[] { ("metal_ingot", 2) } },
            // Five-Seven: polymer frame from filament, steel from an ingot: 50 + 2 x 12 + gun part 25 = 99 for a gun
            // worth 260 (ratio 2.6, inside the 2-3 range of carcass guns); rank 2 and 3 nights like the Sentinel 10.
            new MetalSpec { gun = Guns.FIVE_SEVEN, frameValue = 115, contraband = 2, chipPrice = 520, progress = 70,
                            materials = new[] { ("metal_ingot", 1), ("printer_plastic", 2) } },
            // High-end guns (RareMaterials.cs): Perfect Purity ingots only (150 each: 50, +200%). Lancet: 2 x 150 + 3
            // electronic parts x 33 + gun part 25 = 424 for a gun worth 1100 (2.6); Stampede: 150 + 7 scrap + 25 = 245 for
            // 720 (2.9); Bastion: 2 x 150 + 25 = 325 for 800 (2.5). Chips 1.8 x the gun like the Longsight's, 6 to 8 nights.
            new MetalSpec { gun = Guns.LANCET, frameValue = 460, contraband = 3, chipPrice = 2000, progress = 180,
                            materials = new[] { ("metal_ingot", 2), ("common_electronic", 3) } },
            new MetalSpec { gun = Guns.STAMPEDE, frameValue = 300, contraband = 3, chipPrice = 1300, progress = 135,
                            materials = new[] { ("metal_ingot", 1), ("scrap_metal", 7) } },
            new MetalSpec { gun = Guns.BASTION, frameValue = 335, contraband = 3, chipPrice = 1450, progress = 145,
                            materials = new[] { ("metal_ingot", 2) } },
        };

        private static readonly PlasticSpec[] Plastic =
        {
            // Value about 3x the filament (12 each), like metal guns over ingots; the vanilla printed pistol is 2 for 40.
            new PlasticSpec { gun = Guns.POCKET_PISTOL, chipPrice = 300, progress = 50, plastic = 3, count = 1 },
            new PlasticSpec { gun = Guns.COMPACT_SMG, chipPrice = 600, progress = 80, plastic = 6, count = 1 },
            // Legal (less-lethal): 3 filaments for a value of 100, against 3 for the Viper (120, contraband 1).
            new PlasticSpec { gun = Guns.LL_PISTOL, chipPrice = 250, progress = 50, plastic = 3, count = 1 },
            // Printed gun parts (PrintedParts.cs), not a gun: 1 spool (12) -> 3 parts (3 x 12), one night: +24 a night
            // like the box cutter chip (+26). Vex, contract I, 1.2 x like the other chips.
            new PlasticSpec { gun = PrintedParts.ID, chipPrice = 210, progress = 20, plastic = 1, count = PrintedParts.COUNT },
        };

        public static void RegisterItems(ModItemDirectory dir)
        {
            foreach (MetalSpec m in Metal)
            {
                MetalSpec spec = m;
                dir.Add(FrameId(spec.gun), () => Frame(spec));
                dir.Add(ChipId(spec.gun), () => MetalChip(spec));
            }
            foreach (PlasticSpec p in Plastic)
            {
                PlasticSpec spec = p;
                dir.Add(ChipId(spec.gun), () => PlasticChip(spec));
            }
        }

        /// <summary>Printed carcass: finished into the gun with a gun part.</summary>
        private static GameItem Frame(MetalSpec spec)
        {
            string id = FrameId(spec.gun);
            GameItem frame = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            frame.name = Gsx.L("frame_name", Gsx.L(spec.gun + "_name"));
            frame.EnableManufacturer("spacer");
            frame.SetValue(spec.frameValue);
            GunFrameHelper.InitFrame(frame, spec.gun, spec.contraband);   // also sets the vanilla "add a gun part" description
            return frame;
        }

        private static GameItem MetalChip(MetalSpec spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(ChipId(spec.gun)).SetSpriteAndShape("Items/items_tool", "printer_chip_pistol");
            chip.name = Gsx.L("chip_frame_name", Gsx.L(spec.gun + "_name"));
            chip.shortDescription = LocHelper.GetLocalizedItem("item_printer_chip_desc");
            chip.unitValue = spec.chipPrice;
            chip.EnableTag("PRINTER_CHIP_TAG");
            chip.EnableTag("PRINTER_FRAME_CHIP_TAG");
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, FrameId(spec.gun), useDefaultTooltip: true, 1, METAL_MODULE_TAG);
            MachineProgressHelper.AddRequiredMachineTag(chip, "CNC Module");
            if (RareMaterials.IsRareGun(spec.gun)) MachineProgressHelper.AddRequiredMachineTag(chip, RareMaterials.PERFECT_TAG);
            if (spec.materials.Length >= 2)
            {
                MachineProgressHelper.SetDualAdditionalRequiredItem(chip, (spec.materials[0].id, spec.materials[0].count), (spec.materials[1].id, spec.materials[1].count));
            }
            else
            {
                MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, spec.materials[0].id, spec.materials[0].count);
            }
            AudioHelper.InitSmallModule(chip);
            return chip;
        }

        private static GameItem PlasticChip(PlasticSpec spec)
        {
            GameItem chip = ItemDirectory.CreateEmptyItem(ChipId(spec.gun)).SetSpriteAndShape("Items/items_tool", "printer_chip_pistol");
            chip.name = spec.count > 1
                ? Gsx.L("attachment_chip_count_name", Gsx.L(spec.gun + "_name"), spec.count)
                : Gsx.L("chip_gun_name", Gsx.L(spec.gun + "_name"));
            chip.shortDescription = LocHelper.GetLocalizedItem("item_printer_chip_desc");
            chip.unitValue = spec.chipPrice;
            chip.EnableTag("PRINTER_CHIP_TAG");
            MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, "printer_plastic", spec.plastic);
            MachineProgressHelper.InitProgressSourceItem(chip, spec.progress, spec.gun, useDefaultTooltip: true, spec.count);
            AudioHelper.InitSmallModule(chip);
            return chip;
        }
    }
}
