namespace GunsmithExpansion
{
    /// <summary>FR1-ES's save, the corpo data chip she spits out: dropped on any owned weapon, she lives in it (voice and
    /// reactions; the face stays on an FR1-ES body). The screwdriver takes her back out. Two saved tags and no slot: the
    /// special slot is missing on the revolver, stun guns and melee weapons.</summary>
    internal static class FriesSoul
    {
        /// <summary>On the weapon she lives in; its int is that weapon's contraband level before her (a permit's level
        /// if one covered it).</summary>
        public const string DISK = "GSX_FRIES_DISK";
        /// <summary>On an FR1-ES body she left: mute, screen off.</summary>
        public const string EMPTY = "GSX_FRIES_EMPTY";
        private const string OFF = Fries.ID + "_off";

        public static bool Is(GameItem item) =>
            item != null && (item.IsTag(DISK) || (item.identifier == Fries.ID && !item.IsTag(EMPTY)));

        /// <summary>On load, after the game's ReapplyPermits. Weapons are made again from their id: the tags come back,
        /// the voice list does not.</summary>
        public static void TrackAll()
        {
            if (EmporiumEntry.Instance == null) return;
            foreach (GameItem i in EmporiumEntry.Instance.GetAllItems())
            {
                if (i == null || !i.IsTag(DISK)) continue;
                Fries.Track(i);
                Hold(i);
            }
        }

        /// <summary>Morning, after the game hands out new permits (StoreShutterButton.HandlePermit).</summary>
        public static void HoldAll()
        {
            if (EmporiumEntry.Instance == null) return;
            foreach (GameItem i in EmporiumEntry.Instance.GetAllItems())
            {
                if (i != null && i.IsTag(DISK)) Hold(i);
            }
        }

        /// <summary>A firearm permit does not cover a stolen corpo save: the weapon holding her stays contraband at
        /// her level, whatever the permits. Her own body keeps the game's rules.</summary>
        private static void Hold(GameItem gun)
        {
            if (gun.identifier == Fries.ID) return;
            if (ContrabandHelper.GetRestrictedLevel(gun) > 0) PermitHelper.RemoveRestrictedClass(gun);
            if (ContrabandHelper.GetContrabandLevelInInt(gun) < FriesStory.CHIP_CONTRABAND)
                ContrabandHelper.InitContrabandItem(gun, FriesStory.CHIP_CONTRABAND);
        }

        public static void SetUpChip(GameItem chip)
        {
            chip.mayThisTargetItemFunc = CanHost;
            chip.canThisTargetItemFunc = CanHost;
            chip.onThisTargetItemFunc = (s, t) => FriesVoice.Safe("plug", () => Plug(s, t));
        }

        /// <summary>The game's screwdriver only reaches ADV guns: added for any weapon holding her (melee, stun guns).</summary>
        public static void SetUpScrewdriver(GameItem tool)
        {
            tool.mayThisTargetItemFunc = (System.Func<GameItem, GameItem, bool>)System.Delegate.Combine(tool.mayThisTargetItemFunc, (System.Func<GameItem, GameItem, bool>)Holds);
            tool.canThisTargetItemFunc = (System.Func<GameItem, GameItem, bool>)System.Delegate.Combine(tool.canThisTargetItemFunc, (System.Func<GameItem, GameItem, bool>)Holds);
            tool.onThisTargetItemFunc = (System.Action<GameItem, GameItem>)System.Delegate.Combine(tool.onThisTargetItemFunc,
                (System.Action<GameItem, GameItem>)((s, t) => FriesVoice.Safe("unplug", () => Unplug(t))));
        }

        private static bool Holds(GameItem tool, GameItem t) => t != null && t.IsTag(DISK) && GeneralHelper.IsItemOwned(t);

        private static bool CanHost(GameItem chip, GameItem t) =>
            t != null && t.IsGameItemType("WEAPON") && !Is(t) && GeneralHelper.IsItemOwned(t);

