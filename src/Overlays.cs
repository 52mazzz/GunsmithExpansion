using System;
using System.Collections.Generic;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>Draws attachments on guns like GunModDirectory: a view sprite placed relative to the gun sprite and, for
    /// parts that stick out, extra grid cells added to the gun's shape. Our attachments on vanilla guns use the
    /// attachment's own funcs; any attachment on our guns goes through the gun's slot funcs. Positions and cells come
    /// from OverlayData.g.cs, measured on the real sprites.</summary>
    internal static class Overlays
    {
        private sealed class View
        {
            public string anchor;    // key in OverlayData.Anchors (named after the vanilla attachment it mirrors)
            public string sprite;    // our sprite key, or a vanilla items_mod sprite when vanilla == true
            public bool vanilla;
            public int dx, dy;
            public string shapeAs;   // OverlayData.Shapes key when the view has none of its own (same size, measured)
        }

        private static View V(string anchor, string sprite, int dx = 0, int dy = 0, bool vanilla = false, string shapeAs = null) =>
            new View { anchor = anchor, sprite = sprite, dx = dx, dy = dy, vanilla = vanilla, shapeAs = shapeAs };

        // ---- what each attachment looks like on a gun ------------------------
        // A list per attachment: the first variant with an anchor on the gun is used (pistol vs SMG magazines).

        private static readonly Dictionary<string, View[]> ModViews = new Dictionary<string, View[]>
        {
            { GunMods.HOLO_SIGHT, new[] { V("rds", "gsx_holo_sight_view") } },
            { GunMods.SCOPE_2X, new[] { V("rds", "gsx_scope_2x_view", dx: -8) } },
            { GunMods.MUZZLE_BRAKE, new[] { V("compensator", "gsx_muzzle_brake_view") } },
            { GunMods.HEAVY_SUPPRESSOR, new[] { V("silencer2", "gsx_heavy_suppressor_view") } },
            // Longsight: no handguard, so its own drawn grip views at its own anchor (carbine grip views).
            { GunMods.ANGLED_GRIP, new[] { V("grip_carbine", "gsx_angled_grip_view_carbine"), V("grip", "gsx_angled_grip_view") } },
            // Lamp + light beam; "tac_light" is the laser's anchor, lowered where the beam would cover the gun.
            { GunMods.TACTICAL_LIGHT, new[] { V("tac_light", "gsx_tactical_light_view") } },
            { GunMods.MAG_10_EXT, new[] { V("mag_carbine", "gsx_mag_10_ext_view_carbine"), V("mag_10mm_ext", "gsx_mag_10_ext_view"), V("mag_smg", "gsx_mag_10_ext_view_smg") } },
            { GunMods.FOLDING_STOCK, new[] { V("short_stock", "gsx_folding_stock_view") } },
            { GunMods.BAYONET, new[] { V("compensator", "gsx_bayonet_view", dx: -3, dy: -8) } },   // under the muzzle
            // SMG: the grenade launcher's place and canvas; carbine: a short view clamped to its 14 px handguard.
            { GunMods.MASTERKEY, new[] { V("grip_carbine", "gsx_masterkey_view_carbine"), V("grip", "gsx_masterkey_view", dx: -4) } },
            // drawn like the 2x scope (feet sunk into the rail), same place
            { GunMods.BALLISTIC_SIGHT, new[] { V("rds", "gsx_ballistic_sight_view", dx: -8) } },
            { GunMods.TASER_MODULE, new[] { V("grip_carbine", "gsx_taser_module_view_carbine"), V("grip", "gsx_taser_module_view") } },

            // Vanilla attachments that fit any gun, drawn on our guns.
            { "rds", new[] { V("rds", "rds_view2", vanilla: true) } },
            { "rds_makeshift", new[] { V("rds_makeshift", "rds_makeshift_view", vanilla: true) } },
            { "silencer", new[] { V("silencer", "silencer_view", vanilla: true) } },
            { "silencer2", new[] { V("silencer2", "silencer2_view", vanilla: true) } },
            { "silencer_makeshift", new[] { V("silencer_makeshift", "bottle_view", vanilla: true) } },
            { "compensator", new[] { V("compensator", "compensator_view", vanilla: true) } },
            { "laser", new[] { V("laser", "laser_view", vanilla: true) } },
            { "laser2", new[] { V("laser2", "laser2_view", vanilla: true) } },
            { "laser_toy", new[] { V("laser_toy", "laser_toy_view", vanilla: true) } },
            // Reserved game attachments on the mod guns they fit (ReservedMods), with offsets taken from the game's own
            // (SMG: bipod = grip, launcher = grip - 4; Mk. III: 10mm magazine = extended + 5 down). Longsight: no built-in
            // magazine, every SMG magazine is a view; the grenade launcher (60 px) does not fit its 14 px handguard, so one
            // already mounted is not drawn.
            { "grip", new[] { V("grip_carbine", "gsx_grip_view_carbine", shapeAs: "gsx_angled_grip_view_carbine"), V("grip", "grip_view", vanilla: true) } },
            { "bipod", new[] { V("grip_carbine", "gsx_bipod_view_carbine", shapeAs: "gsx_angled_grip_view_carbine"), V("grip", "bipod_view", vanilla: true) } },
            { "barrel", new[] { V("compensator", "barrel_view", dy: 3, vanilla: true) } },   // own shape (2 cells)
            { "gl", new[] { V("grip", "gl_view", dx: -4, vanilla: true) } },
            { "stock", new[] { V("stock", "stock_view", vanilla: true) } },
            { "short_stock", new[] { V("short_stock", "short_stock_view", vanilla: true) } },
            { "mag_10mm_smg", new[] { V("mag_smg_carbine", "gsx_mag_smg_view_carbine") } },
            { "mag_10mm_smg_high", new[] { V("mag_smg_high_carbine", "gsx_mag_smg_high_view_carbine") } },
            { "mag_10mm_smg_box", new[] { V("mag_smg_box_carbine", "gsx_mag_smg_box_view_carbine") } },
            // Five-Seven: standard and 30-round magazines are in its sprite; the extended one is the game's view, cut to its grip.
            { "mag_22_ext", new[] { V("mag_22_ext_57", "gsx_mag_22_ext_view_57") } },
            { "mag_10mm_ext", new[] { V("mag_10mm_ext", "10mm_mag_ext_view", vanilla: true, shapeAs: "gsx_mag_10_ext_view") } },
            { "mag_10mm", new[] { V("mag_10mm_ext", "10mm_mag_view", dy: -5, vanilla: true) } },
            { "mag_10mm_high", new[] { V("mag_10mm_ext", "10mm_mag_view", dy: -5, vanilla: true) } },
        };

        // Views fitted to one gun: another sprite and/or moved (dx right, dy up); same added cells as the shared view
        // unless the generator says otherwise. Viper .22 (two stacked barrels): its muzzle takes nothing (Guns.NO_MUZZLE);
        // the muzzle views stay for a part an older save keeps when the store is full.
        private static readonly Dictionary<string, Dictionary<string, (string sprite, int dx, int dy)>> GunViews = new Dictionary<string, Dictionary<string, (string, int, int)>>
        {
            { Guns.POCKET_PISTOL, new Dictionary<string, (string, int, int)>
                {
                    { "silencer_view", ("gsx_twin_silencer_view", -1, 0) },
                    { "silencer2_view", ("gsx_twin_silencer2_view", -1, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_twin_heavy_suppressor_view", -1, 0) },
                    // cut bottle taped over both muzzles
                    { "bottle_view", ("gsx_twin_bottle_view", -1, 0) },
                    // 13 rows: both barrels
                    { "compensator_view", ("gsx_twin_compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_twin_muzzle_brake_view", -1, 0) },
                    // feet sunk into the barrel's top as on the other guns; starts where the sights do, clear of the hammer
                    { "gsx_scope_2x_view", ("gsx_scope_2x_view", 7, 2) },
                    // 1 px lower: its body meets the front sight bump (no gap)
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", 7, 1) },
                    // post stays in the upper barrel
                    { "rds_makeshift_view", ("gsx_twin_rds_makeshift_view", -1, 2) },
                    // thin ties on the lower barrel
                    { "laser_toy_view", ("gsx_twin_laser_toy_view", 0, 0) },
                    // sights back against the hammer, lasers back against the trigger guard: no empty pixel between
                    { "rds_view2", ("rds_view2", -1, 0) },
                    { "gsx_holo_sight_view", ("gsx_holo_sight_view", -1, 0) },
                    { "laser_view", ("laser_view", -3, 0) },
                    { "laser2_view", ("laser2_view", -3, 0) },
                } },
            // fitted by mazz in Aseprite
            { Guns.COMPACT_SMG, new Dictionary<string, (string, int, int)>
                {
                    { "gsx_scope_2x_view", ("gsx_scope_2x_view", -5, 0) },
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", -5, 0) },
                    { "silencer_view", ("silencer_view", -1, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -1, 0) },
                    { "compensator_view", ("compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.CARBINE, new Dictionary<string, (string, int, int)>
                {
                    { "silencer_view", ("gsx_silencer_view_carbine", -1, 0) },
                    { "silencer2_view", ("gsx_silencer2_view_carbine", 0, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view_carbine", 0, 0) },
                    { "barrel_view", ("barrel_view", -1, -2) },
                    // Seat the collar on the muzzle, clear of the underbarrel housing.
                    { "gsx_bayonet_view", ("gsx_bayonet_view", 1, 3) },
                } },
            // underbarrel parts against the magazine well and onto the bottom rail, like on the game's SMG
            { Guns.LANCET, new Dictionary<string, (string, int, int)>
                {
                    { "gsx_masterkey_view", ("gsx_masterkey_view", 7, 2) },
                    { "gsx_taser_module_view", ("gsx_taser_module_view", 4, 1) },
                    { "gl_view", ("gl_view", 8, 2) },
                } },
            // muzzle parts moved back over the muzzle's rounded end: no empty pixel between gun and part (attach_sheet GAP)
            { Guns.SERVICE_10, new Dictionary<string, (string, int, int)>
                {
                    { "bottle_view", ("bottle_view", -2, 0) },
                } },
            { Guns.LL_PISTOL, new Dictionary<string, (string, int, int)>
                {
                    { "bottle_view", ("bottle_view", -2, 0) },
                } },
            { Guns.SLUG_GUN, new Dictionary<string, (string, int, int)>
                {
                    { "silencer_view", ("silencer_view", -1, 0) },
                    { "silencer2_view", ("silencer2_view", -3, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -1, 0) },
                    { "compensator_view", ("compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.RIOT_GUN, new Dictionary<string, (string, int, int)>
                {
                    { "silencer_view", ("silencer_view", -1, 0) },
                    { "silencer2_view", ("silencer2_view", -3, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -1, 0) },
                    { "compensator_view", ("compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.HAND_CANNON, new Dictionary<string, (string, int, int)>
                {
                    { "gsx_scope_2x_view", ("gsx_scope_2x_view", -2, 0) },
                    // 1 px further back than the 2x scope: against the hammer (no gap)
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", -3, 0) },
                    { "compensator_view", ("compensator_view", -3, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -3, 0) },
                } },
            { Guns.GILDED_PISTOL, new Dictionary<string, (string, int, int)>
                {
                    { "compensator_view", ("compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.SNUB_REVOLVER, new Dictionary<string, (string, int, int)>
                {
                    { "rds_view2", ("rds_view2", 1, -1) },
                    { "gsx_holo_sight_view", ("gsx_holo_sight_view", 1, -1) },
                    { "compensator_view", ("compensator_view", -1, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.MALORIAN, new Dictionary<string, (string, int, int)>
                {
                    // Short sights use the raised mount; each scope's front foot overlaps the lower rail.
                    { "rds_view2", ("rds_view2", -1, 2) },
                    { "rds_makeshift_view", ("rds_makeshift_view", 1, 7) },
                    { "gsx_holo_sight_view", ("gsx_holo_sight_view", 0, 1) },
                    { "gsx_scope_2x_view", ("gsx_scope_2x_view", 6, 0) },
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", 6, 0) },
                    { "laser_toy_view", ("laser_toy_view", -2, 0) },
                    { "silencer_view", ("silencer_view", -1, 0) },
                    { "silencer2_view", ("silencer2_view", -1, 1) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", 0, 1) },
                    { "bottle_view", ("bottle_view", -1, 0) },
                    { "compensator_view", ("compensator_view", -2, 1) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -2, 1) },
                } },
            { Guns.FIVE_SEVEN, new Dictionary<string, (string, int, int)>
                {
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", -1, 0) },   // against the rear sight (no gap)
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -3, 0) },
                    { "silencer_view", ("silencer_view", -3, 0) },
                    { "silencer2_view", ("silencer2_view", -3, 0) },
                    { "bottle_view", ("bottle_view", -1, 0) },
                    { "compensator_view", ("compensator_view", -2, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -2, 0) },
                } },
            // the mod's own parts on the game's guns
            { "printed_gun", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_holo_sight_view", ("gsx_holo_sight_view", -2, 0) },
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -2, 0) },
                } },
            { "handmade_pistol", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -1, 0) },
                } },
            { "heavy_handmade_pistol", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -1, 0) },
                } },
            { "smg", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -3, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                    { "gsx_taser_module_view", ("gsx_taser_module_view", -1, 0) },   // against the magazine well (no gap)
                } },
            { "shotgun", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_heavy_suppressor_view", ("gsx_heavy_suppressor_view", -3, 0) },
                    { "gsx_muzzle_brake_view", ("gsx_muzzle_brake_view", -1, 0) },
                } },
            { Guns.FRIES, new Dictionary<string, (string, int, int)>
                {
                    { "silencer2_view", ("gsx_silencer2_view_fries", 0, 0) },
                    { "rds_makeshift_view", ("gsx_rds_makeshift_view_fries", 0, 0) },
                } },
            { "gsx_stampede", new Dictionary<string, (string, int, int)>
                {
                    { "gsx_angled_grip_view", ("gsx_angled_grip_view_stampede", 11, 2) },
                    { "grip_view", ("gsx_grip_view_stampede", 11, 2) },
                    { "gsx_scope_2x_view", ("gsx_scope_2x_view", -14, 1) },
                    { "laser_view", ("laser_view", 4, 4) },
                    { "rds_view2", ("rds_view2", -14, 1) },
                    { "rds_makeshift_view", ("rds_makeshift_view", -14, 1) },
                    { "gsx_holo_sight_view", ("gsx_holo_sight_view", -14, 1) },
                    { "gsx_ballistic_sight_view", ("gsx_ballistic_sight_view", -14, 1) },
                    { "laser2_view", ("laser2_view", 4, 4) },
                    { "laser_toy_view", ("laser_toy_view", 4, 4) },
                } },
        };

        public static bool IsModGun(GameItem gun) => gun?.identifier != null && gun.identifier.StartsWith("gsx_", StringComparison.Ordinal);

        private static View Find(GameItem mod, GameItem gun, out (int x, int y) pos)
        {
            pos = default;
            if (mod?.identifier == null || gun?.identifier == null) return null;
            if (!ModViews.TryGetValue(mod.identifier, out View[] views)) return null;
            if (gun.identifier == ProbablyNuclear.C20R && !ProbablyNuclear.IsC20r(gun)) return null;   // another mod's "c20r"
            foreach (View v in views)
            {
                if (OverlayData.Anchors.TryGetValue(v.anchor, out var perGun) && perGun.TryGetValue(gun.identifier, out pos))
                {
                    return v;
                }
            }
            return null;
        }

        public static List<ItemSpriteModifier> Sprites(GameItem mod, GameItem gun)
        {
            View v = Find(mod, gun, out var pos);
            if (v == null) return null;
            int right = 0, up = 0;
            Sprite sprite;
            if (GunViews.TryGetValue(gun.identifier, out var twins) && twins.TryGetValue(v.sprite, out var twin))
            {
                // same game view, only moved: still read from the game's atlas
                sprite = v.vanilla && twin.sprite == v.sprite ? RenderHandler.LoadFromAtlas("Items/items_mod", v.sprite) : ModSprite(twin.sprite);
                right = twin.dx;
                up = twin.dy;
            }
            else sprite = v.vanilla ? RenderHandler.LoadFromAtlas("Items/items_mod", v.sprite) : ModSprite(LightBehindBayonet(mod, gun) ?? v.sprite);
            if (sprite == null) return null;
            return new List<ItemSpriteModifier> { new ItemSpriteModifier(sprite, new Vector2(pos.x + v.dx + right, pos.y + v.dy + up)) };
        }

        /// <summary>The light's beam is drawn after the barrel slot: with a bayonet fitted, a view that leaves out the blade's
        /// pixels is used so the beam never paints over it. The gun passed to the sprite funcs is the gun's own element.</summary>
        private static string LightBehindBayonet(GameItem mod, GameItem gun)
        {
            if (mod.identifier != GunMods.TACTICAL_LIGHT) return null;
            string key = "gsx_tactical_light_view_bayonet_" + gun.identifier;
            if (Gsx.Mod == null || !Gsx.Mod.Sprites.ContainsKey(key)) return null;   // gun that takes no bayonet
            foreach (GameInventory inv in GraphUtils.FindChildrenType<GameInventory>(gun))
            {
                foreach (GameItem child in inv.childItems)
                {
                    if (child?.identifier == GunMods.BAYONET) return key;
                }
            }
            return null;
        }

        /// <summary>The cells this attachment adds to this gun (none for sights and lasers, like the game).</summary>
        public static GridShape Shape(GameItem mod, GameItem gun)
        {
            View v = Find(mod, gun, out _);
            if (v == null) return null;
            if (!OverlayData.Shapes.TryGetValue(v.shapeAs ?? v.sprite, out var perGun) || !perGun.TryGetValue(gun.identifier, out var s)) return null;
            return new GridShapeBuilder().SetData(s.data, s.w).SetTransform(s.x, s.y, flipped: false, 0);
        }

        // ---- wiring -------------------------------------------------------------

        /// <summary>Our attachment: drawn by itself on vanilla guns (our guns draw it through their slots).</summary>
        public static void InitAttachment(GameItem mod)
        {
            mod.parentItemSpriteModifierForItemFunc = (item, _, _, _, _, gun) => IsModGun(gun) ? null : Sprites(item, gun);
            mod.parentItemShapeModifierForItemFunc = (item, _, _, _, _, gun) => IsModGun(gun) ? null : Shape(item, gun);
        }

        /// <summary>Our gun: every slot draws whatever attachment it holds.</summary>
        public static void InitGunSlot(GameSlotInventory slot)
        {
            slot.parentItemSpriteModifierForItemFunc = (item, _, _, _, _, gun) => Sprites(item, gun);
            slot.parentItemShapeModifierForItemFunc = (item, _, _, _, _, gun) => Shape(item, gun);
        }

        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        /// <summary>One of the mod's sprites (Textures/Items), cached; also used by GunRack.</summary>
        internal static Sprite ModSprite(string key)
        {
            if (cache.TryGetValue(key, out Sprite s) && s != null) return s;
            LoadedMod mod = Gsx.Mod;
            if (mod != null && mod.Sprites.TryGetValue(key, out s))
            {
                cache[key] = s;
                return s;
            }
            Gsx.Log.Warning("Missing overlay sprite: " + key);
            return null;
        }
    }
}
