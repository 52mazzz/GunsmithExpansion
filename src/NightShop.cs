using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// "Vex's Armory": an afterhour location that works like Dr. Jackson's shop. Her stock hangs on the store's front
    /// counter grid (the wall board) and the player buys through the game's negotiation screen. What she hangs depends
    /// on Progression.Tier; her prices drop with the order book.
    /// </summary>
    internal static class NightShop
    {
        public const string LOCATION_ID = Gsx.MOD_ID + ".vex_armory";

        /// <summary>Lowest price multiplier once the lasting discounts stack (perk + order book).</summary>
        private const float MIN_PRICE_MULT = 0.75f;
        /// <summary>Price floor of 1.2 x the item's value (unless her base price is lower): the counter pays 1.15 x plus the
        /// haggle, so 0.75 x on her 1.3 x ammo and materials would resell at a profit. Per item, so Contacts keeps -20% on guns.</summary>
        private const double MIN_VALUE_MULT = 1.2;
        private const float CONTACTS_DISCOUNT = 0.20f;   // Black Market Contacts perk
        private const float FLAGGED_MARKUP = 0.25f;      // Flagged perk

        private sealed class Offer
        {
            public string id;
            public int tier;        // Progression.Tier needed: 0 = basic stock, N = contract N + gun permit N
            public int basePrice;   // before perk and order book modifiers
            public int maxTier = 3; // gone from the board above this tier (early-game items, board space)
        }

        // Guns about 1.75x item value (the "best of its kind" order pays 1.725x, GunOrderData.GetBestPremium), mods 1.4x,
        // ammo 1.3x: buying here and reselling at the counter is not free money. A gun's tier is its contraband level.
        // Board pages: each NextPage() starts a page (VexBoard.Hang); big items first within a section. Page 1: what
        // sells nightly, page 2: materials, page 3: the workshop, bought once.
        private static readonly List<Offer> Stock = new List<Offer>
        {
            // ---- page 1: guns, crates, attachments, ammo ----
            Sell(Guns.CARBINE, 3, 910),
            Sell(Guns.HAND_CANNON, 3, 700),
            Sell(Guns.COMPACT_SMG, 3, 440),
            Sell(Guns.SLUG_GUN, 2, 370),
            Sell(Guns.FIVE_SEVEN, 2, 455),   // value 260 x 1.75
            Sell(Guns.SERVICE_10, 2, 420),
            Sell(Guns.SNUB_REVOLVER, 3, 630),
            Sell(Guns.POCKET_PISTOL, 1, 210),
            // Less-lethal (LessLethal.cs): legal guns for the first contracts, 1.75x value.
            SellUntil(Guns.RIOT_GUN, 0, 2, 280),
            SellUntil(Guns.LL_PISTOL, 0, 2, 175),

            // 1.3 x the expected contents (5 boxes at 20.8, Crates.AmmoTable), like her ammo.
            SellUntil(Crates.AMMO, 0, 2, 135),
            Sell(Crates.PARTS, 0, 250),   // 1.4 x the expected 2 attachments (181): the tinkerer buys them loose
            Sell(Crates.WEAPON, 2, 450),
            Sell(Crates.COLLECTOR, 3, 1800),
            // The Gunsmith's Manual (Guide.cs), sold nowhere else outside the Clandestine start; hung while none is owned.
            Sell(Guide.ITEM_ID, 0, 40),

            Sell(GunMods.HOLO_SIGHT, 0, 125),
            Sell(GunMods.MUZZLE_BRAKE, 0, 100),
            Sell(GunMods.ANGLED_GRIP, 0, 85),
            Sell(GunMods.TACTICAL_LIGHT, 0, 105),
            Sell(GunMods.POLISHED_SLIDE, 0, 110),
            Sell(GunMods.MAG_10_EXT, 0, 120),
            Sell(GunMods.SCOPE_2X, 1, 195),
            Sell(GunMods.HEAVY_SUPPRESSOR, 2, 225),
            Sell(GunMods.FOLDING_STOCK, 1, 135),
            Sell(GunMods.MATCH_TRIGGER, 1, 155),
            Sell(GunMods.REINFORCED_FRAME, 1, 170),
            Sell(GunMods.BAYONET, 2, 140),
            Sell(GunMods.GOLD_INLAY, 3, 350),
            Sell(GunMods.OVERPRESSURE_KIT, 3, 210),
            Sell(GunMods.MASTERKEY, 3, 210),
            Sell(GunMods.TASER_MODULE, 2, 110),   // value 80 x 1.4
            // Conversion orders come at every rank, so the kit stays (LessLethal.cs).
            // Above 1.4x: the kit adds its whole value to the gun, so a Vex gun + kit must not beat a best order.
            Sell(LessLethal.KIT, 0, 155),
            Sell(Caliber.KIT, 2, 105),   // 10mm caliber kit (Caliber.cs, fitted by the bench): value 75 x 1.4, tier of the 10mm guns

            Sell(Ammo.AMMO_22_RELOAD, 0, 16),
            Sell(Ammo.AMMO_10_RELOAD, 0, 26),
            Sell(Ammo.AMMO_10_STEEL, 2, 44),
            Sell(Ammo.AMMO_45, 2, 47),   // the revolver's caliber (tier 2), x1.3
            Sell(Ammo.AMMO_12, 3, 52),   // the shotgun's (tier 3)
            // charge capsules (ChemAmmo.cs): value 15 x 1.4, three a night
            Sell(ChemAmmo.CAPSULE, 1, 21),
            Sell(ChemAmmo.CAPSULE, 1, 21),
            Sell(ChemAmmo.CAPSULE, 1, 21),

            // ---- high-end guns, a page of their own after the guns (page 1 is full at rank 3) ----
            // Guns, not their chips: the first one of each model taken apart gives its chip
            // (RareMaterials.ChipFromFirstTeardown). Priced at the chip (x 1.2 its value), above any order's pay.
            NextPage(),
            Sell(Guns.LANCET, 3, 2400),
            Sell(Guns.STAMPEDE, 3, 1560),
            Sell(Guns.BASTION, 3, 1740),
            // ---- page 2: materials, about 1.3x their value ----
            // The vanilla seller brings about 0.6 plastic and 2 scrap a day. Several offers of one item = several units.
            NextPage(),
            // What a carcass needs (Printing.cs: 2-3 ingots, then 1 gun part). Vex's courier (VexPhone) brings the full lot.
            Sell("metal_ingot", 1, 65),
            Sell("metal_ingot", 1, 65),
            SellUntil("metal_ingot", 2, 2, 65),
            // 5 ingots from contract III (carcasses are ingots only, Printing.Metal: a Longsight takes 3).
            Sell("metal_ingot", 3, 65),
            Sell("metal_ingot", 3, 65),
            Sell("metal_ingot", 3, 65),
            Sell("scrap_metal", 0, 13),
            Sell("scrap_metal", 0, 13),
            SellUntil("scrap_metal", 0, 2, 13),
            SellUntil("scrap_metal", 0, 2, 13),
            SellUntil("scrap_metal", 0, 1, 13),
            SellUntil("scrap_metal", 0, 1, 13),
            Sell("gun_part", 0, 40),
            Sell("gun_part", 2, 40),
            Sell("printer_plastic", 0, 16),
            Sell("printer_plastic", 0, 16),
            SellUntil("printer_plastic", 0, 2, 16),
            SellUntil("printer_plastic", 0, 2, 16),
            // 6 plastic: 2 Vipers a night (3 filament each). SellUntil's maxTier is ignored by the paged board: 6 at every rank.
            SellUntil("printer_plastic", 0, 1, 16),
            SellUntil("printer_plastic", 0, 1, 16),
            // Power for the printer and the bench (CreatePrinter gives no battery); Dr. Jackson stays the main source.
            // energy_credit is full: value 100 + base 10 = 110 (PowerHelper.GetPowerSourceItemValue), x1.3 like materials.
            Sell("energy_credit", 1, 145),
            Sell("energy_credit", 1, 145),
            // High-end printing (RareMaterials.cs): Vex sells no perfect ingot in the open. Her tagged parcel is Security
            // stock (4 perfect ingots, 4 electronic parts, value 732) at 1.3 x, and opening it is a Security crime.
            Sell(RareMaterials.PARCEL, 3, 950),

            // ---- page 3: the workshop, bought once ----
            NextPage(),
            // The vanilla printer (only the weekly Retired Gunsmith sells it), built by PreBuiltItemHelper.CreatePrinter.
            Sell(PRINTER, 1, 490),
            Sell(Bench.ID, 1, 420),   // refurbishing bench (Bench.cs), 1.4 x value like the printer
            Sell(GunRack.ID, 0, GunRack.PRICE),   // the gun locker (4x4), sold nowhere else
            // The game's Gunsmith Storage Bay (17x10, value 400 x 1.4): vanilla gunsmith start only, while none is owned.
            Sell(STORAGE_BAY, 1, 560),
            // The ammo cases (AmmoCase.cs), sold nowhere else: sell rounds by the case. Value 20 x 1.4, large 60 x 1.4.
            Sell(AmmoCase.ID, 0, 28),
            Sell(AmmoCase.ID, 0, 28),
            Sell(AmmoCase.ID, 0, 28),
            Sell(AmmoCase.LARGE_ID, 0, 84),
            Sell(AmmoCase.LARGE_ID, 0, 84),
            // The game's module extractor (6 uses, value 100, x1.4): frees the stuck modules of the Clandestine start's old
            // printer. In vanilla it only drops at random from toolboxes.
            SellUntil("module_extractor", 0, 1, 140),
            // Filament die (ChemFilament.cs): starch from the chemistry trade into filament. Value 100 x 1.4.
            Sell(ChemFilament.DIE, 1, 140),
            // Charge mold (Explosives.cs): reducer and acid into raw charges. Value 100 x 1.4.
            Sell(Explosives.MOLD, 2, 140),

            // 3D printing: the two printer modules the carcasses need (vanilla: weekly Retired Gunsmith only), presses, chips.
            Sell("printer_module_metal", 2, 450),
            Sell("printer_module_cnc", 2, 600),
            // The game's hoppers (value 100 x 1.4), a Dr. Jackson item from day 21: one pair from contract II, so a printer
            // loads from a container. Autoloader Kit (Autoloader.cs, value 300 x 1.4): the printer draws from the whole store.
            Sell(HopperHelper.INTAKE_ID, 2, 140),
            Sell(HopperHelper.OUTLET_ID, 2, 140),
            Sell(Autoloader.KIT_ID, 2, 420),
            Sell(ChipPouch.ID, 0, 70),                        // chip pouch, value 50 x 1.4
            // Production (Production.cs): Precision Nozzle, Serial Reloading Module (value 300 x 1.4), Serial CNC Module.
            Sell(Production.NOZZLE, 1, 490),
            Sell(Production.AMMO_BATCH, 1, 420),
            Sell(Production.SERIAL_CNC, 3, 840),
            Sell(Workshop.PRESS_22, 0, 330),
            Sell(Workshop.PRESS_10, 2, 480),
            Sell(Workshop.PRESS_45, 2, 510),
            Sell(Workshop.PRESS_12, 3, 510),
            Sell(Workshop.PRESS_CASELESS, 2, 510),   // only while ProbablyNuclear is enabled (HangStock)
            // Special-round presses (AmmoChips.cs), value x 1.27 like the presses above, at the rank of their round.
            Sell(AmmoChips.PRESS_22_NL, 0, 280),
            Sell(AmmoChips.PRESS_10_NL, 2, 380),
            Sell(AmmoChips.PRESS_22_AP, 2, 430),
            Sell(AmmoChips.PRESS_10_AP, 2, 530),
            Sell(AmmoChips.PRESS_10_SUBSONIC, 2, 530),
            Sell(AmmoChips.PRESS_12_FLECHETTE, 3, 660),
            // Explosives chips (Explosives.cs), value x 1.27 like the presses, at the rank of their contraband level.
            Sell(Explosives.CHIP_CHARGE, 2, 480),
            Sell(Explosives.CHIP_C4, 3, 760),
            Sell(Printing.ChipId(Guns.POCKET_PISTOL), 1, 360),
            Sell(Printing.ChipId(Guns.SLUG_GUN), 2, 480),
            Sell(Printing.ChipId(Guns.SERVICE_10), 2, 600),
            Sell(Printing.ChipId(Guns.FIVE_SEVEN), 2, 625),   // value 520 x 1.2, like the other chips
            Sell(Printing.ChipId(Guns.COMPACT_SMG), 3, 720),
            Sell(Printing.ChipId(Guns.HAND_CANNON), 3, 900),
            Sell(Printing.ChipId(Guns.CARBINE), 3, 1150),
            Sell(Printing.ChipId(Guns.SNUB_REVOLVER), 3, 780),   // value 650 x 1.2, like the other chips
            Sell(Printing.ChipId(PrintedParts.ID), 1, 250),      // printed gun parts, value 210 x 1.2
            // The game's Gun Part chip (1 ingot -> 3 parts, metal + CNC modules), value 300 x 1.2; vanilla: Retired Gunsmith only.
            Sell("printer_chip_gun_part", 2, 360),
            Sell("printer_chip_combat_machete", 2, 576),
            SellUntil(Printing.ChipId(Guns.LL_PISTOL), 0, 2, 300),
            // Cheap limited copies (LimitedChip.cs), a third of the permanent chip, rank of the permanent chip, up to LimitedChip.LAST_TIER.
            Sell(LimitedChip.IdOf(Printing.ChipId(Guns.LL_PISTOL)), 0, 100),
            Sell(LimitedChip.IdOf(Printing.ChipId(Guns.POCKET_PISTOL)), 1, 120),
            Sell(LimitedChip.IdOf(Production.AttachmentChipId(GunMods.MATCH_TRIGGER)), 1, 100),
            Sell(Production.AttachmentChipId(GunMods.MATCH_TRIGGER), 1, 300),
            Sell(Production.AttachmentChipId(GunMods.ANGLED_GRIP), 1, 265),
            Sell(Production.AttachmentChipId(GunMods.MUZZLE_BRAKE), 1, 310),
            Sell(Production.AttachmentChipId(GunMods.FOLDING_STOCK), 2, 360),
            Sell(Production.AttachmentChipId(GunMods.MAG_10_EXT), 2, 420),
            Sell(Production.AttachmentChipId(GunMods.REINFORCED_FRAME), 2, 420),
            Sell(Production.AttachmentChipId(GunMods.HEAVY_SUPPRESSOR), 2, 480),
            Sell(Production.AttachmentChipId(LessLethal.KIT), 1, 330),
            Sell(Production.AttachmentChipId(GunMods.ALLOY_LINER), 3, 720),
            Sell(Production.AttachmentChipId(GunMods.BALLISTIC_SIGHT), 3, 1080),
            // Impulse weapon chips, value x 1.2, at the rank of the weapon they print (Impulse.cs).
            Sell(Production.AttachmentChipId(Impulse.PROD), 1, 240),
            Sell(Production.AttachmentChipId(Impulse.BATON), 2, 310),
            Sell(Production.AttachmentChipId(Impulse.PISTOL), 3, 480),
            Sell(Production.AttachmentChipId(Impulse.BATTERY), 2, 265),
            Sell(Production.AttachmentChipId(Impulse.DELIMITER), 3, 310),
            Sell(VexPoster.ITEM_VEX, 0, VexPoster.PRICE),
            // ---- page 4: chips for the game's attachments and guns (VanillaChips.cs), value x 1.2 like the other chips;
            // rank of the game's seller of the item (low-level 1, mercenary or Retired Gunsmith 2), 3 for SMG / shotgun gear.
            NextPage(),
            Sell(VanillaChips.SHOTGUN, 3, 1020),
            Sell(VanillaChips.SMG, 3, 900),
            Sell(VanillaChips.GLOCK, 2, 600),
            Sell(VanillaChips.INTERNAL_SPRINGS, 1, 240),
            Sell(VanillaChips.TRIGGER_GROUP, 1, 300),
            Sell(VanillaChips.PISTOL_SWITCH, 2, 300),
            Sell(VanillaChips.MATCH_BARREL, 2, 420),
            Sell(VanillaChips.AMMO_DISPLAY, 2, 420),
            Sell(VanillaChips.GRIP_GEL, 2, 360),
            Sell(VanillaChips.SILENCER2, 2, 480),
            Sell(VanillaChips.COMPENSATOR, 2, 360),
            Sell(VanillaChips.LASER2, 2, 480),
            Sell(VanillaChips.MAG_SMG, 3, 360),
            Sell(VanillaChips.MAG_SMG_HIGH, 3, 420),
            Sell(VanillaChips.MAG_SMG_BOX, 3, 480),
            Sell(VanillaChips.BIPOD, 3, 300),
            Sell(VanillaChips.GL, 3, 600),
            Sell(VanillaChips.GRIP, 3, 300),
            Sell(VanillaChips.STOCK, 3, 300),
            Sell(VanillaChips.SHORT_STOCK, 3, 300),
        };

        private const string PRINTER = "printer";
        private const string STORAGE_BAY = "storage_bay_gun";

        private static Offer Sell(string id, int tier, int price) =>
            new Offer { id = id, tier = tier, basePrice = price };

        private static Offer SellUntil(string id, int tier, int maxTier, int price) =>
            new Offer { id = id, tier = tier, maxTier = maxTier, basePrice = price };

        /// <summary>Page break of the board: the next offers start a new page (VexBoard.Hang).</summary>
        private static Offer NextPage() => new Offer { id = null };

        // ---- registration --------------------------------------------------------

        public static void Register()
        {
            DelegateAfterhourLocation loc = ModHelper.AddAfterhourLocation(Gsx.MOD_ID, LOCATION_ID,
                title: Gsx.Localized("shop_title"),
                buildPanel: BuildPanel,
                imageKey: Gsx.Sprite("gsx_shop_card"),
                backgroundKey: Gsx.Sprite("gsx_shop_scene"),
                isDiscovered: () => VexIntro.Introduced,   // after her visit to the store
                onArrive: Arrive,
                onLeave: Leave);
            location = loc;
            if (loc != null)
            {
                // No leave warning: what the player owns (counters and floor) goes home on the way out (Leave). The front counter
                // is Vex's wall board, the back one her counter; placement matches Dr. Jackson's scene (gsx_shop_scene.png).
                loc.showsStoreCounters = true;
                loc.maxConcurrentEvents = 1;   // VexEvents: one event at a time
                loc.frontCounterPosition = (w, h) => VexBoard.Position(w, h);
                loc.backCounterPosition = (w, h) => new Vector2((float)(w / 2) - (float)(w / 100) * 18f, 0f - (float)(h / 100) * 55f);
            }
            ModHook.OnAfterhourLeaveLate += ReturnNotice;
            ModHook.OnAfterhourArriveEarly += LeaveIfStillHere;
            ModHook.OnShutterOpenedEarly += VexReturns.Deliver;
            ModHook.OnGoingSleepLate += VexReturns.Deliver;
        }

        public static void Unregister()
        {
            ModHook.OnAfterhourLeaveLate -= ReturnNotice;
            ModHook.OnAfterhourArriveEarly -= LeaveIfStillHere;
            ModHook.OnShutterOpenedEarly -= VexReturns.Deliver;
            ModHook.OnGoingSleepLate -= VexReturns.Deliver;
        }

        private static void ReturnNotice(string locationId)
        {
            VexReturns.RescuePockets(locationId);
            if (locationId == LOCATION_ID) VexReturns.NotifyPending();
        }

        // ---- prices ----------------------------------------------------------

        /// <summary>Base price of an item on her board, 0 when she does not sell it at this tier.</summary>
        internal static int BasePrice(string id) => Stock.Find(o => o != null && o.id == id && o.tier <= Progression.Tier)?.basePrice ?? 0;

        /// <summary>One percentage line of a hung item: category, text key, percent.</summary>
        private struct Line
        {
            public string category, label;
            public int percent;
        }

        /// <summary>
        /// The lasting lines of Vex's price and their combined factor: Flagged (+25%), then Black Market Contacts (-20%) and the
        /// order book, each a line of its own at its real percent. Only items priced high enough keep them: when 0.75 x her
        /// price falls under 1.2 x the item's value (ammo, materials, attachments: a client would pay more at the counter
        /// than she asks), she gives no discount at all, so no line is ever cut short. Flagged always applies. Printer chips
        /// have no item type (ItemDirectory.CreateEmptyItem), so no client buys them: they keep every discount.
        /// When the two discounts together pass the 0.75 cap, the order book line shows what is left of it.
        /// </summary>
        private static List<Line> LastingLines(int basePrice, GameItem item, out double factor)
        {
            bool flagged = ModHelper.IsStartingPerkActive(Perks.FLAGGED);
            double up = flagged ? 1.0 + FLAGGED_MARKUP : 1.0;
            var discounts = new List<(string category, string label, double mult)>();
            bool discountable = true;
            if (item != null && basePrice > 0 && !item.IsTag("PRINTER_CHIP_TAG"))
            {
                long value = item.GetCurrentValue(useRetailMarkup: false, withChild: true, includeEvents: false, forceMarkup: false, 0L);
                discountable = basePrice * MIN_PRICE_MULT >= value * MIN_VALUE_MULT;
            }
            if (discountable)
            {
                if (ModHelper.IsStartingPerkActive(Perks.CONTACTS)) discounts.Add((CONTACTS_CATEGORY, "perk_black_market_contacts_name", 1.0 - CONTACTS_DISCOUNT));
                if (Progression.Discount > 0) discounts.Add((BOOK_CATEGORY, "shop_line_book", 1.0 - Progression.Discount / 100.0));
            }
            double total = up;
            foreach (var d in discounts) total *= d.mult;
            factor = Math.Max(MIN_PRICE_MULT, total);
            var lines = new List<Line>();
            if (flagged) lines.Add(new Line { category = FLAGGED_CATEGORY, label = "perk_flagged_name", percent = (int)Math.Round(FLAGGED_MARKUP * 100) });
            double allowed = Math.Min(1.0, factor / up), reached = 1.0;
            foreach (var d in discounts)
            {
                double mult = d.mult;
                if (reached * mult < allowed) mult = allowed / reached;   // the 0.75 cap: only what is really paid
                int percent = (int)Math.Round((mult - 1.0) * 100);
                if (percent < 0) lines.Add(new Line { category = d.category, label = d.label, percent = percent });
                reached *= mult;
            }
            return lines;
        }

        /// <summary>
        /// Makes the game's price of a board item match Vex's, with temporary client features like Dr. Jackson's markup.
        /// "Supplier Markup" is the item's fixed markup over its value (base price / value - 1) at the market stage, where the
        /// game ADDS the percentages of an item's market features (GameItem.ComposeStagedValue): a market event of the game
        /// (illegal weapon shipment -35%, materials +30%...) lands on Vex's items like on any other. Each discount is its own
        /// line at the final stage, which multiplies the whole price: Flagged, Black Market Contacts, the order book and a
        /// discount night (VexEvents), all at the percent they announce. extra: a courier's delivery fee, part of the markup.
        /// </summary>
        internal static void ApplyPrice(GameItem item, int basePrice, float extra = 1f)
        {
            RemoveLines(item);
            if (basePrice <= 0) return;
            long value = item.GetCurrentValue(useRetailMarkup: false, withChild: true, includeEvents: false, forceMarkup: false, 0L);
            if (value <= 0) return;
            var percents = new Percents { price = (int)Math.Round((basePrice * (double)extra / value - 1.0) * 100) };
            percents.lines.AddRange(LastingLines(basePrice, item, out double _));
            float modifier = VexEvents.PriceModifier;
            if (modifier > -100f && (int)Math.Round(modifier) != 0)
                percents.lines.Add(new Line { category = NIGHT_CATEGORY, label = "item_feature_discount", percent = (int)Math.Round(modifier) });
            if (percents.price == 0 && percents.lines.Count == 0) return;
            Markups.Remove(item);
            Markups.Add(item, percents);
            AddMarkups(item, percents);
        }

        private const string PRICE_CATEGORY = "gsxVexPrice", NIGHT_CATEGORY = "gsxVexNight",
            CONTACTS_CATEGORY = "gsxVexContacts", BOOK_CATEGORY = "gsxVexBook", FLAGGED_CATEGORY = "gsxVexFlagged";
        private static readonly string[] CATEGORIES = { PRICE_CATEGORY, NIGHT_CATEGORY, CONTACTS_CATEGORY, BOOK_CATEGORY, FLAGGED_CATEGORY };

        private static void RemoveLines(GameItem item)
        {
            foreach (string category in CATEGORIES) item.RemoveFeatureByCategory(category);
        }

        /// <summary>Percents of a hung item: her markup (market stage) and her lines (final stage).</summary>
        private sealed class Percents
        {
            public int price;
            public readonly List<Line> lines = new List<Line>();
        }

        /// <summary>Vex's lines of each item she hung (her board, her courier's), kept to put them back.</summary>
        private static readonly ConditionalWeakTable<GameItem, Percents> Markups = new ConditionalWeakTable<GameItem, Percents>();

        /// <summary>
        /// Keeps Vex's prices on a client's counters. The game strips ClientTemporary features from an item put in any grid
        /// but the back counter (GameItem's onSlotAddItemFunc); Dr. Jackson's client re-adds his in onItemAddedToWeighted
        /// (StoreClientList.PlaceInventorInventory), so we do the same for hers.
        /// </summary>
        internal static void KeepPrices(StoreClient client)
        {
            client.onItemAddedToClient = (Action<GameItem>)Delegate.Combine(client.onItemAddedToClient, (Action<GameItem>)RestorePrice);
            client.onItemAddedToWeighted = (Action<GameItem>)Delegate.Combine(client.onItemAddedToWeighted, (Action<GameItem>)RestorePrice);
        }

        private static void RestorePrice(GameItem item)
        {
            if (item == null || GeneralHelper.IsItemOwned(item)) return;   // bought: the player's price
            if (!Markups.TryGetValue(item, out Percents percents)) return;
            if (item.itemFeatures.Exists(f => Array.IndexOf(CATEGORIES, f.category) >= 0)) return;
            AddMarkups(item, percents);
        }

        private static void AddMarkups(GameItem item, Percents percents)
        {
            if (percents.price != 0) AddMarkup(item, PRICE_CATEGORY, percents.price, "item_feature_supplier_markup");
            foreach (Line line in percents.lines)
                AddMarkup(item, line.category, line.percent, line.label, ItemFeature.ValueStage.Final);
        }

        private static void AddMarkup(GameItem item, string category, int percent, string label, ItemFeature.ValueStage stage = ItemFeature.ValueStage.Market)
        {
            ItemFeature markup = new ItemFeature(ItemFeature.FeatureType.ClientTemporary);
            markup.identifier = category;
            markup.category = category;
            markup.valueStage = stage;
            // Game texts for her markup and the night; her own names for the rest.
            string text = label.StartsWith("item_feature_") ? LocHelper.GetLocalizedMechanic(label) : Gsx.L(label);
            markup.SetPublicDisplay(text);
            markup.SetActualDisplay(text);
            markup.isFeatureMatch = true;
            markup.SetPreExposedValueMod(percent);
            item.AddItemFeature(markup);
        }

        // ---- visit -------------------------------------------------------------

        private static GameObject priceSheet;
        private static bool visiting;

        private static void Arrive()
        {
            EmporiumEntry shop = EmporiumEntry.Instance;
            MapUIManager map = MapUIManager.Instance;
            if (shop == null || map == null || PlayerStore.Instance == null) return;
            visiting = true;
            // First: the game opens the panel right after onArrive, and without it shows an empty window with only Return.
            UseMerchantPanel();

            PlayerStore.Instance.playerLocation = PlayerStore.PlayerLocation.INVENTOR;
            shop.frontInvWindow.Show();
            shop.backInvWindow.Show();
            map.TransferBackInvToCounter();
            shop.ExpandFrontCounterGrid();

            try
            {
                PlayerStore.Instance.currentClientInstance = StoreClientInstance.CreateClientInstance(VexClient());
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex could not take her place: " + e);   // her board is still hung
            }
            if (StoreUIManager.Instance != null) StoreUIManager.Instance.HideClient();   // she is painted in the scene
            // The game reads currentClientInstance whenever a client has arrived (StoreClient.OnDealAccepted).
            PlayerStore.Instance.isClientArrived = PlayerStore.Instance.currentClientInstance != null;

            try
            {
                HangStock();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's board could not be hung: " + e);   // the visit goes on: price sheet, panel, her lines
            }
            EnsurePriceSheet();

            if (StoreUIManager.Instance != null && StoreUIManager.Instance.storeCreditDisplay != null)
            {
                StoreUIManager.Instance.storeCreditDisplay.creditDisplayText.gameObject.SetActive(true);
                map.SetCreditDisplayPositionToDrJackson();   // on the price sheet, like his
            }
            // Two short lines in turn, each fading on its own: one long bubble covered the board. Her first night with the
            // range (Range.cs) she offers it instead.
            if (!Range.Arrive()) SayInTurn(StatusLines());
        }

        private static StoreClient VexClient()
        {
            StoreClient client = new StoreClient();
            client.identifier = Gsx.MOD_ID + ".vex";
            client.displayName = Gsx.L("shop_vex_name");
            client.spriteName = SpriteDict.GetInventorSpriteName();   // never shown: Vex is in the scene
            client.clientFaction = "FACTION_BLACK_MARKET";
            client.isBargainAvailable = false;
            client.nonShootable = true;
            client.SetBudget(0);
            client.budgetConversionRate = 100;
            client.clientIntent = StoreClient.ClientIntent.SELL;   // she sells, she does not buy
            KeepPrices(client);
            client.onDealAccepted = (Action)Delegate.Combine(client.onDealAccepted, (Action)(() => StayWhileStock(client)));
            return client;
        }

        /// <summary>
        /// The game ends a seller's visit once the counters hold nothing of hers (StoreClientInstance.IsClientBusinessDone),
        /// but her other board pages are hidden grids: while they hold stock, her "all done" line is the game's after-buy line,
        /// which does not send her away. Runs in OnDealAccepted, before that check.
        /// </summary>
        private static void StayWhileStock(StoreClient client)
        {
            try
            {
                client.allDoneDialogue = VexBoard.HasHiddenStock() ? StoreClientDialogList.CreateAfterBuyingFromClientDialog(client.displayName) : null;
            }
            catch (Exception e)
            {
                client.allDoneDialogue = null;
                Gsx.Log.Error("Vex's board pages: " + e.Message);
            }
        }

        private static bool PlayerOwns(string id)
        {
            if (EmporiumEntry.Instance == null) return false;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllOwnedItems())
                if (item != null && item.identifier == id) return true;
            return false;
        }

        private static GameItem parcelHung;   // tonight's parcel: bought if owned when she leaves

        private static void HangStock()
        {
            parcelHung = null;
            int tier = Progression.Tier;
            var stock = new List<Offer>(Stock);
            var sections = new List<List<(GameItem item, int basePrice)>> { new List<(GameItem, int)>() };
            if (VexEvents.IsActive(VexEvents.SPECIAL) && tier >= 2)
            {
                // Special stock night: an Aurora, hung first on page 1.
                stock.Insert(0, Sell(Guns.GILDED_PISTOL, 2, VexEvents.AURORA_PRICE));
            }
            if (VexEvents.IsActive(VexEvents.SYNDICATE) && ProbablyNuclear.Enabled)
            {
                // Syndicate stock night (ProbablyNuclear): its gear first on page 1; an id it no longer has is left out.
                var syndicate = new List<Offer>();
                foreach (var (id, offerTier, price, count) in ProbablyNuclear.SyndicateStock)
                {
                    if (!ProbablyNuclear.Has(id)) continue;
                    for (int i = 0; i < count; i++) syndicate.Add(Sell(id, offerTier, price));
                }
                stock.InsertRange(0, syndicate);
            }
            foreach (Offer offer in stock)
            {
                if (offer.id == null)   // NextPage()
                {
                    sections.Add(new List<(GameItem, int)>());
                    continue;
                }
                var queue = sections[sections.Count - 1];
                // maxTier is not applied here: the board has pages (VexBoard), so nothing is dropped for lack of room.
                if (offer.tier > tier) continue;
                if (offer.id == VexPoster.ITEM_VEX && !VexPoster.ForSale()) continue;
                if (offer.id == Guide.ITEM_ID && PlayerOwns(Guide.ITEM_ID)) continue;   // one is enough
                if (offer.id == STORAGE_BAY && PlayerOwns(STORAGE_BAY)) continue;
                if (offer.id == Workshop.PRESS_CASELESS && !ProbablyNuclear.Enabled) continue;
                if (offer.id == RareMaterials.PARCEL && !RareMaterials.ParcelForSale()) continue;   // one a week
                if (LimitedChip.Is(offer.id) && tier > LimitedChip.LAST_TIER) continue;   // early-game copies only
                // The printer comes with its instruction note, like the vanilla ones. One item that fails is left out, not the board.
                GameItem item = null;
                try
                {
                    item = offer.id == PRINTER ? PreBuiltItemHelper.CreatePrinter() : Gsx.Make(offer.id);
                }
                catch (Exception e)
                {
                    Gsx.Log.Error("Vex's stock item " + offer.id + " could not be made: " + e);
                }
                if (item == null)
                {
                    Gsx.Log.Error("Unknown item in Vex's stock: " + offer.id);
                    continue;
                }
                if (offer.id == RareMaterials.PARCEL) parcelHung = item;
                queue.Add((item, offer.basePrice));
            }
            // each section starts a page of the board (VexBoard); nothing is left out.
            VexBoard.Hang(sections, (item, basePrice) => ApplyPrice(item, basePrice));
        }

        /// <summary>The price sheet on the left wall opens the negotiation screen (Dr. Jackson's tablet).</summary>
        private static void EnsurePriceSheet()
        {
            if (priceSheet != null) return;
            priceSheet = new GameObject("GsxVexPriceSheet");
            // Same spot as his sheet: the scene is 960x540 at 100 px per unit, centered on 0,0.
            priceSheet.transform.position = new Vector3(-2.6f, 1.35f, 0f);
            priceSheet.AddComponent<BoxCollider2D>().size = new Vector2(0.9f, 1f);
            Interactable interactable = priceSheet.AddComponent<Interactable>();
            interactable.isControlable = false;
            interactable.doNotOutline = true;
            priceSheet.AddComponent<StoreTablet>();
            priceSheet.AddComponent<TooltipContainer>().content = OrderBookLine() + "\n" + Gsx.L("shop_sheet_note");
        }

        // A mod that chains several places a night may travel on without calling Leave: leave on the next arrival.
        private static void LeaveIfStillHere(string locationId)
        {
            if (visiting && locationId != LOCATION_ID) Leave();
        }

        private static void Leave()
        {
            visiting = false;
            try { EmptyCounters(); }
            finally
            {
                // Always, even if a step above failed: the counters, credits and board tab are the store's own by day.
                VexBoard.DestroyChrome();
                MapUIManager map = MapUIManager.Instance;
                if (map != null)
                {
                    map.ResetCreditDisplayPosition();
                    map.DeactivateClientOutsideStore();
                }
                if (priceSheet != null)
                {
                    UnityEngine.Object.Destroy(priceSheet);
                    priceSheet = null;
                }
            }
        }

        private static void EmptyCounters()
        {
            if (parcelHung != null && GeneralHelper.IsItemOwned(parcelHung)) RareMaterials.ParcelBought();
            parcelHung = null;
            EmporiumEntry shop = EmporiumEntry.Instance;
            MapUIManager map = MapUIManager.Instance;
            if (shop == null || map == null) return;

            StopTalking();
            Range.OnLeave();
            if (NegociationUIManager.Instance != null) NegociationUIManager.Instance.CloseUI();

            List<GameItem> owned = new List<GameItem>();
            foreach (GameGridInventory counter in new[] { shop.frontInvinvElement, shop.backInvinvElement })
            {
                foreach (GameItem item in new List<GameItem>(counter.childItems))
                {
                    if (GeneralHelper.IsItemOwned(item))
                    {
                        item.CloseContentWindow(includeChildren: true);
                        counter.Expel(item);
                        owned.Add(item);
                    }
                }
            }
            owned.AddRange(VexBoard.Close());   // the other pages of her board: her stock goes, the player's comes home
            shop.ResetFrontCounterGrid();
            shop.ClearFrontInv();   // Vex's unsold stock
            shop.ClearBackInv();
            map.TransferCounterToBackInv();
            // Bag and hands: the game brings them home after this callback (other mods hook that step); RescuePockets takes what is left.
            foreach (GameItem item in owned) VexReturns.BringHome(item, shop);
            foreach (GameItem item in new List<GameItem>(shop.afterhourInventory.childItems))
                VexReturns.BringHome(item, shop);
        }

        // ---- panel ------------------------------------------------------------

        // No panel of our own: Dr. Jackson's panel is reused (only a Return button; the game opens a location's
        // panelObject right after onArrive). BuildPanel is the fallback if it cannot be found: an empty window.
        private static DelegateAfterhourLocation location;

        private static void UseMerchantPanel()
        {
            if (location != null && MapUIManager.Instance != null)
            {
                location.panelObject = MapUIManager.Instance.UIUpgradeMerchantPanel;
            }
        }

        private static void BuildPanel(CustomUIBuilder ui)
        {
            ui.SetSize(220f, 90f);
        }

        // ---- Vex's speech bubble -------------------------------------------------
        // DialogUIManager.PlayClientSingleText shows the client bubble but nothing in the game ever hides it, so each
        // line is hidden after a reading time. The token cancels the pending steps of an older series.
        private static int talkToken;

        /// <summary>Seconds a line stays up: 3 s + about 4 s per 100 characters, at most 9 s.</summary>
        private static float ReadingTime(string text) => Math.Min(9f, 3f + text.Length * 0.04f);

        /// <summary>onLast runs as the last line shows, unless she was cut off or the player left.</summary>
        internal static void SayInTurn(List<string> lines, Action onLast = null)
        {
            int token = ++talkToken;
            SayNext(lines, 0, token, onLast);
        }

        private static void SayNext(List<string> lines, int index, int token, Action onLast)
        {
            DialogUIManager ui = DialogUIManager.Instance;
            if (token != talkToken || ui == null) return;
            if (index >= lines.Count)
            {
                ui.HideBubbles();
                return;
            }
            try
            {
                if (PlayerStore.Instance?.currentClientInstance == null) return;
                ui.SetClientBubbleColor();   // Vex's neon colors (VexBubble)
                ui.PlayClientSingleText(lines[index]);
                QueueNext(ReadingTime(lines[index]), () => SayNext(lines, index + 1, token, onLast));
                if (index == lines.Count - 1) onLast?.Invoke();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Vex's speech bubble failed: " + e);
            }
        }

        // ModHelper.Delay: the coroutine belongs to the mod, so the game stops it when the mod is switched off (one on
        // DialogUIManager needs the "threads" capability). Own method: without Delay the exception lands in SayNext's catch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void QueueNext(float seconds, Action next)
        {
            ModHelper.Delay(Gsx.MOD_ID, seconds, next);
        }

        internal static void StopTalking()
        {
            talkToken++;
            DialogUIManager.Instance?.HideBubbles();
        }

        /// <summary>Her lines on arrival: the next step of the ladder (with the black market
        /// warning if she sends her buyers), then the order book.</summary>
        private static List<string> StatusLines()
        {
            int tier = Progression.Tier;
            string step;
            if (tier >= 3)
            {
                step = Gsx.L("shop_vex_status_max");
            }
            else
            {
                int next = tier + 1;
                step = Progression.IsSigned(next)
                    // signed, but no cover: neither gun permit N nor enough Black Market reputation
                    ? Gsx.L("shop_vex_status_cover_missing", next, Progression.BLACK_MARKET_REP[next], Progression.BlackMarketRep)
                    : Gsx.L("shop_vex_status_contract_missing", next);
            }
            var lines = new List<string>();
            if (!VexPhone.CardGiven)
            {
                // A game where she never came to the store (contract signed first): her card is handed over here, once.
                VexPhone.GiveCard(atStore: false);   // on her counter (the back counter), like at the store
                lines.Add(Gsx.L("shop_vex_card", VexPhone.NUMBER));
            }
            FriesStory.VexLine(lines);   // the maker's claimant asked her about FR1-ES
            if (VexEvents.IsActive(VexEvents.SPECIAL) && tier >= 2) lines.Add(Gsx.L("shop_vex_event_special"));
            else if (VexEvents.IsActive(VexEvents.SYNDICATE) && ProbablyNuclear.Enabled) lines.Add(Gsx.L("shop_vex_event_syndicate"));
            else if (VexEvents.IsActive(VexEvents.DISCOUNT)) lines.Add(Gsx.L("shop_vex_event_discount", VexEvents.DISCOUNT_PERCENT));

            // Neon Undertow enabled: now and then she points at its Brinewake boarding crews (they buy guns at the Store).
            if (NeonLink.Enabled && (NeonLink.ForceVexLine || RNG.Roll(NeonLink.VEX_LINE_CHANCE)))
            {
                NeonLink.ForceVexLine = false;
                lines.Add(Gsx.L("shop_vex_brinewake"));
            }
            // ProbablyNuclear enabled: now and then she says its C-20R takes her attachments (OverlayData: c20r).
            else if (ProbablyNuclear.Enabled && RNG.Roll(ProbablyNuclear.VEX_LINE_CHANCE))
            {
                lines.Add(Gsx.L("shop_vex_syndicate"));
            }
            // The first night at her board (VexBoard): what is on which page and how to turn it, once per game.
            if (VexBoard.PageCount > 1 && !ModHelper.GetModDataBool(Gsx.MOD_ID, "vex_board_sorted_told", false))
            {
                ModHelper.SetModDataBool(Gsx.MOD_ID, "vex_board_sorted_told", true);
                lines.Add(Gsx.L("shop_vex_board_pages"));
            }
            lines.Add(step);
            if (Progression.ShadyTier > 0)
            {
                lines.Add(Gsx.L("shop_vex_status_shady"));   // black market route: her buyers, the risk
            }
            else if (VexPapers.AnyBothStreams())
            {
                lines.Add(Gsx.L("shop_vex_status_papers"));  // permit route: her buyers still come, without papers
            }
            lines.Add(OrderBookLine());
            return lines;
        }

        private static string OrderBookLine()
        {
            return Progression.Discount >= Progression.MAX_DISCOUNT
                ? Gsx.L("shop_vex_book_max", Progression.OrderPoints, Progression.Discount)
                : Progression.Discount <= 0   // no "up to 0% off" before the first step
                ? Gsx.L("shop_vex_book_none", Progression.OrderPoints, Progression.PointsToNextStep)
                : Gsx.L("shop_vex_book", Progression.OrderPoints, Progression.Discount, Progression.PointsToNextStep);
        }
    }
}
