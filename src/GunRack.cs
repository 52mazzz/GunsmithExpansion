using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>Gun Locker (id gsx_gun_rack, from its earlier name Gun Rack): one gun per slot, like the game's toolbox
    /// stores tools (ToolboxHelper.CreateToolboxWindow), four guns, 4x2 slots that grow to the gun. Only the store's
    /// own guns (GunHelper.IsSelfDefenceGun), never a client's service-order gun (SERVICE_GUN_TAG).
    /// Typed WEAPON while it holds a gun, like the Ammo Case with its rounds: the display case counts its guns
    /// (PlayerStore.GetTypesByValue) and a weapon buyer may buy it whole if he wants every gun inside
    /// (GunRackSalePatch). It never locks: a search sees the guns and contraband inside counts.
    /// Gun orders still want the gun itself on the back counter (GunOrderData.ResolveOrderGun).
    /// Slots are saved by order (SaveManager): never change their number or order. A gun is drawn behind the glass
    /// like the bottles in MachineWineRack: the slot hands the locker a sprite (parentItemSpriteModifierForItemFunc),
    /// one picture per slot at (0, 0), gsx_gun_rack_view_N.</summary>
    internal static class GunRack
    {
        public const string ID = "gsx_gun_rack";
        public const int SLOTS = 4;
        public const long VALUE = 120;
        public const int PRICE = 170;   // at Vex: 1.4x the value, like the other gear

        private const string WEAPON = "WEAPON";
        private const string VIEW = "gsx_gun_rack_view_";

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ID, Create);
        }

        private static GameItem Create()
        {
            var slots = new List<GameSlotInventory>();
            var panels = new List<MachineryPanel>();
            for (int i = 0; i < SLOTS; i++)
            {
                // 4x2 when empty: a drop lands only if the gun's centre is over the slot, and a 2x2 slot missed
                // pistols with a suppressor. It grows to the gun once filled.
                var slot = new GameSlotInventory(4, 2);
                int priority = SLOTS - i;   // fill from the first slot, like the toolbox
                slot.slotPriorityFunc = (_, _, _) => 5 + priority;
                slot.mayInventoryAddItemFunc = (gun, _) =>
                    GeneralHelper.IsItemOwned(gun) && GunHelper.IsSelfDefenceGun(gun) && !GunHelper.IsServiceGun(gun);
                int cradle = i;
                slot.parentItemSpriteModifierForItemFunc = (_, _, _, _, _, _) => GunInCradle(cradle);
                slots.Add(slot);
                panels.Add(MachineHelper.Panel(Gsx.L("gsx_gun_rack_slot", i + 1), slot, "slot" + i));
            }
            PixelWindow window = MachineHelper.CreateMachineryWindow(true, panels.ToArray());
            ((MachineryPanelRow)window.childElement).SetColumns(2);

            GameItem rack = ItemDirectory.CreateEmptyItem(ID).SetContentWindow(window).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ID);
            rack.name = Gsx.L(ID + "_name");
            rack.shortDescription = Gsx.L(ID + "_desc", SLOTS);
            rack.flavorText = Gsx.L(ID + "_flavor");
            rack.EnableManufacturer("spacer");
            rack.unitValue = VALUE;
            rack.EnableTag("CONTAINER_TAG");
            ContainerHelper.AddContainerTooltipTag(rack);
            window.SetTitle(rack.name);
            foreach (GameSlotInventory slot in slots)
            {
                // Also run when a save puts the guns back (GameInventory.UncheckedAccept).
                slot.onSlotAddItemEndFunc += (_, _, _) => Refresh(rack, slots);
                slot.onSlotRemoveItemEndFunc += (_, _, _) => Refresh(rack, slots);
            }
            PermitMarkup.Watch(rack, slots.ToArray());
            return rack;
        }

        private static List<ItemSpriteModifier> GunInCradle(int cradle)
        {
            Sprite sprite = Overlays.ModSprite(VIEW + cradle);
            return sprite == null ? null : new List<ItemSpriteModifier> { new ItemSpriteModifier(sprite, Vector2.zero) };
        }

        private static void Refresh(GameItem rack, List<GameSlotInventory> slots)
        {
            if (slots.Any(slot => slot.childItems.Count > 0))
            {
                rack.SetGameItemType(WEAPON);
            }
            else
            {
                rack.RemoveGameItemType(WEAPON);
            }
        }
    }

    /// <summary>The game refuses a container if the client wouldn't buy everything inside, down to each gun's
    /// magazine and rounds (guns themselves skip that, ADV_GUN_TAG). Judge the locker by its guns instead.</summary>
    [HarmonyLib.HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem))]
    internal static class GunRackSalePatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(GunRackSalePatch));

        private static void Postfix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
        {
            try
            {
                if (!__result || ignoreContents || gameItem?.identifier != GunRack.ID || LockHelper.IsCurrentlyLocked(gameItem)) return;
                if (__instance.IsClientRefusingItem(gameItem, true)) return;
                var row = gameItem.contentWindow?.childElement as MachineryPanelRow;
                for (int i = 0; i < GunRack.SLOTS; i++)
                {
                    List<GameItem> guns = PrinterCycle.Inv<GameSlotInventory>(row, "slot" + i)?.childItems;
                    if (guns != null && guns.Any(gun => !__instance.IsClientBuyingThisItem(gun))) return;
                }
                __result = false;
            }
            catch (System.Exception e) { PatchGuard.Fail(nameof(GunRackSalePatch), e); }
        }
    }
}
