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
            ModHook.OnWakingUpLate += Perks.OnWakingUp;

            Perks.Register();
            Progression.Register();
            Workshop.Register();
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
            ReservedMods.Register();
            Crates.Register();   // odds line of the collector's crate
            Fries.Register();
            ChipPouch.Register();
            PrinterCycle.Register();   // the printer's cycle: Chip Pouch and Autoloader
            AmmoCase.Register();       // empty cases also go in the game's Gunsmith Storage
            Autoloader.Register();
            Bench.Register();   // cost line of the refurbishing bench
#if GSX_RANGE
            Range.Register();   // Vex's shooting range
#endif
            AttachmentInfo.Register();   // slot and guns in an attachment's tooltip
            ProbablyNuclear.Register();   // ProbablyNuclear's Cybersun pen: our salvage line
            DevMenu.Register();
            Gsx.Log.Log("Enabled.");
        }

        public void OnDisable()
        {
            ModHook.OnModItemDirectoryInit -= RegisterItems;
            ModHook.OnNewGameStarted -= Perks.OnNewGameStarted;
            ModHook.OnWakingUpLate -= Perks.OnWakingUp;
            Perks.Unregister();
            Progression.Unregister();
            Workshop.Unregister();
            VexIntro.Unregister();
            ArmoryRecipes.Unregister();
            ArmoryNeon.Unregister();
            Rebalance.Unregister();
            RemovedItems.Unregister();
            VexPoster.Unregister();
            TooltipFix.Unregister();
            LessLethal.Unregister();
            Commission.Unregister();
            DevMenu.Unregister();
            VexEvents.Unregister();
            StationNews.Unregister();
            VexPhone.Unregister();
            VexCats.Unregister();
            ReservedMods.Unregister();
            Crates.Unregister();
            Fries.Unregister();
            ChipPouch.Unregister();
            PrinterCycle.Unregister();
            AmmoCase.Unregister();
            Autoloader.Unregister();
            Bench.Unregister();
#if GSX_RANGE
            Range.Unregister();
#endif
            AttachmentInfo.Unregister();
            ProbablyNuclear.Unregister();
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
            LessLethal.RegisterItems(dir);
            GunRack.RegisterItems(dir);
            Guide.RegisterItems(dir);
            VexPhone.RegisterItems(dir);
            VexCats.RegisterItems(dir);
            ReservedMods.Apply();   // the game's directories are usually up by now; again before each game
        }
    }
}
