using System;

namespace GunsmithExpansion
{
    /// <summary>
    /// Starch bioplastic: the filament die, dropped on a dry liquid container holding starch and a little acid
    /// (blended nutrifruit, the game's acid, dried in the evaporator), turns them into 3D printing filament.
    /// Only our own item carries code. The container keeps the game's liquids: two parts go down, like the game's
    /// reactions do it (ChemicalHelper.Handle*: ModifyTag on the part, then WaterFeatureHelper.OnLiquidChanged).
    /// No game machine gets a recipe: a chem finisher recipe would leave its id in a save without the mod.
    /// </summary>
    internal static class ChemFilament
    {
        public const string DIE = "gsx_filament_die";
        public const long DIE_VALUE = 100;

        public const string STARCH = "starch";
        public const string ACID = "acid";
        public const string FILAMENT = "printer_plastic";

        // Per filament, in the game's liquid unit (1000 = 1 ml).
        public const int STARCH_PER_FILAMENT = 25000;
        public const int ACID_PER_FILAMENT = 2000;

        public static void RegisterItems(ModItemDirectory dir) => dir.Add(DIE, CreateDie);

        public static void Register() => ModHook.OnCreateTooltipLate += AddContainerLine;
        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddContainerLine;

        private static GameItem CreateDie()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(DIE).SetSpriteAndShapeFromMod(Gsx.MOD_ID, DIE);
            item.name = Gsx.L(DIE + "_name");
            item.shortDescription = Gsx.L(DIE + "_desc");
            item.SetValue(DIE_VALUE);
            item.SetGameItemType("TOOL");
            // Same wiring as the game's soluble items (ChemicalHelper.InitChemItem): owned die on an owned container.
            item.maySelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.canSelectSlotItemFunc = (GameItem s, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(s);
            item.mayThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.mayThisTargetItemFunc, (Func<GameItem, GameItem, bool>)IsContainer);
            item.canThisTargetItemFunc = (Func<GameItem, GameItem, bool>)Delegate.Combine(item.canThisTargetItemFunc, (Func<GameItem, GameItem, bool>)CanMake);
            item.onThisTargetItemFunc = (Action<GameItem, GameItem>)Delegate.Combine(item.onThisTargetItemFunc, (Action<GameItem, GameItem>)Make);
            return item;
        }

        private static bool IsContainer(GameItem die, GameItem target) =>
            die != null && target != null && die.identifier == DIE && Usable(target) && GeneralHelper.IsItemOwned(die);

        // Wine bottles refuse other items (WineHelper.CanFillBottle); not owned: the game hides what is inside.
        private static bool Usable(GameItem container) =>
            container.IsTag("LIQUID_CONTAINER_TAG") && !container.IsTag("WINE_CONTAINER_TAG") && GeneralHelper.IsItemOwned(container);

        private static bool CanMake(GameItem die, GameItem target)
        {
            try { return IsContainer(die, target) && Batch(target) > 0; }
            catch (Exception e) { PatchGuard.Fail("ChemFilament.CanMake", e); return false; }
        }

        private static int Part(GameItem container, string liquid) =>
            container.GetTagReadonly(Liquid.GetCurrentPartFromId(liquid)).GetInt();

        /// <summary>Filaments the container can give now: 0 while wet (the game's own test) or short of starch or acid.</summary>
        public static int Batch(GameItem container)
        {
            if (container == null || WaterHelper.IsWet(container)) return 0;
            return Math.Min(Part(container, STARCH) / STARCH_PER_FILAMENT, Part(container, ACID) / ACID_PER_FILAMENT);
        }

        private static void Make(GameItem die, GameItem target)
        {
            try
            {
                if (!IsContainer(die, target)) return;
                int batch = Batch(target);
                int made = 0;
                while (made < batch && Fits(die))
                {
                    GraphUtils.EmporiumTryAdd(die.parentInventory, Gsx.Make(FILAMENT));
                    made++;
                }
                if (made > 0) Take(target, made);
            }
            catch (Exception e) { PatchGuard.Fail("ChemFilament.Make", e); }
        }

        /// <summary>One filament has a place: the inventories EmporiumTryAdd tries, so nothing is destroyed.</summary>
        private static bool Fits(GameItem die)
        {
            GameItem probe = Gsx.Make(FILAMENT);
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                return Accepts(die.parentInventory, probe) || (store != null && (Accepts(store.backInvinvElement, probe)
                    || Accepts(store.invElement, probe) || Accepts(store.showcaseElement, probe) || Accepts(store.frontInvinvElement, probe)));
            }
            finally { probe?.Destroy(); }   // never placed: no "unplaced items" line in the log
        }

        private static bool Accepts(GraphNodeStorage node, GameItem item) => node != null && GraphUtils.CanAccept(node, item);

        private static void Take(GameItem container, int filaments)
        {
            Lower(container, STARCH, filaments * STARCH_PER_FILAMENT);
            Lower(container, ACID, filaments * ACID_PER_FILAMENT);
            if (WaterHelper.IsEmpty(container)) WaterFeatureHelper.OnLiquidContainerPourOutOf(container);
            else if (WaterFeatureHelper.GetWaterFeature(container) is ItemFeature feature) WaterFeatureHelper.OnLiquidChanged(container, feature.IsExposed());
            else WaterFeatureHelper.UpdateWaterFeature(container, isExpose: false);
            SpriteHelper.UpdateWaterContainerSprite(container);
        }

        private static void Lower(GameItem container, string liquid, int amount)
        {
            int left = Math.Max(0, Part(container, liquid) - amount);
            container.ModifyTag(Liquid.GetCurrentPartFromId(liquid), state => state.Enable().SetInt(left), skipValidate: true);
        }

        /// <summary>On a container with enough starch for one filament: what the die would do with it.</summary>
        private static void AddContainerLine(RichTextBuilder builder, GameItem item)
        {
            try
            {
                if (builder == null || item == null || !Usable(item)) return;
                int starch = Part(item, STARCH) / STARCH_PER_FILAMENT;
                if (starch <= 0) return;
                string line;
                if (WaterHelper.IsWet(item)) line = Gsx.L("gsx_filament_die_wet", starch);
                else if (Part(item, ACID) < ACID_PER_FILAMENT) line = Gsx.L("gsx_filament_die_acid", starch);
                else line = Gsx.L("gsx_filament_die_ready", Batch(item));
                builder.AddLine(line, color: RenderHandler.ColorPalette.LightCyan);
            }
            catch (Exception e) { PatchGuard.Fail("ChemFilament.AddContainerLine", e); }
        }
    }
}
