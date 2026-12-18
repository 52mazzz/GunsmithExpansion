using System;
using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>
    /// Cheap copies of early chips: the permanent chip's recipe with the game's durability (DurabilityHelper, like the
    /// water filters: "Durability: n/N" in the tooltip, value down to a tenth at 0). Each finished print takes one point
    /// (FinishPrintingPatch postfix). At 0 the copy stays, worthless, and needs a machine tag no printer has, so the
    /// game's MachineProgressHelper.CanStart refuses it. Rebalance only compares the single required tag, not this one.
    /// </summary>
    internal static class LimitedChip
    {
        public const string PREFIX = "gsx_limited_";
        /// <summary>Required machine tag of a used-up copy: no printer has it.</summary>
        public const string SPENT_TAG = "GSX_LIMITED_CHIP_SPENT";
        /// <summary>Required machine tag of a copy still in its bag; opening it (double-click) disables the tag.</summary>
        public const string BAGGED_TAG = "GSX_LIMITED_CHIP_BAGGED";
        public const string BAG_SPRITE = "gsx_limited_chip_bag";
        public const string CHIP_SPRITE = "gsx_limited_chip";
        public const int ZERO_VALUE_DIVISOR = 10;
        /// <summary>Vex sells the copies up to this contract (NightShop.HangStock), never at the end game.</summary>
        public const int LAST_TIER = 2;

        private sealed class Spec
        {
            public string chip;   // the permanent chip
            public int uses;
            public long value;
        }

        // Prices and uses: three copies cost a permanent chip.
        private static readonly Spec[] Specs =
        {
            new Spec { chip = Printing.ChipId(Guns.POCKET_PISTOL), uses = 3, value = 100 },
            new Spec { chip = Printing.ChipId(Guns.LL_PISTOL), uses = 3, value = 85 },
            new Spec { chip = Production.AttachmentChipId(GunMods.MATCH_TRIGGER), uses = 4, value = 85 },
        };

        public static string IdOf(string chip) => PREFIX + chip.Substring("gsx_".Length);

        public static bool Is(string id) => id != null && id.StartsWith(PREFIX, StringComparison.Ordinal);

        public static IEnumerable<string> Ids()
        {
            foreach (Spec s in Specs) yield return IdOf(s.chip);
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            foreach (Spec s in Specs)
            {
                Spec spec = s;
                dir.Add(IdOf(spec.chip), () => Create(spec));
            }
        }

        public static void Register()
        {
            MachineProgressHelper.SetMachineTagDisplayName(SPENT_TAG, Gsx.Localized("limited_chip_spent"));
            MachineProgressHelper.SetMachineTagDisplayName(BAGGED_TAG, Gsx.Localized("limited_chip_bagged"));
        }

        /// <summary>The permanent chip's own factory (not DirectoryMaster.Item, which would give it an owner and an id twice), then the copy's parts.</summary>
        private static GameItem Create(Spec spec)
        {
            Func<GameItem> factory = DirectoryMaster.GetFactory<GameItem>(spec.chip);
            GameItem chip = factory?.Invoke();
            if (chip == null) return ItemDirectory.CreateEmptyItem(IdOf(spec.chip));
            chip.name = Gsx.L("limited_chip_name", chip.name);
            chip.shortDescription = Gsx.L("limited_chip_desc");
            chip.unitValue = spec.value;
            DurabilityHelper.InitItemWithDurabilityPricingMode2(chip, spec.uses, (int)(spec.value / ZERO_VALUE_DIVISOR));
            // Sold in a bag: the printer refuses it (CanStart) until it is opened. Tags and sprite are saved, so an
            // opened copy stays open after loading.
            chip.SetSpriteAndShapeFromMod(Gsx.MOD_ID, BAG_SPRITE);
            MachineProgressHelper.AddRequiredMachineTag(chip, BAGGED_TAG);
            ContainerHelper.AddContainerTooltipTag(chip);   // the game's "Double-Click To Open" line
            chip.soundActivate = "OPEN_CASE_PLASTIC1";
            chip.canActivateSlotItemFunc = (c, _, _) => GeneralHelper.IsItemOwned(c) && BaggedTagName(c) != null;
            chip.mayActivateSlotItemFunc = chip.canActivateSlotItemFunc;
            chip.onActivateSlotItemFunc = (c, _, _) => Open(c);
            return chip;
        }

        private static string BaggedTagName(GameItem chip)
        {
            int count = chip.IsTag("PROGRESS_ITEM_REQUIRED_MACHINE_TAG_COUNT") ? chip.GetTagReadonly("PROGRESS_ITEM_REQUIRED_MACHINE_TAG_COUNT").GetInt() : 0;
            for (int i = 0; i < count; i++)
            {
                string tag = "PROGRESS_ITEM_REQUIRED_MACHINE_TAG_" + i;
                if (chip.IsTag(tag) && chip.GetTagReadonly(tag).GetString() == BAGGED_TAG) return tag;
            }
            return null;
        }

        private static void Open(GameItem chip)
        {
            try
            {
                string tag = BaggedTagName(chip);
                if (tag == null) return;
                chip.DisableTag(tag);
                ContainerHelper.RemoveContainerTooltipTag(chip);
                chip.SetSpriteAndShapeFromMod(Gsx.MOD_ID, CHIP_SPRITE);
            }
            catch (Exception e) { PatchGuard.Fail("LimitedChip.Open", e); }
        }

        /// <summary>After the game ended a print (the chip is unlocked again): one point less; at 0 the copy is used up.</summary>
        public static void OnPrinted(GameItem chip)
        {
            try
            {
                if (chip == null || !Is(chip.identifier) || GeneralHelper.IsItemLocked(chip) || !chip.IsTag("DURABILITY_TAG")) return;
                if (chip.FindItemFeatureByID("DURABILITY_TAG") == null) return;
                DurabilityHelper.ChangeDurability(chip, -1);
                if (DurabilityHelper.GetRealDurability(chip) <= 0 && !MachineProgressHelper.GetRequiredMachineTags(chip).Contains(SPENT_TAG))
                    MachineProgressHelper.AddRequiredMachineTag(chip, SPENT_TAG);
            }
            catch (Exception e) { PatchGuard.Fail("LimitedChip.OnPrinted", e); }
        }
    }
}
