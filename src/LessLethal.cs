using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace GunsmithExpansion
{
    /// <summary>
    /// Less-lethal guns (Guns.LL_PISTOL, Guns.RIOT_GUN): not contraband, so they sell without a permit like the game's stun
    /// gun, to the display case's weapon buyers (scavenger, self-defense enthusiast, private security contractor).
    /// The Lethal Conversion Kit (internal part, special slot, these two guns only) gives real firepower and makes them
    /// contraband while fitted (1 for the pistol, 2 for the riot gun). Taking it out does not undo that: a converted gun
    /// keeps CONVERTED_TAG and stays contraband. The game's guns never load ammunition, so "rubber rounds only" is just
    /// low firepower. An unconverted less-lethal gun fills only the mod's training orders (Workshop.TrainingOrder), never
    /// another gun order (GunOrderData.IsAccepted), even one with no firepower minimum; service orders for them ask for a
    /// converted gun.
    /// </summary>
    internal static class LessLethal
    {
        public const string KIT = "gsx_conversion_kit";
        public const long KIT_VALUE = 90;

        // Kit stats: +75% base firepower and +8 flat, -10% reliability. Pistol (base 7) in good condition: 20, the Nestfire's
        // firepower (rank 1); riot gun (base 8): 22, a weak rank 2 gun (the Blunderpipe has 38).
        private const int KIT_FIREPOWER_PERCENT = 75;
        private const int KIT_FIREPOWER_FLAT = 8;
        private const int KIT_RELIABILITY_PERCENT = -10;
        private const int KIT_RELIABILITY_FLAT = -3;

        /// <summary>Extra firepower a conversion order asks for: one under the kit's +13 (vanilla needs "more than").</summary>
        private const int CONVERSION_FIREPOWER_STEP = 10;

        private static readonly Dictionary<string, int> ConvertedLevel = new Dictionary<string, int>
        {
            { Guns.LL_PISTOL, 1 },
            { Guns.RIOT_GUN, 2 },
        };

        public static readonly string[] GUNS = { Guns.LL_PISTOL, Guns.RIOT_GUN };

        public static bool IsLessLethal(string id) => id != null && ConvertedLevel.ContainsKey(id);

        /// <summary>GunOrderData.serviceGunId is private: read by name with an explicit type (AccessTools.Field).</summary>
        private static readonly System.Reflection.FieldInfo ServiceGunIdField = AccessTools.Field(typeof(GunOrderData), "serviceGunId");

        public static bool IsConversionOrder(GunOrderData order) =>
            order != null && order.isServiceOrder && ServiceGunIdField != null && IsLessLethal(ServiceGunIdField.GetValue(order) as string);

        public static string ServiceGunId(GunOrderData order) => ServiceGunIdField?.GetValue(order) as string;

        public static bool HasKit(GameItem gun) =>
            gun != null && GraphUtils.FindAllChildrenType<GameItem>(gun).Any(part => part.identifier == KIT);

        public static bool IsUnconverted(GameItem gun) => gun != null && IsLessLethal(gun.identifier) && !HasKit(gun);

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(KIT, CreateKit);
        }

        // The kit is contraband 1 like .22 rounds, but permits cover only FIREARM and AMMUNITION items
        // (PermitHelper.IsCoveredType). No ModHook fires when a permit is granted or revoked, so the kits follow at the
        // shutter (StoreShutterButton.HandlePermit), at load and when one is made; a revoked permit stops covering them
        // at the next opening.
        private static bool inGame;

        public static void Register()
        {
            ModHook.OnGameLoadedLate += SyncKits;
            ModHook.OnShutterOpenedLate += SyncKits;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= SyncKits;
            ModHook.OnShutterOpenedLate -= SyncKits;
        }

        private static bool KitCovered() =>
            PlayerStore.Instance?.ActivePermits != null && PermitHelper.HavePermit("FIREARM", 1);

        private static void SyncKits()
        {
            inGame = true;
            if (EmporiumEntry.Instance == null) return;
            bool covered = KitCovered();
            int n = 0;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
            {
                if (item.identifier == KIT && ApplyPermit(item, covered)) n++;
            }
            if (n > 0) Gsx.Log.Log("Conversion kits: " + n + (covered ? " covered by the gun permit I." : " contraband again (no gun permit I)."));
        }

        private static bool ApplyPermit(GameItem kit, bool covered)
        {
            if (covered && kit.IsTag(ContrabandHelper.CONTRABAND_ITEM_TAG))
            {
                PermitHelper.SetRestrictedClass(kit);
                ContrabandHelper.RemoveContrabandStatus(kit);
                return true;
            }
            if (!covered && kit.IsGameItemType("RESTRICTED_1"))
            {
                PermitHelper.RemoveRestrictedClass(kit);
                return true;
            }
            return false;
        }

        private static GameItem CreateKit()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(KIT).SetSpriteAndShapeFromMod(Gsx.MOD_ID, KIT);
            item.name = Gsx.L(KIT + "_name");
            item.shortDescription = Gsx.L(KIT + "_desc");
            item.unitValue = KIT_VALUE;
            GunModHelper.InitGunModSpecial(item);
            GunModHelper.InitGunMod(item, firepower: KIT_FIREPOWER_PERCENT, reliability: KIT_RELIABILITY_PERCENT);
            GunModHelper.InitGunModBaseStats(item, firepower: KIT_FIREPOWER_FLAT, reliability: KIT_RELIABILITY_FLAT);
            GunModHelper.AllowOnlyWeapon(GUNS, item);
            AttachmentInfo.Restrict(KIT, GUNS);
            // Parts that turn a legal gun into a lethal one: low level contraband, like .22 rounds.
            ContrabandHelper.InitContrabandItem(item, 1);
            if (inGame) ApplyPermit(item, KitCovered());   // never before a game: PlayerStore.Instance would build a store
            Overlays.InitAttachment(item);   // an internal part: nothing is drawn on the gun
            return item;
        }

        /// <summary>The gun becomes contraband while a kit is in a slot. Also run when a save reloads the kit.</summary>
        public static void WireConversion(GameItem gun, List<GameSlotInventory> slots)
        {
            foreach (GameSlotInventory slot in slots)
            {
                slot.onSlotAddItemEndFunc += (_, _, _) => Refresh(gun, slots);
                slot.onSlotRemoveItemEndFunc += (_, _, _) => Refresh(gun, slots);
            }
        }

        /// <summary>Set the first time a kit is fitted and never removed: the conversion leaves traces, so the gun stays
        /// contraband without its kit. A tag lives in GameItem.state, which the save keeps (SaveManager.EncodeNode).</summary>
        public const string CONVERTED_TAG = "GSX_LETHAL_CONVERTED_TAG";

        public static bool WasConverted(GameItem gun) => gun != null && gun.IsTag(CONVERTED_TAG);

        private static void Refresh(GameItem gun, List<GameSlotInventory> slots)
        {
            if (slots.Any(slot => slot.childItems.Any(part => part.identifier == KIT)))
            {
                gun.EnableTag(CONVERTED_TAG);
            }
            if (WasConverted(gun))
            {
                ContrabandHelper.InitContrabandItem(gun, ConvertedLevel[gun.identifier]);
                if (PlayerStore.Instance != null) PermitHelper.OnNewItemCreated(gun);
            }
            else
            {
                ContrabandHelper.RemoveContrabandStatus(gun);
            }
        }

        public static string OrderRow(GunOrderData order, GameItem gun, out bool met)
        {
            met = false;
            if (IsConversionOrder(order))
            {
                met = HasKit(gun);
                return Gsx.L("order_row_conversion");
            }
            if (Workshop.IsTrainingOrder(order))
            {
                met = IsUnconverted(gun);
                return Gsx.L("order_row_training");
            }
            if (!order.isServiceOrder && IsUnconverted(gun))
            {
                return Gsx.L("order_row_lethal");
            }
            return null;
        }

        /// <summary>Conversion order: real firepower plus the kit itself (an overpressure kit keeps rubber rounds).</summary>
        public static void MakeConversionOrder(GunOrderData order, GameItem gun)
        {
            int firepower = gun.GetTagReadonly("GUN_CURRENT_FIREPOWER_TAG").GetInt();
            order.mandatoryRequirements.Clear();
            order.mandatoryRequirements.Add(new GunOrderRequirement
            {
                id = "GUN_CURRENT_FIREPOWER_TAG", value = firepower + CONVERSION_FIREPOWER_STEP - 1, isMustBeLargerThan = true,
            });
            order.bonusRequirements.RemoveAll(req => req.id == "GUN_CURRENT_FIREPOWER_TAG");
        }
    }

    /// <summary>Gun orders refuse an unconverted less-lethal gun; conversion orders want the kit.</summary>
    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.IsAccepted), new System.Type[0])]
    internal static class LessLethalOrderPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(LessLethalOrderPatch));

        private static void Postfix(GunOrderData __instance, ref bool __result)
        {
            try
            {
                if (!__result) return;
                GameItem gun = GunOrderData.ResolveOrderGun();
                try
                {
                    if (Patron.Refuses(__instance, gun)) { __result = false; return; }   // his order only
                }
                catch (System.Exception e)
                {
                    PatchGuard.Fail(nameof(LessLethalOrderPatch), e);
                }
                if (__instance.isServiceOrder)
                {
                    if (LessLethal.IsConversionOrder(__instance) && !LessLethal.HasKit(gun)) __result = false;
                }
                else if (LessLethal.IsUnconverted(gun) != Workshop.IsTrainingOrder(__instance))
                {
                    __result = false;   // training wants rubber rounds, every other order a lethal gun
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(LessLethalOrderPatch), e);
            }
        }
    }

    /// <summary>A service order for a less-lethal gun is a conversion order: its own line.</summary>
    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.CreateServiceOrder), new[] { typeof(int) })]
    internal static class ConversionOrderPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(ConversionOrderPatch));

        private static void Postfix(GunOrderData __result)
        {
            try
            {
                if (!LessLethal.IsConversionOrder(__result)) return;
                __result.dialogText = Gsx.L("order_conversion", GeneralHelper.GetDisplayNameFromID(LessLethal.ServiceGunId(__result)));
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(ConversionOrderPatch), e);
            }
        }
    }

    /// <summary>The client's gun is made when the order starts: its requirements become a conversion.</summary>
    [HarmonyPatch(typeof(GunOrderData), nameof(GunOrderData.CreateServiceGun), new System.Type[0])]
    internal static class ConversionGunPatch
    {
        private static System.Exception Cleanup(System.Exception error) => PatchGuard.Skip(error, nameof(ConversionGunPatch));

        // Service guns with no common firepower part: like the game's shotgun, never ask for firepower.
        private static readonly string[] NO_FIREPOWER_PART =
            { Guns.POCKET_PISTOL, Guns.SERVICE_10, Guns.SLUG_GUN, Guns.COMPACT_SMG, Guns.HAND_CANNON, Guns.SNUB_REVOLVER };
        private static readonly string[] SERVICE_STATS = { "GUN_CURRENT_STYLE_TAG", "GUN_CURRENT_RELIABILITY_TAG",
            "GUN_CURRENT_RECOIL_TAG", "GUN_CURRENT_ERGONOMICS_TAG", "GUN_CURRENT_ACCURACY_TAG" };
        private const string FIREPOWER = "GUN_CURRENT_FIREPOWER_TAG";

        /// <summary>Moves firepower requirements to a stat the order does not use yet, same step above the gun's value.</summary>
        private static void SwapFirepower(GunOrderData order, GameItem gun)
        {
            string free = System.Array.Find(SERVICE_STATS, s =>
                !order.mandatoryRequirements.Exists(r => r.id == s) && !order.bonusRequirements.Exists(r => r.id == s));
            if (free == null) return;   // the game uses at most 5 of the 6 stats
            int shift = gun.GetTagReadonly(free).GetInt() - gun.GetTagReadonly(FIREPOWER).GetInt();
            foreach (GunOrderRequirement r in order.mandatoryRequirements.Concat(order.bonusRequirements))
            {
                if (r.id != FIREPOWER) continue;
                r.value += shift;
                r.id = free;
            }
        }

        // Right after the game, before other mods' postfixes: MakeConversionOrder replaces the requirements, others' must survive.
        [HarmonyPriority(Priority.First)]
        private static void Postfix(GunOrderData __instance, GameItem __result)
        {
            try
            {
                if (__result == null) return;
                if (LessLethal.IsConversionOrder(__instance)) LessLethal.MakeConversionOrder(__instance, __result);
                else if (System.Array.IndexOf(NO_FIREPOWER_PART, LessLethal.ServiceGunId(__instance)) >= 0) SwapFirepower(__instance, __result);
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(ConversionGunPatch), e);
            }
        }
    }
}