        private static void Plug(GameItem chip, GameItem gun)
        {
            chip.Destroy();
            // a permit-covered gun reads 0: keep its permit's level
            int covered = ContrabandHelper.GetRestrictedLevel(gun);
            int before = covered > 0 ? covered : ContrabandHelper.GetContrabandLevelInInt(gun);
            gun.ModifyTag(DISK, s => s.Enable().SetInt(before));
            Hold(gun);   // the inspection finds the chip inside and seizes the gun with her
            string kind = Kind(gun);
            if (kind == "home")
            {
                gun.DisableTag(EMPTY);
                Screen(gun, Fries.ID);
            }
            LeaveBodies();   // a save from before her chip moved: the old body still talked
            Fries.Track(gun);
            Say(gun, "fries_soul_" + kind);
            Gsx.Log.Log("FR1-ES: plugged into " + gun.identifier + ".");
        }

        /// <summary>From the screwdriver. Her chip comes back to the store.</summary>
        public static void Unplug(GameItem gun)
        {
            if (gun == null || !gun.IsTag(DISK)) return;
            if (FriesStory.PlaceChip() == null)
            {
                Gsx.Log.Log("FR1-ES: no room for her chip; she stays in " + gun.identifier + ".");
                return;
            }
            int before = gun.GetTagReadonly(DISK).GetInt();
            gun.DisableTag(DISK);
            // its own level back, then today's permits
            if (ContrabandHelper.GetRestrictedLevel(gun) > 0) PermitHelper.RemoveRestrictedClass(gun);
            if (before > 0) ContrabandHelper.InitContrabandItem(gun, before);
            else ContrabandHelper.RemoveContrabandStatus(gun);
            PermitHelper.OnNewItemCreated(gun);
            if (gun.identifier == Fries.ID) Empty(gun);
            Say(gun, "fries_soul_out");   // last words from where she was
            Gsx.Log.Log("FR1-ES: unplugged from " + gun.identifier + ".");
        }

        /// <summary>She left for her chip: every FR1-ES body of the player's goes dark.</summary>
        public static void LeaveBodies()
        {
            foreach (GameItem g in FriesStory.AllFries())
            {
                if (g.identifier == Fries.ID && !g.IsTag(DISK) && GeneralHelper.IsItemOwned(g)) Empty(g);
            }
        }

        private static void Empty(GameItem body)
        {
            body.EnableTag(EMPTY);
            Screen(body, OFF);
        }

        private static void Screen(GameItem body, string sprite)
        {
            body.SetSpriteAndShapeFromMod(Gsx.MOD_ID, sprite);
            if (body is GameItemElement e && !e.IsDestroyed()) e.ValidatePartialSprite();
        }

        private static void Say(GameItem from, string key)
        {
            if (from is GameItemElement e && !Fries.ScreenOpen()) FriesVoice.Say(e, Gsx.L(key), true, canHush: false);
        }

        private static string Kind(GameItem gun)
        {
            switch (gun.identifier)
            {
                case Fries.ID: return "home";
                case "stun_gun": case "tazer": case "stun_baton":
                case "gsx_stun_prod": case "gsx_shock_baton": case "gsx_pulse_pistol": return "stun";
                case "revolver": case "gsx_hand_cannon": case "gsx_snub_revolver": return "revolver";
                case "shotgun": case "gsx_slug_gun": case "gsx_riot_gun": case "gsx_stampede": return "shotgun";
                case "smg": case "gsx_compact_smg": return "smg";
                case "gsx_carbine": case "gsx_lancet": case "gsx_bastion": case "gsx_pipe_gun": return "rifle";
            }
            return gun.IsGameItemType("MELEE_WEAPON") ? "melee" : gun.IsGameItemType("FIREARM") ? "pistol" : "other";
        }

        /// <summary>For the dev menu: the weapons holding her disk and the bodies she left.</summary>
        public static string Where()
        {
            var at = new System.Collections.Generic.List<string>();
            if (EmporiumEntry.Instance != null)
                foreach (GameItem i in EmporiumEntry.Instance.GetAllItems())
                    if (i != null && (i.IsTag(DISK) || i.IsTag(EMPTY))) at.Add(i.identifier + (i.IsTag(DISK) ? "" : " (left)"));
            return at.Count == 0 ? "no weapon (first body or chip)" : string.Join(", ", at);
        }

        public static readonly string[] LineKeys =
        {
            "fries_soul_rifle", "fries_soul_shotgun", "fries_soul_smg", "fries_soul_revolver", "fries_soul_pistol",
            "fries_soul_melee", "fries_soul_stun", "fries_soul_other", "fries_soul_home", "fries_soul_out",
        };
    }
}
