using System;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>
    /// Antique guns for the game's appraisal service (ModHelper.AddAppraisalItem): at Master rank, where the game adds
    /// no item of its own, appraisal customers may bring old Frontier revolvers. The true value reads from what the
    /// inspection drawing shows (AntiqueInspect): wear, series stamp, replaced parts. The initial estimate is
    /// the model's reference value and the guide gives flat credit adjustments, entered with the +/- buttons. The customer takes the gun back.
    /// </summary>
    internal static class Appraisal
    {
        public const string TYPE_ID = "gsx_antique_gun";
        public const string GUIDE_ID = "gsx_antique_guide";
        public const int UNLOCK_RANK = 3;   // Master
        public const string SERIES_TAG = "GSX_ANTIQUE_SERIES";      // 1-3
        public const string REPLACED_TAG = "GSX_ANTIQUE_REPLACED";  // 1: parts replaced

        /// <summary>Old Frontier Arms designs (collector base values live in BASE_VALUE, scaled for Master rank).</summary>
        public static readonly (string id, int weight)[] MODELS = { ("revolver", 50), (Guns.SNUB_REVOLVER, 25), (Guns.HAND_CANNON, 25) };
        public static readonly System.Collections.Generic.Dictionary<string, int> BASE_VALUE =
            new System.Collections.Generic.Dictionary<string, int>
            {
                { "revolver", 450 },
                { Guns.SNUB_REVOLVER, 550 },
                { Guns.HAND_CANNON, 600 },
            };
        public static readonly (Cond cond, int weight)[] CONDITIONS = { (Cond.Poor, 30), (Cond.Fair, 35), (Cond.Good, 25), (Cond.Excellent, 10) };
        public static readonly (int series, int weight)[] SERIES = { (1, 20), (2, 35), (3, 45) };
        public static readonly int[] SERIES_ADJUSTMENT = { 100, 50, 0 };   // credits, series I, II, III
        public const int REPLACED_CHANCE = 30;
        public const int REPLACED_ADJUSTMENT = -100;

        // Modifiers modelled on the game's hand appraisal (AppHandHelper: material, interface, add-ons, sets, MIN_VALUE).
        // A gun without these tags (older saves) is an original, unmodified, Roman-stamped piece.
        public const string MAKE_TAG = "GSX_ANTIQUE_MAKE";          // 1: match alloy, 2: bootleg copy
        public const string SCRUBBED_TAG = "GSX_ANTIQUE_SCRUBBED";  // 1: serial ground off, series unreadable
        public const string SYMBOL_TAG = "GSX_ANTIQUE_SYMBOL";      // 1: series struck as maker's stars, same value
        public const string TRIGGER_TAG = "GSX_ANTIQUE_TRIGGER";    // 1: match hammer and trigger
        public const string PORTED_TAG = "GSX_ANTIQUE_PORTED";      // 1: ported barrel, tritium sight
        public static readonly (int make, int weight)[] MAKES = { (0, 70), (1, 15), (2, 15) };
        public static readonly int[] MAKE_ADJUSTMENT = { 0, 150, -150 };   // original, match alloy, bootleg copy
        public const int SCRUBBED_CHANCE = 10;   // never on a copy: it carries its own fake number
        public const int SCRUBBED_ADJUSTMENT = -100;
        public const int SYMBOL_CHANCE = 40;
        public const int TRIGGER_CHANCE = 20;
        public const int TRIGGER_ADJUSTMENT = 75;
        public const int PORTED_CHANCE = 20;
        public const int PORTED_ADJUSTMENT = 100;
        public const int MATCH_SET_ADJUSTMENT = 350;    // alloy, both add-ons, good or better, nothing replaced
        public const int MUSEUM_SET_ADJUSTMENT = 500;   // original series I in excellent condition, untouched

        /// <summary>What the inspection drawing shows of one gun.</summary>
        internal struct Antique
        {
            public Cond Condition;
            public int Series, Make;
            public bool Replaced, Scrubbed, Symbol, Trigger, Ported;

            public Antique(Cond condition, int series, bool replaced = false, int make = 0, bool scrubbed = false,
                bool symbol = false, bool trigger = false, bool ported = false)
            {
                Condition = condition; Series = series; Replaced = replaced; Make = make;
                Scrubbed = scrubbed; Symbol = symbol; Trigger = trigger; Ported = ported;
            }

            public bool MatchSet => Make == 1 && Trigger && Ported && !Replaced && (Condition == Cond.Good || Condition == Cond.Excellent);
            public bool MuseumSet => Make == 0 && Series == 1 && !Scrubbed && Condition == Cond.Excellent && !Trigger && !Ported && !Replaced;
        }

        private const string KEY_GUIDE_GIVEN = "appraisal_guide_given";

        public static void Register()
        {
            ModHelper.AddAppraisalItem(Gsx.MOD_ID, TYPE_ID, "revolver", UNLOCK_RANK, CreateRandom, CorrectValue,
                isType: IsAntique, guideItemId: GUIDE_ID, displayName: Gsx.Localized("appraisal_antique_type"));
            AntiqueInspect.Begin();
        }

        public static void Unregister()
        {
            ModHelper.RemoveAppraisalItems(Gsx.MOD_ID);
            AntiqueInspect.End();
        }

        public static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(GUIDE_ID, CreateGuide);
        }

        public static bool IsAntique(GameItem item) => item != null && item.IsTag(SERIES_TAG);

        public static int Series(GameItem gun) => Math.Max(1, Math.Min(3, gun.GetTagReadonly(SERIES_TAG).GetInt()));

        private static T Pick<T>((T value, int weight)[] table) => Gsx.Pick(Array.ConvertAll(table, e => (e.value, e.weight)));

        internal static int ConditionAdjustment(Cond condition) => condition switch
        {
            Cond.Poor => -100,
            Cond.Fair => -50,
            Cond.Excellent => 50,
            _ => 0,
        };

        /// <summary>The customer's gun: a game or mod revolver, not for sale, cleared of contraband (a collector's piece).</summary>
        private static GameItem CreateRandom()
        {
            int make = Pick(MAKES);
            GameItem gun = Create(Pick(MODELS), new Antique(Pick(CONDITIONS), Pick(SERIES), RNG.Roll(REPLACED_CHANCE), make,
                make != 2 && RNG.Roll(SCRUBBED_CHANCE), RNG.Roll(SYMBOL_CHANCE), RNG.Roll(TRIGGER_CHANCE), RNG.Roll(PORTED_CHANCE)));
            if (gun != null) GiveGuideOnce();
            return gun;
        }

        private static GameItem Create(string id, Antique a)
        {
            GameItem gun = Guns.Make(id, a.Condition);
            if (gun == null) return null;
            try
            {
                ContrabandHelper.RemoveContrabandStatus(gun);   // inspections flag what is in the store, owned or not
                gun.ModifyTag(SERIES_TAG, state => state.Enable().SetInt(a.Series));
                if (a.Make != 0) gun.ModifyTag(MAKE_TAG, state => state.Enable().SetInt(a.Make));
                foreach (var (tag, on) in new[] { (REPLACED_TAG, a.Replaced), (SCRUBBED_TAG, a.Scrubbed), (SYMBOL_TAG, a.Symbol),
                    (TRIGGER_TAG, a.Trigger), (PORTED_TAG, a.Ported) })
                    if (on) gun.ModifyTag(tag, state => state.Enable().SetInt(1));
                InspectableHelper.InitInspectableItem(gun);   // the magnifier only targets inspectable items
                AppraisalHelper.InitAppraisalItem(gun, ReferenceValue(gun));
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Antique appraisal: " + e);
                gun.Destroy();
                return null;   // the game skips a null item
            }
            return gun;
        }

        private static readonly System.Collections.Generic.Dictionary<string, int> reference = new System.Collections.Generic.Dictionary<string, int>();

        private static int ReferenceValue(GameItem gun) => ReferenceValue(gun.identifier, (int)gun.unitValue);

        /// <summary>Collector base value for appraisal (falls back to a new gun's unitValue for unknown ids).</summary>
        internal static int ReferenceValue(string id, int fallback = 0)
        {
            if (BASE_VALUE.TryGetValue(id, out int fixedBase)) return fixedBase;
            if (reference.TryGetValue(id, out int v)) return v;
            GameItem model = DirectoryMaster.Has<GameItem>(id) ? DirectoryMaster.Item(id) : null;
            if (model == null) return fallback;
            v = (int)model.unitValue;
            GraphUtils.DestroyIfUnplaced(model);
            reference[id] = v;
            return v;
        }

        public static int CorrectValue(GameItem gun)
        {
            if (!IsAntique(gun)) return 0;
            return Estimate(ReferenceValue(gun), Read(gun));
        }

        internal static Antique Read(GameItem gun) => new Antique(GunFrameHelper.GetCondition(gun), Series(gun),
            gun.IsTag(REPLACED_TAG), gun.IsTag(MAKE_TAG) ? Math.Max(0, Math.Min(2, gun.GetTagReadonly(MAKE_TAG).GetInt())) : 0,
            gun.IsTag(SCRUBBED_TAG), gun.IsTag(SYMBOL_TAG), gun.IsTag(TRIGGER_TAG), gun.IsTag(PORTED_TAG));

        internal static int TotalAdjustment(Antique a) =>
            MAKE_ADJUSTMENT[a.Make] + ConditionAdjustment(a.Condition)
            + (a.Scrubbed ? SCRUBBED_ADJUSTMENT : SERIES_ADJUSTMENT[a.Series - 1])
            + (a.Replaced ? REPLACED_ADJUSTMENT : 0) + (a.Trigger ? TRIGGER_ADJUSTMENT : 0) + (a.Ported ? PORTED_ADJUSTMENT : 0)
            + (a.MatchSet ? MATCH_SET_ADJUSTMENT : 0) + (a.MuseumSet ? MUSEUM_SET_ADJUSTMENT : 0);

        /// <summary>Never below half the reference value, like the game's hands (MIN_VALUE is half their base).</summary>
        internal static int Estimate(int baseValue, Antique a) => Math.Max(baseValue / 2, baseValue + TotalAdjustment(a));

        internal static string SignedAdjustment(int adjustment) =>
            adjustment.ToString("+0;−0;0", System.Globalization.CultureInfo.InvariantCulture);

        // ---- the guide ------------------------------------------------------------------------------

        private static GameItem CreateGuide()
        {
            GameItem guide = ItemDirectory.CreateEmptyItem(GUIDE_ID).SetSpriteAndShape("Items/items_misc", "manual5");
            guide.name = Gsx.L(GUIDE_ID + "_name");
            guide.shortDescription = Gsx.L(GUIDE_ID + "_desc");
            guide.EnableTag("DOCUMENT");
            guide.SetGameItemType("DOCUMENT");
            guide.EnableTag("IMPORTANT_TAG");
            guide.EnableTag("GUIDE_PAPER_TAG");
            BookHelper.InitPaperGuide(guide);
            guide.unitValue = 0L;
            guide.canActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            guide.mayActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            guide.onActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) =>
            {
                AppraisalGuide.Open();
            };
            return guide;
        }

        /// <summary>The game hands a type's guide at the promotion that unlocks it; a Master from before gets it here.</summary>
        private static void GiveGuideOnce()
        {
            try
            {
                if (ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_GUIDE_GIVEN, false) || PlayerStore.Instance == null) return;
                bool owned = EmporiumEntry.Instance != null && EmporiumEntry.Instance.GetItemCountById(GUIDE_ID) > 0;
                if (owned || PlayerStore.Instance.TryAddDirectSellingItemToTable(GUIDE_ID, isOwend: true))   // counter full: next customer
                    ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_GUIDE_GIVEN, true);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Antique appraisal guide: " + e);
            }
        }

        internal static GameItem DevAntique() => CreateRandom();

        /// <summary>Test set for one model: every inspection layer at least once (three makes with damage and wear,
        /// parts, both add-ons, Roman and star stamps I-III, ground serial) and both sets.</summary>
        internal static readonly Antique[] DEV_KIT =
        {
            new Antique(Cond.Poor, 1), new Antique(Cond.Fair, 2), new Antique(Cond.Good, 3, replaced: true),
            new Antique(Cond.Excellent, 1),                                                          // museum piece
            new Antique(Cond.Poor, 2, make: 1, symbol: true), new Antique(Cond.Fair, 3, make: 1, scrubbed: true, trigger: true),
            new Antique(Cond.Excellent, 2, make: 1, trigger: true, ported: true),                    // match set
            new Antique(Cond.Poor, 3, make: 2, symbol: true, ported: true), new Antique(Cond.Fair, 1, true, make: 2, symbol: true),
            new Antique(Cond.Good, 2, make: 2),
        };

        internal static GameItem DevAntique(string id, Antique a) => Create(id, a);
    }
}
