namespace GunsmithExpansion
{
    /// <summary>
    /// Impulse weapons, one per rank, built like the game's Tazer and Stun Baton: WEAPON + MELEE_WEAPON items, not
    /// firearms (no ADV_GUN_TAG: gun orders and permits never see them) and no combat ability (the game's own stun
    /// weapons have none). They sell to the close-quarters buyer that follows a delivered gun order
    /// (StoreClientListGun.MELEE_BUDGET 60/120/250 against the sell price, value + 15% retail) and to the
    /// game's WEAPON buyers. Made by printer chips (Production).
    /// </summary>
    internal static class Impulse
    {
        public const string PROD = "gsx_stun_prod";
        public const string BATON = "gsx_shock_baton";
        public const string PISTOL = "gsx_pulse_pistol";

        public static readonly string[] WEAPONS = { PROD, BATON, PISTOL };

        // Parts dropped on a weapon, like a gun part on a gun (the game's weapons have no attachment slots here).
        public const string BATTERY = "gsx_impulse_battery";
        public const string DELIMITER = "gsx_voltage_delimiter";
        public static readonly string[] PARTS = { BATTERY, DELIMITER };

        private sealed class Part { public string id, tag; public string[] weapons; public int contraband; }

        private static readonly Part[] Fits =
        {
            // not on the prod (would outprice the baton) nor the pistol (would lose its close-quarters buyer)
            new Part { id = BATTERY, weapons = new[] { BATON }, tag = "GSX_IMPULSE_BATTERY_TAG" },
            // lethal for good: the weapon stays contraband 2, like a converted less-lethal gun; the baton already has a harm mode
            new Part { id = DELIMITER, weapons = new[] { PROD, PISTOL }, tag = "GSX_IMPULSE_LETHAL_TAG", contraband = 2 },
        };

        public static void Register() => ModHook.OnCreateTooltipLate += AddTooltip;
        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddTooltip;

        public static void RegisterItems(ModItemDirectory dir)
        {
            // printed two at a time from 43-45 of material (Production.cs); the weapon gains the part's value
            dir.Add(BATTERY, () => PartItem(Fits[0], 60, 0));
            dir.Add(DELIMITER, () => PartItem(Fits[1], 60, 1));
            // value: under the close-quarters budget of its rank once the 15% retail markup is on (50 x 1.15 = 58 <= 60)
            dir.Add(PROD, () => Weapon(PROD, 50, 0));
            // contraband 1 like the game's Stun Baton (it also has a harm mode); 100 x 1.15 = 115 <= 120
            dir.Add(BATON, () => Weapon(BATON, 100, 1));
            // not contraband, like the game's Tazer; 210 x 1.15 = 242 <= 250
            dir.Add(PISTOL, () => Weapon(PISTOL, 210, 0));
        }

        private static GameItem Weapon(string id, long value, int contraband)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.SetGameItemType("WEAPON");
            item.SetGameItemType("MELEE_WEAPON");
            item.SetValue(value);
            if (contraband > 0) ContrabandHelper.InitContrabandItem(item, contraband);
            return item;
        }

        private static GameItem PartItem(Part spec, long value, int contraband)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(spec.id).SetSpriteAndShapeFromMod(Gsx.MOD_ID, spec.id);
            item.name = Gsx.L(spec.id + "_name");
            item.shortDescription = Gsx.L(spec.id + "_desc");
            item.SetGameItemType("TOOL");
            item.SetValue(value);
            if (contraband > 0) ContrabandHelper.InitContrabandItem(item, contraband);
            AudioHelper.InitSolidMetal(item);
            item.mayThisTargetItemFunc = (GameItem s, GameItem t) => CanFit(spec, s, t);
            item.canThisTargetItemFunc = (GameItem s, GameItem t) => CanFit(spec, s, t);
            item.onThisTargetItemFunc = (GameItem s, GameItem t) => Fit(spec, s, t);
            return item;
        }

        private static bool CanFit(Part spec, GameItem part, GameItem weapon) =>
            part != null && weapon != null && System.Array.IndexOf(spec.weapons, weapon.identifier) >= 0 &&!weapon.IsTag(spec.tag)
            && GeneralHelper.IsItemOwned(part, weapon);

        private static void Fit(Part spec, GameItem part, GameItem weapon)
        {
            if (!CanFit(spec, part, weapon)) return;
            weapon.EnableTag(spec.tag);
            weapon.unitValue += part.unitValue;
            if (spec.contraband > 0) ContrabandHelper.InitContrabandItem(weapon, spec.contraband);
            part.Destroy();
            EmporiumAudioPlayer.Instance?.ratchet.Play();
        }

        private static void AddTooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null) return;
            foreach (Part spec in Fits)
                if (item.IsTag(spec.tag))
                    builder.AddLine(Gsx.L(spec.id + "_fitted"),
                        color: spec.contraband > 0 ? RenderHandler.ColorPalette.LightRed : RenderHandler.ColorPalette.LightCyan);
        }
    }
}
