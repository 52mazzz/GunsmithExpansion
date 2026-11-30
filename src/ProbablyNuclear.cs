using System.Collections.Generic;

namespace GunsmithExpansion
{
    /// <summary>ProbablyNuclear (by Lord), when it is enabled: the items of it this mod knows. Read by id only, never through
    /// its assembly; nothing of it is saved in our data, so either mod can be removed on its own.</summary>
    internal static class ProbablyNuclear
    {
        public const string MOD_ID = "probably_nuclear";
        public const string C20R = "c20r";
        public const string COBRA = "cobra";
        public const string CASELESS_AMMO = "light_pistol_ammo_caseless";
        public const string C20R_MAGAZINE = "22mm_mag_smg";
        public const string MINIBOMB = "minibomb";   // WEAPON + MUNITION like the game's explosives: Vex's explosives order takes it
        public const string SYNDICATE_CRATE = "loot_crate_syndicate";   // its prebuilt crate, opened by its EMAG only
        public const int SYNDICATE_CRATE_CHANCE = 1;   // % of our weapon crates at Vex's rank 3 (crate EV 209 -> 220)

        /// <summary>Vex's Syndicate stock night (VexEvents.SYNDICATE): id, Progression tier = its contraband level, price at
        /// her usual mark-ups (guns 1.75 x, attachments 1.4 x, rounds 1.3 x the value it gives them: 220, 310, 45, 24).</summary>
        public static readonly (string id, int tier, int price, int count)[] SyndicateStock =
        {
            (COBRA, 2, 385, 1), (CASELESS_AMMO, 2, 31, 4), (C20R, 3, 545, 1), (C20R_MAGAZINE, 3, 63, 1),
        };

        public static bool Has(string id) => DirectoryMaster.Has<GameItem>(id);
        public const string CYBERSUN_PEN = "cybersun_pen";
        public const int VEX_LINE_CHANCE = 35;   // % of Vex's visits she mentions the C-20R, like her Brinewake line

        public static bool Enabled => ModLoader.IsModEnabled(MOD_ID);

        // Its guns in our weapon crate, as rare as the game's SMG there (weapon crate EV 209 -> 211, Vex price 450).
        private static readonly (string, int)[] CrateGuns = { (COBRA, 4), (C20R, 2) };

        /// <summary>The weapon crate's table, plus its guns while it is enabled (rolled at opening: nothing of it is saved).</summary>
        public static IList<(string, int)> WithSyndicateGuns(List<(string, int)> table)
        {
            if (!Enabled) return table;
            var all = new List<(string, int)>(table);
            foreach (var (id, weight) in CrateGuns)
            {
                if (Has(id)) all.Add((id, weight));
            }
            return all;
        }

        /// <summary>At rank 3, now and then, a weapon crate holds its Syndicate crate instead (null otherwise).</summary>
        public static GameItem RollSyndicateCrate()
        {
            if (!Enabled || Progression.Tier < 3 || !RNG.Roll(SYNDICATE_CRATE_CHANCE)) return null;
            return MakeSyndicateCrate();
        }

        internal static GameItem MakeSyndicateCrate()
        {
            try
            {
                return PreBuiltItemHelper.preBuiltItems.TryGetValue(SYNDICATE_CRATE, out System.Func<GameItem> make) && make != null ? make() : null;
            }
            catch (System.Exception e) { Gsx.Log.Error("Syndicate crate: " + e); return null; }
        }

        public static void Register() => ModHook.OnCreateTooltipLate += AddPenLine;
        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddPenLine;

        /// <summary>The Cybersun pen is the game's screwdriver underneath, so it salvages attachments too
        /// (ScrewdriverSalvagePatch), but its own description replaces the line that says so.</summary>
        private static void AddPenLine(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null || item.identifier != CYBERSUN_PEN || !Enabled) return;
            string line = Gsx.L("salvage_screwdriver_desc");
            if (item.shortDescription != null && item.shortDescription.Contains(line)) return;
            builder.AddLine(line, color: RenderHandler.ColorPalette.White);
        }

        /// <summary>Its C-20R with its own sprite: our attachment positions (OverlayData) are measured on that sprite.</summary>
        public static bool IsC20r(GameItem gun) =>
            gun != null && gun.identifier == C20R && gun.useSpriteFromMod && gun.spriteAtlasPath == MOD_ID && Enabled;
    }
}
