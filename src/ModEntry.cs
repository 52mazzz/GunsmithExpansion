namespace GunsmithExpansion
{
    /// <summary>Gunsmith Expansion entry point. Registers through the game's modding API (hooks + ModHelper); Harmony
    /// patches only where the API has no hook, applied by the mod loader (PatchAll) without a declared capability.</summary>
    public class ModEntry : IMod
    {
        public void Init(ModManifest manifest)
        {
            Gsx.Log = new ModLog(manifest);
        }

        public void OnEnable()
        {
            ModHook.OnModItemDirectoryInit += RegisterItems;
            ModHook.OnNewGameStarted += Perks.OnNewGameStarted;
            // sprites made from the game's own are rebuilt from the player's copy (no game asset shipped)
            SpriteRecipes.TryBuild();
            ModHook.OnGoingSleepLate += Perks.OnNightEnd;

            Perks.Register();
            Progression.Register();
            Workshop.Register();
            SammWeapons.Register();
            NightShop.Register();
            VexEvents.Register();
            StationNews.Register();
            VexPhone.Register();
            VexCats.Register();
            VexIntro.Register();
            ArmoryRecipes.Register();
            ArmoryNeon.Register();
            Rebalance.Register();
            RemovedItems.Register();
            VexPoster.Register();
            TooltipFix.Register();
            LessLethal.Register();
            Commission.Register();
            Patron.Register();   // the Patron, after the buyout
            Appraisal.Register();   // antique guns in the game's appraisal service
            ReservedMods.Register();
            SavedShapesPatch.Register();
            Production.Register();   // modules saved 1 x 1 get their bar back
            Crates.Register();   // odds line of the collector's crate
            Fries.Register();
            FriesStory.Register();   // FR1-ES reactions, display case call-outs, recall story
            ChipPouch.Register();
            PrinterCycle.Register();   // the printer's cycle: Chip Pouch and Autoloader
            AmmoCase.Register();       // empty cases also go in the game's Gunsmith Storage
            Autoloader.Register();
            Bench.Register();   // cost line of the refurbishing bench
            Range.Register();   // Vex's shooting range
            AttachmentInfo.Register();   // slot and guns in an attachment's tooltip
            ProbablyNuclear.Register();   // ProbablyNuclear's Cybersun pen: our salvage line
            ChipPreview.Register();   // picture of the printed item in any printer chip's tooltip
            ChemFilament.Register();   // starch line on liquid containers
            LimitedChip.Register();   // name of the used-up copy's machine tag
            RareMaterials.Register();   // name of the perfect-ingot machine tag
            FactionArms.Register();   // faction gun lots on the store PC
            ChemAmmo.Register();   // chemical rounds: tooltips, their buyer
            Impulse.Register();   // fitted battery / delimiter lines
            Explosives.Register();   // charge mold line, Vex's explosives orders
            Finish.Register();   // finish challenges: sales of each model
            DevMenu.Register();
            Gsx.Log.Log("Enabled.");
        }

        public void OnDisable()
        {
            ModHook.OnModItemDirectoryInit -= RegisterItems;
            ModHelper.RemoveGunModPlacements(Gsx.MOD_ID);
            ModHook.OnNewGameStarted -= Perks.OnNewGameStarted;
            ModHook.OnGoingSleepLate -= Perks.OnNightEnd;
            Perks.Unregister();
            Progression.Unregister();
            Workshop.Unregister();
            SammWeapons.Unregister();
            VexIntro.Unregister();
            ArmoryRecipes.Unregister();
            ArmoryNeon.Unregister();
            Rebalance.Unregister();
            RemovedItems.Unregister();
            VexPoster.Unregister();
            TooltipFix.Unregister();
            LessLethal.Unregister();
            Commission.Unregister();
            Patron.Unregister();
            Appraisal.Unregister();
            DevMenu.Unregister();
            VexEvents.Unregister();
            StationNews.Unregister();
            VexPhone.Unregister();
            VexCats.Unregister();
            ReservedMods.Unregister();
            SavedShapesPatch.Unregister();
            Production.Unregister();
            Crates.Unregister();
            Fries.Unregister();
            FriesStory.Unregister();
            ChipPouch.Unregister();
            PrinterCycle.Unregister();
            AmmoCase.Unregister();
            Autoloader.Unregister();
            Bench.Unregister();
            Range.Unregister();
            AttachmentInfo.Unregister();
            ProbablyNuclear.Unregister();
            ChipPreview.Unregister();
            ChemFilament.Unregister();
            FactionArms.Unregister();
            ChemAmmo.Unregister();
            Impulse.Unregister();
            Explosives.Unregister();
            Finish.Unregister();   // challenges, notices, animated finishes' ticker
            NightShop.Unregister();
            ModHelper.RemoveAfterhourLocations(Gsx.MOD_ID);
        }

        private static void RegisterItems(ModItemDirectory dir)
        {
            SpriteRecipes.TryBuild();   // before any item takes its sprite
            Guns.RegisterItems(dir);
            GunMods.RegisterItems(dir);
            Ammo.RegisterItems(dir);
            Crates.RegisterItems(dir);
            Crucible.RegisterItems(dir);
            SammWeapons.RegisterItems(dir);
            Printing.RegisterItems(dir);
            Workshop.RegisterItems(dir);
            Production.RegisterItems(dir);
            Bench.RegisterItems(dir);
            Caliber.RegisterItems(dir);
            Commission.RegisterItems(dir);
            PrintedParts.RegisterItems(dir);   // printed gun parts, chip pouch
            ChipPouch.RegisterItems(dir);
            MaterialBin.RegisterItems(dir);
            Autoloader.RegisterItems(dir);
            AmmoCase.RegisterItems(dir);
            RareMaterials.RegisterItems(dir);   // Vex's tagged parcel
            LessLethal.RegisterItems(dir);
            FactionArms.RegisterItems(dir);   // the epilogue letter (slip)
            Patron.RegisterItems(dir);   // his list (slip)
            Appraisal.RegisterItems(dir);   // antique appraisal guide
            FriesStory.RegisterItems(dir);   // corpo data chip
            Impulse.RegisterItems(dir);
            ChemFilament.RegisterItems(dir);   // filament die
            LimitedChip.RegisterItems(dir);   // cheap copies of early chips
            ChemAmmo.RegisterItems(dir);   // charge capsule, chemical rounds
            AmmoChips.RegisterItems(dir);   // presses for special rounds
            Explosives.RegisterItems(dir);   // charge mold, raw and improvised charges, explosives chips
            VanillaChips.RegisterItems(dir);   // chips for the game's attachments and guns
            GunRack.RegisterItems(dir);
            Guide.RegisterItems(dir);
            VexPhone.RegisterItems(dir);
            VexCats.RegisterItems(dir);
        }
    }
}
