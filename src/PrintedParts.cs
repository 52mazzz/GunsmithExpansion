using System;

namespace GunsmithExpansion
{
    /// <summary>Printed gun parts, 3 from one spool of filament (chip in Printing.Plastic). Built like the game's gun part
    /// (MaterialDirectory.GunPart, GunHelper.TryRepairGun) but only for plastic guns (Guns.IsPlastic) up to Good; never
    /// finishes a carcass. Value 12 like a spool.</summary>
    internal static class PrintedParts
    {
        public const string ID = "gsx_printed_part";
        public const long VALUE = 12;
        public const int COUNT = 3;

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(ID, Create);

        private static GameItem Create()
        {
            GameItem part = ItemDirectory.CreateEmptyItem(ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ID);
            part.name = Gsx.L(ID + "_name");
            part.shortDescription = Gsx.L(ID + "_desc");
            part.flavorText = Gsx.L(ID + "_flavor");
            part.unitValue = VALUE;
            part.SetGameItemType("MATERIAL");
            part.EnableManufacturer("spacer");
            AudioHelper.InitTinyMetal(part);
            part.maySelectSlotItemFunc = (_, _, _) => true;
            part.canSelectSlotItemFunc = (_, _, _) => true;
            part.EnableTag("CAN_USE_ON_NON_OWNED_TAG");   // service guns are not the player's
            part.mayThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(part.mayThisTargetItemFunc, (Func<GameItem, GameItem, bool>)CanRepair);
            part.canThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(part.canThisTargetItemFunc, (Func<GameItem, GameItem, bool>)CanRepair);
            part.onThisTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(part.onThisTargetItemFunc, (Action<GameItem, GameItem>)Repair);
            return part;
        }

        /// <summary>The game's rule (MaterialDirectory.CanRepairWithPart), plus: plastic gun, worse than Good.</summary>
        private static bool CanRepair(GameItem part, GameItem gun)
        {
            if (gun == null || !gun.IsTag("ADV_GUN_TAG") || !Guns.IsPlastic(gun.identifier) || !GunHelper.CanRepair(gun)) return false;
            if (GunFrameHelper.GetCondition(gun) <= ItemFeatureList.EquipmentCondition.Good) return false;   // New, Excellent, Good
            if (!GeneralHelper.IsItemOwned(part)) return false;
            return GeneralHelper.IsItemOwned(gun) || GunHelper.IsServiceGun(gun);
        }

        private static void Repair(GameItem part, GameItem gun)
        {
            if (GunHelper.IsServiceGun(gun)) GunHelper.RepairServiceGun(gun, part);
            else GunHelper.TryRepairGun(gun, part);
        }
    }
}
