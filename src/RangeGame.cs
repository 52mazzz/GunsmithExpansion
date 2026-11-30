using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>
    /// The range lane: TARGETS posters drop one at a time from the ceiling rail, the player shoots them with the mouse.
    /// The whole silhouette scores (1), the chest's middle ring 2, the chest bull and the head rings 3; paper keeps the
    /// hole and scores nothing. The gun's current stats set the difficulty: ergonomics = how fast the reticle follows
    /// the mouse, accuracy = sway, recoil = kick per shot, reliability (condition included) = jams to rack with a click,
    /// firepower = armored targets in one hit. Each class fires its own way (Fire): pistols one shot a click, revolvers
    /// six then a reload, SMGs and rifles while the button is held, 12 gauges a spread of pellets and a pump.
    /// Full screen, like the game's shotgun mode: the lane seen from the bench (Recipes/range_scene.txt), the gun held
    /// in hand at the bottom, the score, gauge and targets on the bench. The window on top holds the texts. The run is
    /// paid once it opens (no lane, no payment); closing early (Escape) scores what was hit so far.
    /// </summary>
    internal class RangeGame : MonoBehaviour
    {
        public const string WINDOW = "gsx_range";
        private const float PIXEL = 2f;                         // UI units per picture pixel (CrateWheel.PIXEL)
        private const int SCENE_W = 960, SCENE_H = 540;          // the range picture, the whole screen
        private const float VIEW_W = SCENE_W * PIXEL, VIEW_H = SCENE_H * PIXEL;
        // Like the game's shooting camera (Shooting_camera, ortho 1.35 against 2.7 for the store's): the scene is shown
        // twice as large, its middle only (picture pixels CX +- 240, CY +- 135), the targets' zone under the window.
        private const float ZOOM = 2f, SCALE = PIXEL * ZOOM;   // UI units per scene pixel
        private const float CX = 480f, CY = 240f;
        private const float R = 30f * ZOOM;                     // stand-in targets: rings at R/3, 2R/3, R; spread unit
        private const int TARGETS = 10, ARMORED = 3, ARMOR_FP = 40;
        // Do-not-shoot posters (a blue figure, no rings) between the scoring ones: hit, they cost points and the streak.
        private const int CIVILIANS = 3, CIVILIAN_COST = 2;
        private const float UP = 1.7f, GAP = 0.35f, LEAD = 1f;  // seconds down, between targets, before the first
        private const float DROP = 0.14f, TREMBLE = 0.06f, LIFT_HIT = 0.12f, LIFT_TIMEOUT = 0.2f;
        private const float COOLDOWN = 0.2f, RACK = 0.45f, BUFFER = 0.12f;
        // Streak: every third target in a row on 3 points adds STREAK_BONUS.
        private const int STREAK = 3, STREAK_BONUS = 1;
        public const int MAX_SCORE = TARGETS * 3 + TARGETS / STREAK * STREAK_BONUS;
        // Sliding targets by tier (none / 3 / 5 of the 10), scene pixels a second along the rail.
        private static readonly int[] SLIDERS = { 0, 3, 5 };
        private static readonly float[] SLIDE_SPEED = { 0f, 40f, 60f };
        private const float SLOW = 0.3f, SLOW_TIME = 0.5f;   // the shot that wins a medal: half a second at 0.3
        private const string KEY_BEST = "range_best_";        // + gun identifier: best score with that gun
        // Target centres, picture pixels from its top-left: in front of the backstop (build_range.TARGET_BOX).
        private const int ZONE_X0 = 384, ZONE_X1 = 576, ZONE_Y0 = 200, ZONE_Y1 = 255;
        private const float WINDOW_W = 900f, WINDOW_H = 200f;

        // The poster (Recipes/range_target.png, 66x77): ring centres and radii in its pixels, from its top-left.
        private const int POSTER_W = 66, POSTER_H = 77;
        private static readonly Vector2 CHEST = new Vector2(30f, 52f), HEAD = new Vector2(30.5f, 16.5f);
        private const float CHEST_BULL = 5.5f, CHEST_MID = 14.5f, CHEST_OUT = 20.5f, HEAD_RING = 7.5f;

        // Score needed for bronze / silver / gold by round (enum Round, then the slug gun's own) and tier (value under 200 / under 400 / more),
        // and Vex's own record by round (shown on the bench screen).
        private static readonly int[][][] NEEDED =
        {
            new[] { new[] { 16, 20, 23 }, new[] { 18, 21, 24 }, new[] { 19, 25, 30 } },   // Pistol,
            new[] { new[] { 18, 21, 23 }, new[] { 18, 21, 23 }, new[] { 18, 22, 25 } },   // Revolver,
            new[] { new[] { 19, 23, 27 }, new[] { 19, 23, 27 }, new[] { 19, 23, 27 } },   // Smg,
            new[] { new[] { 19, 25, 31 }, new[] { 19, 25, 31 }, new[] { 19, 25, 31 } },   // Rifle,
            new[] { new[] { 19, 25, 30 }, new[] { 19, 25, 30 }, new[] { 19, 25, 30 } },   // Sniper,
            new[] { new[] { 19, 23, 27 }, new[] { 19, 23, 27 }, new[] { 19, 23, 27 } },   // Shell
            new[] { new[] { 12, 16, 19 }, new[] { 12, 16, 19 }, new[] { 12, 16, 19 } },   // Slug: one ball, not seven
        };
        private static readonly int[] VEX_BEST = { 31, 28, 28, 32, 32, 28, 19 };

        private static float Follow(int ergonomics) => 14f + 0.2f * ergonomics;
        private static float Sway(int accuracy) => Mathf.Max(4f, 34f - 0.3f * accuracy) * ZOOM;
        private static float Kick(int recoil) => Mathf.Max(10f, 70f - 0.6f * recoil) * ZOOM;
        private static float Settle(int recoil) => 2.5f + 0.08f * recoil;
        private static float JamPercent(int reliability, bool reloaded) =>
            Mathf.Min(20f, Mathf.Max(1f, 0.35f * (75 - reliability))) + (reloaded ? 3f : 0f);

        public static int Tier(GameItem gun) => gun.unitValue < 200 ? 1 : gun.unitValue < 400 ? 2 : 3;

        public static int[] Needed(GameItem gun) => NEEDED[Table(FireOf(gun, Kind(gun)))][Tier(gun) - 1];

        private int VexBest => VEX_BEST[Table(fire)];

        private static int Table(Fire f) => f == SLUG_FIRE ? NEEDED.Length - 1 : (int)f.round;

        /// <summary>0 nothing, 1 bronze, 2 silver, 3 gold.</summary>
        public static int Grade(GameItem gun, int score)
        {
            int[] need = Needed(gun);
            return score >= need[2] ? 3 : score >= need[1] ? 2 : score >= need[0] ? 1 : 0;
        }

        private static readonly Color VIEW_BG = Hex("2f2b3a"), TEXT = Hex("e0d09b"), JAM = Hex("e86a6a");
        private static readonly string[] GRADE_COLOR = { "79746e", "c08a5a", "c4c4b0", "e0d09b" };
        private static readonly Color WALL_TINT = new Color(0.6f, 0.6f, 0.65f, 1f);
        private static readonly Color DARK = Hex("292234"), MISS = Hex("6e3a3e"), BRASS = Hex("c9a65a");

        // ---- how each class fires -------------------------------------------

        private enum Round { Pistol, Revolver, Smg, Rifle, Sniper, Shell }

        private sealed class Fire
        {
            public float delay = 0.18f;  // seconds between shots
            public bool auto;            // fires while the button is held
            public float kick = 1f, sway = 1f;
            public float spread;         // in R: pellets in a disc, bullets scattered
            public int pellets = 1;
            public int stray = 3;        // most points an outer pellet scores (the centre one goes where aimed)
            public int mag = 12;         // rounds before a reload
            public float reload = 1f;
            public int hole = 2;         // bullet hole side, poster pixels
            public Round round = Round.Pistol;
            public bool casing = true, shell, bolt;   // shell: pumped after each shot; bolt: bolt worked after each shot
            public string sound = "pistol_burst", rack = "pistol_select", reloadSound = "pistol_reload";
        }

        private static readonly Fire PISTOL_FIRE = new Fire();
        private static readonly Fire REVOLVER_FIRE = new Fire { delay = 0.32f, kick = 1.4f, mag = 6, reload = 1.1f, hole = 3, round = Round.Revolver, casing = false, sound = "gunshot" };
        private static readonly Fire SMG_FIRE = new Fire { delay = 0.075f, auto = true, kick = 0.35f, spread = 0.12f, mag = 30, reload = 1.3f, round = Round.Smg, sound = "mp9_fire", rack = "mp9_select", reloadSound = "smg_reload" };
        private static readonly Fire RIFLE_FIRE = new Fire { delay = 0.11f, auto = true, kick = 0.55f, sway = 0.8f, spread = 0.06f, mag = 20, reload = 1.4f, round = Round.Rifle, sound = "ump_fire", rack = "mp9_select", reloadSound = "smg_reload" };
        // a long gun with a scope on: one aimed shot a click, the bolt worked after each, steadier, harder kick
        private static readonly Fire SNIPER_FIRE = new Fire { delay = 0.4f, kick = 1.3f, sway = 0.55f, mag = 10, reload = 1.5f, hole = 3, round = Round.Sniper, casing = false, bolt = true, sound = "gunshot", rack = "cocking2-1", reloadSound = "smg_reload" };
        // A semi-auto marksman rifle (the Lancet): the scoped picture, no bolt to work.
        private static readonly Fire MARKSMAN_FIRE = new Fire { delay = 0.25f, kick = 1.1f, sway = 0.55f, mag = 20, reload = 1.5f, hole = 3, round = Round.Sniper, sound = "gunshot", rack = "mp9_select", reloadSound = "smg_reload" };
        private static readonly Fire SHOTGUN_FIRE = new Fire { delay = 0.65f, kick = 1.8f, pellets = 7, spread = 0.8f, stray = 1, mag = 6, reload = 1.6f, hole = 1, round = Round.Shell, casing = false, shell = true, sound = "shotgun_fire", rack = "shotgun_pump", reloadSound = "shotgun_cock" };
        private static readonly Fire SLUG_FIRE = new Fire { delay = 0.65f, kick = 1.8f, mag = 6, reload = 1.6f, hole = 3, round = Round.Shell, casing = false, shell = true, sound = "shotgun_fire", rack = "shotgun_pump", reloadSound = "shotgun_cock" };

        // Game clips that hold a whole burst (mp9_fire: 11 shots, ump_fire: 9): a shot plays the clip up to its second
        // shot, the echo after the last one plays when the firing stops. Clip seconds, read from the game's files.
        private static readonly Dictionary<string, (float shot, float tail)> BURSTS = new Dictionary<string, (float, float)>
        {
            ["mp9_fire"] = (0.05f, 0.56f),
            ["ump_fire"] = (0.085f, 0.76f),
        };

        // Clips heard from a later second: pistol_fire is several shots in one (pistol_shot_combined), the last shot
        // of the game's Glock clip (pistol_burst) stands alone with its echo.
        private static readonly Dictionary<string, float> SINGLES = new Dictionary<string, float> { ["pistol_burst"] = 2.04f };

        /// <summary>By the picture in hand, the 12 gauge apart (the slug gun fires one slug).</summary>
        private static Fire FireOf(GameItem g, Held kind)
        {
            if (g.identifier == Guns.SLUG_GUN) return SLUG_FIRE;
            if (g.IsTag("GUN_CALIBER_TAG") && g.GetTagReadonly("GUN_CALIBER_TAG").GetInt() == 12) return SHOTGUN_FIRE;
            if (kind == REVOLVER) return REVOLVER_FIRE;
            if (kind == SMG) return SMG_FIRE;
            if (Array.IndexOf(MARKSMAN, g.identifier) >= 0) return MARKSMAN_FIRE;
            if (kind == SNIPER) return SNIPER_FIRE;
            if (kind == RIFLE) return RIFLE_FIRE;
            return PISTOL_FIRE;
        }

        private static bool Scoped(GameItem g)
        {
            foreach (GameItem m in Attached(g))
                if (m.identifier == GunMods.SCOPE_2X
                    || m.identifier == GunMods.BALLISTIC_SIGHT
                    || m.identifier.IndexOf("scope", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static List<GameItem> Attached(GameItem g)
        {
            try
            {
                List<GameItem> all = g.FindAllChildItems();
                if (all != null) return all.FindAll(m => m != null && m.identifier != null);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range: attachments not read: " + e.Message);
            }
            return new List<GameItem>();
        }

        // Rounds of the game's magazines (their descriptions) and ours.
        private static readonly Dictionary<string, int> MAGAZINES = new Dictionary<string, int>
        {
            ["mag_10mm"] = 9, ["mag_10mm_high"] = 14, ["mag_10mm_ext"] = 19,
            ["mag_22"] = 12, ["mag_22_high"] = 24, ["mag_22_ext"] = 48,
            ["mag_10mm_smg"] = 20, ["mag_10mm_smg_high"] = 35, ["mag_10mm_smg_box"] = 150,
            [GunMods.MAG_10_EXT] = 19,
            [ProbablyNuclear.C20R_MAGAZINE] = 35,   // ProbablyNuclear's C20-R magazine
        };

        /// <summary>The mounted magazine's rounds; another mod's: the class's, half again for a large one; none: the
        /// caliber's standard one. Revolvers and 12 gauges keep theirs (no magazine).</summary>
        private static int MagOf(GameItem g, Fire f)
        {
            if (f == REVOLVER_FIRE || f.shell) return f.mag;
            foreach (GameItem m in Attached(g))
            {
                if (!m.IsTag("MOD_MAGAZINE_TAG")) continue;
                if (MAGAZINES.TryGetValue(m.identifier, out int n)) return n;
                string id = m.identifier.ToLowerInvariant();
                bool large = id.Contains("ext") || id.Contains("high") || id.Contains("box") || id.Contains("drum");
                return large ? Mathf.RoundToInt(f.mag * 1.5f) : f.mag;
            }
            // none mounted: the caliber's standard magazine, never more than with one
            int caliber = g.IsTag("GUN_CALIBER_TAG") ? g.GetTagReadonly("GUN_CALIBER_TAG").GetInt() : 0;
            if (caliber == 10 && f == PISTOL_FIRE) return MAGAZINES["mag_10mm"];
            if (caliber == 10 && f == SMG_FIRE) return MAGAZINES["mag_10mm_smg"];
            return f.mag;
        }

        /// <summary>Pitch of a steel plate's ring by caliber: .22 high, 12 gauge low.</summary>
        private static float SteelPitch(GameItem g, Fire f)
        {
            if (f == SNIPER_FIRE) return 0.85f;
            int c = g.IsTag("GUN_CALIBER_TAG") ? g.GetTagReadonly("GUN_CALIBER_TAG").GetInt() : 0;
            return c == 22 ? 1.35f : c == 10 ? 1.12f : c == 45 ? 0.95f : c == 12 ? 0.78f : 1f;
        }

        private GameItem gun;
        private Fire fire = PISTOL_FIRE;
        private int[] need;
        private bool suppressed;
        private Action<int> done;
        private Action closed;
        private GameObject shade;
        private RectTransform lane, world, reticle, target, wire, timer, timerFill;
        private Image targetImage, reticleImage, timerImage;
        private CustomUIElement info, status;
        private TMP_FontAsset font;
        private Sprite paper, steel, civilianPaper, hole;
        private bool[] mask;   // poster pixels on the silhouette, top row first
        private bool cursorWas = true;

        private int firepower, reliability, recoil, ergonomics, accuracy;
        private bool reloaded;
        private float time, phase, nextShot = -10f, upUntil, showAt, stateAt, pressAt = -10f;
        private int index = -1, hp, score, rounds;
        private bool armored, civilian, jammed, finished, trigger;
        private float reloadFrom = -10f, pumpAt = -1f;
        private Vector2 aim, kick;
        private float swing, swingVel;   // degrees around the hook
        private enum St { Wait, Drop, Up, Hit, Lift }
        private St state = St.Wait;
        private readonly int[] results = new int[TARGETS];   // -2 to come, -1 missed, else points
        private readonly bool[] heads = new bool[TARGETS];
        private readonly HashSet<int> armoredSet = new HashSet<int>(), slidingSet = new HashSet<int>(), civilianSet = new HashSet<int>();
        private int mag, streak, best = -1;
        private float steelPitch = 1f, slide, slowUntil = -10f;   // slide: scene pixels a second, signed
        private bool newBest, reported;
        private readonly List<GameObject> holes = new List<GameObject>();

        /// <summary>Opens the lane; false if it could not (nothing is called then: the caller takes no payment). done gets
        /// the score once (at the end, or on an early close), closed runs when the window goes.</summary>
        public static bool Show(GameItem gun, bool reloaded, Action<int> done, Action closed)
        {
            GameObject shadeMade = null;
            RangeGame made = null;
            try
            {
                CustomUIManager ui = CustomUIManager.Instance;
                if (ui == null || gun == null) return false;
                int[] need = Needed(gun);
                CustomUIBuilder b = ui.CreateWindow(WINDOW, Gsx.L("range_game_title"), "overlay", null, CustomUIManager.Style.Machinery)
                    .SetSize(WINDOW_W, WINDOW_H)
                    .SetDraggable(false)
                    .SetCloseOnEscape();
                b.AddLabel(Gsx.L("range_game_info", gun.GetDisplayName(), need[0], need[1], need[2], MAX_SCORE), "info");
                CustomUIElement info = b.Last;
                b.AddLabel(" ", "status");
                CustomUIElement status = b.Last;
                b.SetPosition(new Vector2(0f, VIEW_H / 2f - WINDOW_H / 2f - 12f));
                CustomUIWindow w = b.Show();

                // The dark shade over the game, the lane on it, the window above both.
                shadeMade = new GameObject("GsxRangeShade", typeof(RectTransform));
                shadeMade.transform.SetParent(w.root.transform.parent, false);
                RectTransform sr = (RectTransform)shadeMade.transform;
                sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f);
                sr.sizeDelta = new Vector2(10000f, 10000f);
                Image si = shadeMade.AddComponent<Image>();
                si.color = new Color(0f, 0f, 0f, 0.8f);
                si.raycastTarget = true;
                shadeMade.transform.SetSiblingIndex(w.root.transform.GetSiblingIndex());

                RangeGame game = w.root.AddComponent<RangeGame>();
                made = game;
                game.shade = shadeMade;
                shadeMade = null;
                game.gun = gun;
                game.done = done;
                game.closed = closed;
                game.reloaded = reloaded;
                game.info = info;
                game.status = status;
                game.Build();
                Interactable.isPaused = true;   // no click through to the scene, like the game's choice window
                return true;
            }
            catch (Exception e)
            {
                if (shadeMade != null) Destroy(shadeMade);
                if (made != null)   // not opened: no score, no line
                {
                    made.done = null;
                    made.closed = null;
                }
                Gsx.Log.Warning("Range lane failed: " + e.Message);
                CustomUIManager.Instance?.CloseWindow(WINDOW);
                return false;
            }
        }

        private void Build()
        {
            firepower = Stat("GUN_CURRENT_FIREPOWER_TAG");
            reliability = Stat("GUN_CURRENT_RELIABILITY_TAG");
            recoil = Stat("GUN_CURRENT_RECOIL_TAG");
            ergonomics = Stat("GUN_CURRENT_ERGONOMICS_TAG");
            accuracy = Stat("GUN_CURRENT_ACCURACY_TAG");
            suppressed = gun.IsTag("GUN_SUPPRESSED_TAG") && gun.GetTagReadonly("GUN_SUPPRESSED_TAG").GetInt() > 0;
            Held kind = Kind(gun);
            fire = FireOf(gun, kind);
            need = Needed(gun);   // read every frame by the gauge
            mag = Mathf.Max(1, MagOf(gun, fire));
            rounds = mag;
            steelPitch = SteelPitch(gun, fire);
            best = ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_BEST + gun.identifier, -1);
            shotId = Own(gun.soundUse, fire.sound);
            // Targets: the silhouette poster of the armory's wall (our layer, Recipes/range_*.png); stand-ins from the
            // player's game for the rest (an indicator ring, a medal) and if a target file is missing.
            paper = ModSprite("gsx_range_target") ?? RecipeSprite("gsx_range_target", "Recipes/range_target.png") ?? GameSprite("the_coin", 16, 16);
            steel = ModSprite("gsx_range_steel") ?? RecipeSprite("gsx_range_steel", "Recipes/range_steel.png") ?? GameSprite("radio_off", 16, 16);
            civilianPaper = ModSprite("gsx_range_civilian") ?? RecipeSprite("gsx_range_civilian", "Recipes/range_civilian.png");
            hole = ModSprite("gsx_range_hole");
            mask = Silhouette(paper);   // the steel plate has the same layout
            font = status.text != null ? status.text.font : null;

            foreach (CustomUIElement label in new[] { info, status })
            {
                label.SetPreferredSize(WINDOW_W - 48f, 40f);
                if (label.text == null) continue;
                label.text.alignment = TextAlignmentOptions.Center;
                label.text.color = TEXT;
            }

            // the lane: the whole screen, on the shade, under the window
            Image view = NewImage("GsxRangeLane", shade.transform, VIEW_BG, null);
            view.raycastTarget = true;   // takes the clicks: nothing behind the lane reacts
            lane = view.rectTransform;
            lane.sizeDelta = new Vector2(VIEW_W, VIEW_H);
            lane.gameObject.AddComponent<RectMask2D>();
            // the world shakes with each shot; the hand, the reticle and the bench's counters stay
            world = NewImage("GsxRangeWorld", lane, Color.clear, null).rectTransform;
            world.sizeDelta = new Vector2(VIEW_W, VIEW_H);
            Sprite picture = SceneRecipes.Build("gsx_range_scene") ?? Backdrop();
            if (picture != null)
            {
                Image bg = NewImage("GsxRangeScene", world, Gsx.IsModSprite(picture) ? Color.white : WALL_TINT, picture);
                bg.rectTransform.sizeDelta = new Vector2(SCENE_W, SCENE_H) * SCALE;
                bg.rectTransform.anchoredPosition = Lane(SCENE_W / 2f, SCENE_H / 2f);
            }

            // the poster hangs from the ceiling rail by a wire, pivoting at its top
            wire = NewImage("GsxRangeWire", world, DARK, null).rectTransform;
            wire.pivot = new Vector2(0.5f, 0f);
            Image clip = NewImage("GsxRangeClip", wire, Hex("5f6868"), null);
            clip.rectTransform.anchorMin = clip.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            clip.rectTransform.sizeDelta = new Vector2(4f, 2f) * SCALE;
            wire.gameObject.SetActive(false);
            targetImage = NewImage("GsxRangeTarget", world, Color.white, paper);
            target = targetImage.rectTransform;
            target.pivot = new Vector2(0.5f, 1f);
            target.gameObject.SetActive(false);
            timerImage = NewImage("GsxRangeTimer", world, DARK, null);
            timer = timerImage.rectTransform;
            timer.sizeDelta = new Vector2(24f, 2f) * SCALE;
            timerFill = NewImage("GsxRangeTimerFill", timer, TEXT, null).rectTransform;
            timerFill.anchorMin = timerFill.anchorMax = new Vector2(0f, 0.5f);
            timerFill.pivot = new Vector2(0f, 0.5f);
            timer.gameObject.SetActive(false);

            BuildHand();
            BuildBench();
            BuildHeader();
            reticleImage = NewImage("GsxRangeReticle", lane, Color.white, ModSprite("gsx_range_reticle") ?? GameSprite("indicator_frame", 10, 10));
            reticle = reticleImage.rectTransform;
            reticle.sizeDelta = reticleImage.sprite != null ? reticleImage.sprite.rect.size * SCALE : new Vector2(8f, 8f) * ZOOM;

            for (int i = 0; i < TARGETS; i++) results[i] = -2;
            Pick(armoredSet, ARMORED, 0);
            Pick(slidingSet, SLIDERS[Tier(gun) - 1], 1);   // higher tiers: some slide along the rail (never the first)
            Pick(civilianSet, CIVILIANS, 1);                // a civilian before these scoring targets (never first)
            phase = UnityEngine.Random.Range(0f, 6.28f);
            aim = ZoneCentre();
            SetStatus(Gsx.L("range_game_hint"), TEXT);
            showAt = LEAD;
            int runs = ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_HINT, 0);
            if (runs < HINT_RUNS && notice != null)
            {
                showAt = HINT_LEAD;
                Notice(Gsx.L("range_game_hint"), TEXT, new Vector2(0f, 40f), HINT_LEAD - 0.3f, 1100f);
                try { ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_HINT, runs + 1); }
                catch (Exception e) { Gsx.Log.Warning("Range hint count: " + e.Message); }
            }
            cursorWas = Cursor.visible;
            Cursor.visible = false;   // the reticle is the cursor
            RangeAmbience.Enter();
            fade = NewImage("GsxRangeFade", shade.transform, Color.black, null);   // over everything, the lane fades in
            fade.rectTransform.sizeDelta = new Vector2(10000f, 10000f);
            fade.raycastTarget = false;
            openedAt = Time.unscaledTime;
        }

        // ---- fading in and out (real time) ----------------------------------

        private const float FADE_IN = 0.45f, FADE_OUT = 0.3f;
        private Image fade;
        private float openedAt, closingAt = -1f;

        /// <summary>True while fading out; closes the window once black.</summary>
        private bool UpdateFade()
        {
            if (fade == null) return false;
            float now = Time.unscaledTime, a;
            if (closingAt >= 0f)
            {
                a = Mathf.Clamp01((now - closingAt) / FADE_OUT);
                fade.color = new Color(0f, 0f, 0f, a);
                if (a >= 1f) CustomUIManager.Instance?.CloseWindow(WINDOW);
                return true;
            }
            a = 1f - Mathf.Clamp01((now - openedAt - 0.1f) / FADE_IN);
            if (fade.color.a != a) fade.color = new Color(0f, 0f, 0f, a);
            return false;
        }

        /// <summary>The cross or the last click: to black, then the window closes and the room fades back in.</summary>
        private void BeginClose()
        {
            if (closingAt >= 0f) return;
            if (fade == null)
            {
                CustomUIManager.Instance?.CloseWindow(WINDOW);
                return;
            }
            closingAt = Time.unscaledTime;
            trigger = false;
            Rail(false);
        }

        private int Stat(string tag) => gun.IsTag(tag) ? Mathf.Clamp(gun.GetTagReadonly(tag).GetInt(), 0, 150) : 0;

        private void Update()
        {
            if (lane == null) return;
            if (UpdateFade()) return;   // fading out: the lane stays as it is
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (Time.unscaledTime < slowUntil) dt *= SLOW;
            time += dt;
            UpdateBits(dt);
            UpdatePops();
            UpdateNotice(dt);
            UpdateBench();
            UpdateShake();
            UpdateTail();
            if (finished)
            {
                MoveHand(aim);
                UpdateEnd();
                return;
            }
            if (Cursor.visible) Cursor.visible = false;

            // reticle: follows the mouse at the gun's handling, sways, kicks and settles
            // overlay canvas: world space is screen space; lane coordinates are centered like the targets'
            Vector2 mouse = (Vector2)lane.InverseTransformPoint(Input.mousePosition) - lane.rect.center;
            if (Input.GetMouseButtonDown(0) && OnClose(mouse))
            {
                BeginClose();
                return;
            }
            aim += (mouse - aim) * (1f - Mathf.Exp(-Follow(ergonomics) * dt));
            kick *= Mathf.Exp(-Settle(recoil) * dt);
            float a = Sway(accuracy) * fire.sway;
            Vector2 point = Clamp(aim + kick + new Vector2(a * Mathf.Sin(2.2f * time + phase), 0.7f * a * Mathf.Sin(3.1f * time + 1f + phase)));
            reticle.anchoredPosition = point;
            LookReticle();
            MoveHand(point);
            if (pumpAt > 0f && time >= pumpAt) Pump();

            UpdateTarget(dt);
            if (finished) return;
            Trigger(point, mouse);
        }

        // ---- the target -------------------------------------------------------

        private void UpdateTarget(float dt)
        {
            switch (state)
            {
                case St.Wait:
                    if (time >= showAt) NextTarget();
                    return;
                case St.Drop:
                {
                    // swings down from the rail toward the bench, a little past flat, back
                    float u = (time - stateAt) / DROP;
                    Swing(dt);
                    if (u >= 1f)
                    {
                        state = St.Up;
                        upUntil = time + UP;
                        Pose(1f, swing);
                    }
                    else Pose(u < 0.7f ? 1.08f * u / 0.7f : Mathf.Lerp(1.08f, 1f, (u - 0.7f) / 0.3f), swing);
                    break;
                }
                case St.Up:
                    Swing(dt);
                    Pose(1f, swing);
                    if (time >= upUntil)
                    {
                        state = St.Lift;
                        stateAt = time;
                        if (civilian) break;   // left alone: right
                        results[index] = -1;
                        streak = 0;
                        Play("click_vintage", 1.25f, 0.3f);
                    }
                    break;
                case St.Hit:
                {
                    float t = time - stateAt;
                    if (t < TREMBLE) Pose(1f, swing + UnityEngine.Random.Range(-3f, 3f));
                    else if (t < TREMBLE + LIFT_HIT) Pose(1f - (t - TREMBLE) / LIFT_HIT, swing);
                    else Hide();
                    break;
                }
                case St.Lift:
                {
                    float u = (time - stateAt) / LIFT_TIMEOUT;
                    if (u >= 1f) Hide();
                    else Pose(1f - u, swing);
                    break;
                }
            }
            Rail(slide != 0f && (state == St.Drop || state == St.Up));
            if (state == St.Wait) return;
            if (slide != 0f && (state == St.Drop || state == St.Up))   // along the rail, back at the zone's ends
            {
                Vector2 p = target.anchoredPosition;
                float x0 = Lane(ZONE_X0, 0f).x, x1 = Lane(ZONE_X1, 0f).x;
                p.x += slide * SCALE * dt;
                if (p.x < x0 || p.x > x1)
                {
                    p.x = Mathf.Clamp(p.x, x0, x1);
                    slide = p.x <= x0 ? Mathf.Abs(slide) : -Mathf.Abs(slide);
                    Play(RAIL_BUMP, UnityEngine.Random.Range(0.95f, 1.05f), 0.4f);
                }
                target.anchoredPosition = p;
            }
            Vector2 top = target.anchoredPosition;
            wire.anchoredPosition = top;
            wire.sizeDelta = new Vector2(1f * SCALE, VIEW_H / 2f - top.y + 8f);
            bool counting = state == St.Up;
            if (timer.gameObject.activeSelf != counting) timer.gameObject.SetActive(counting);
            if (!counting) return;
            float left = Mathf.Clamp01((upUntil - time) / UP);
            timer.anchoredPosition = top + new Vector2(0f, 4f * SCALE);
            timerFill.anchoredPosition = new Vector2(-timer.sizeDelta.x / 2f, 0f);
            timerFill.sizeDelta = new Vector2(timer.sizeDelta.x * left, timer.sizeDelta.y);
            timerFill.GetComponent<Image>().color = left < 0.3f ? JAM : TEXT;
        }

        /// <summary>A damped pendulum around the hook, at most 3 degrees.</summary>
        private void Swing(float dt)
        {
            swingVel += (-32f * swing - 2.4f * swingVel) * dt;
            swing = Mathf.Clamp(swing + swingVel * dt, -3f, 3f);
        }

        private void Pose(float scaleY, float angle)
        {
            target.localScale = new Vector3(1f, Mathf.Max(0.001f, scaleY), 1f);
            target.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void NextTarget()
        {
            civilian = civilianSet.Remove(index + 1);
            if (!civilian) index++;
            if (index >= TARGETS)
            {
                Finish();
                return;
            }
            armored = !civilian && armoredSet.Contains(index);
            hp = armored && firepower < ARMOR_FP ? 2 : 1;
            targetImage.sprite = civilian ? civilianPaper ?? paper : armored && steel != null ? steel : paper;
            targetImage.color = civilian && civilianPaper == null ? Hex("355271")
                : targetImage.sprite != null ? Color.white : (armored ? Hex("79746e") : Hex("c4c4b0"));
            Vector2 size = targetImage.sprite != null ? Size(targetImage.sprite, 2f * R) : new Vector2(2f * R, 2f * R);
            target.sizeDelta = size;
            // hung in front of the backstop, by its top
            Vector2 at = Lane(UnityEngine.Random.Range(ZONE_X0, ZONE_X1), UnityEngine.Random.Range(ZONE_Y0, ZONE_Y1));
            target.anchoredPosition = at + new Vector2(0f, size.y / 2f);
            swing = 0f;
            swingVel = (UnityEngine.Random.value < 0.5f ? -1f : 1f) * 12f;
            slide = !civilian && slidingSet.Contains(index) ? (UnityEngine.Random.value < 0.5f ? -1f : 1f) * SLIDE_SPEED[Tier(gun) - 1] : 0f;

            Pose(0f, 0f);
            target.gameObject.SetActive(true);
            wire.gameObject.SetActive(true);
            state = St.Drop;
            stateAt = time;
            Play(RAIL_IN, armored ? 0.85f : 1f, 0.5f);   // the carrier comes in on its rail
            if (armored) Play("solid_metal_drop", 1f, 0.35f);
            else Play("paper_sheet_drop", 1f, 0.4f);
        }

        private void Hide()
        {
            target.gameObject.SetActive(false);
            wire.gameObject.SetActive(false);
            timer.gameObject.SetActive(false);
            foreach (GameObject h in holes) Destroy(h);
            holes.Clear();
            state = St.Wait;
            showAt = time + GAP;
        }

        /// <summary>Points of a shot at a lane point: -1 off the poster (or none down), 0 paper, 1 silhouette, 2 the
        /// chest's middle ring, 3 its bull or the head rings. local = the point on the poster.</summary>
        private int Evaluate(Vector2 p, out Vector2 local, out bool head)
        {
            local = Vector2.zero;
            head = false;
            if ((state != St.Drop && state != St.Up) || target.localScale.y < 0.2f) return -1;
            local = target.InverseTransformPoint(lane.TransformPoint(p + lane.rect.center));
            Rect r = target.rect;
            if (!r.Contains(local)) return -1;
            Sprite s = targetImage.sprite;
            if (s != null && (int)s.rect.width == POSTER_W && (int)s.rect.height == POSTER_H)
            {
                var px = new Vector2((local.x - r.xMin) / r.width * POSTER_W, (r.yMax - local.y) / r.height * POSTER_H);
                float chest = Vector2.Distance(px, CHEST), headDist = Vector2.Distance(px, HEAD);
                bool body = mask != null
                    ? mask[Mathf.Clamp((int)px.y, 0, POSTER_H - 1) * POSTER_W + Mathf.Clamp((int)px.x, 0, POSTER_W - 1)]
                    : chest <= CHEST_OUT || headDist <= HEAD_RING;
                if (!body) return 0;
                if (chest <= CHEST_BULL) return 3;
                if (headDist <= HEAD_RING)
                {
                    head = true;
                    return 3;
                }
                return chest <= CHEST_MID ? 2 : 1;
            }
            float d = Vector2.Distance(local, r.center);
            return d <= R / 3f ? 3 : d <= 2f * R / 3f ? 2 : d <= R ? 1 : 0;
        }

        /// <summary>The silhouette's pixels: the dark ones joined to the chest bull (the paper's printed holes stay
        /// paper). Null if the picture is not ours or cannot be read: the rings are then scored as circles.</summary>
        private static bool[] Silhouette(Sprite s)
        {
            try
            {
                if (s == null || s.texture == null || !s.texture.isReadable) return null;
                Rect tr = s.textureRect;
                if ((int)tr.width != POSTER_W || (int)tr.height != POSTER_H) return null;
                Color32[] all = s.texture.GetPixels32();
                int tw = s.texture.width;
                bool Dark(int x, int y)   // y from the top
                {
                    Color32 c = all[((int)tr.y + POSTER_H - 1 - y) * tw + (int)tr.x + x];
                    return c.a > 128 && 0.299f * c.r + 0.587f * c.g + 0.114f * c.b < 92f;
                }
                var body = new bool[POSTER_W * POSTER_H];
                var todo = new Stack<int>();
                int start = (int)CHEST.y * POSTER_W + (int)CHEST.x;
                if (!Dark((int)CHEST.x, (int)CHEST.y)) return null;
                body[start] = true;
                todo.Push(start);
                while (todo.Count > 0)
                {
                    int i = todo.Pop(), x = i % POSTER_W, y = i / POSTER_W;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= POSTER_W || ny >= POSTER_H) continue;
                        int n = ny * POSTER_W + nx;
                        if (body[n] || !Dark(nx, ny)) continue;
                        body[n] = true;
                        todo.Push(n);
                    }
                }
                return body;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range: silhouette not read: " + e.Message);
                return null;
            }
        }

        // ---- shooting ---------------------------------------------------------

        private void Trigger(Vector2 point, Vector2 mouse)
        {
            if (index < 0) return;
            bool down = Input.GetMouseButtonDown(0) && Inside(mouse);
            if (!Input.GetMouseButton(0)) trigger = false;
            if (rounds <= 0 && time >= nextShot) rounds = mag;   // reloaded
            if (jammed)
            {
                if (down && time >= nextShot) Rack();
                return;
            }
            if ((Input.GetMouseButtonDown(1) && Inside(mouse) || Input.GetKeyDown(KeyCode.R)) && rounds < mag && time >= nextShot)
            {
                Reload(time);   // right click or R, a round short at least: a fresh magazine
                return;
            }
            if (down)
            {
                pressAt = time;
                trigger = true;
            }
            if (time < nextShot) return;
            // a click just before the gun is ready is kept; an automatic fires while held
            if (fire.auto ? trigger : time - pressAt <= BUFFER)
            {
                pressAt = -10f;
                Shoot(point);
            }
        }

        private void Rack()
        {
            jammed = false;
            if (noticeUntil == float.MaxValue) noticeUntil = time;   // the jam notice goes
            trigger = false;
            nextShot = time + RACK;
            Play(Own(gun.soundSelect, fire.rack), 1f, 0.8f);
            Recoil(-0.35f);   // racked: the gun dips
            SetStatus(Gsx.L("range_game_score", score), TEXT);
        }

        private void Shoot(Vector2 point)
        {
            // a fast gun fires more rounds: its jam chance per round is lowered, down to 40%
            if (UnityEngine.Random.value * 100f < JamPercent(reliability, reloaded) * Mathf.Clamp(fire.delay / COOLDOWN, 0.4f, 1f))
            {
                jammed = true;
                trigger = false;
                nextShot = time + 0.1f;
                Play("click_vintage", 0.8f, 0.9f);
                SetStatus(Gsx.L("range_game_jam"), JAM);
                Notice(Gsx.L("range_game_jam"), JAM, JAM_AT, float.MaxValue);
                return;
            }
            nextShot = time + fire.delay;
            if (--rounds <= 0) Reload(time + fire.delay * 0.5f);
            ShotSound();
            float k = Kick(recoil) * fire.kick;
            kick += new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f) * k, k);
            Recoil(Mathf.Clamp(k / 45f, 0.3f, 1.6f));
            Flash();
            shakeAt = time;
            shakeSize = Mathf.Clamp(k * 0.06f, 2f, 12f);
            shotAt = time;
            if (fire.casing) Eject(false);
            if (fire.shell || fire.bolt) pumpAt = time + (fire.bolt ? 0.16f : 0.28f);

            int best = -1, dust = 0;
            bool bestHead = false;
            Vector2 bestLocal = Vector2.zero, bestPoint = point;
            for (int i = 0; i < fire.pellets; i++)
            {
                bool centre = i == 0 && fire.pellets > 1;
                Vector2 p = centre ? point : point + UnityEngine.Random.insideUnitCircle * fire.spread * R;
                int pts = Evaluate(p, out Vector2 local, out bool head);
                if (i > 0 && pts > fire.stray)
                {
                    pts = fire.stray;
                    head = false;
                }
                if (pts < 0)   // the backstop: a puff and a mark that stays; buckshot peppers it
                {
                    Pock(p);
                    if (dust++ < 4) Dust(p, fire.pellets > 1 ? 2 : 5);
                    continue;
                }
                AddHole(local, fire.hole);
                if (!armored) Shreds(p, fire.pellets > 1 ? 1 : fire.hole + 1);
                if (pts > best || (pts == best && head && !bestHead))
                {
                    best = pts;
                    bestHead = head;
                    bestLocal = local;
                    bestPoint = p;
                }
            }
            if (dust > 0) Play("debris_impact2", UnityEngine.Random.Range(0.9f, 1.1f), fire.pellets > 1 ? 0.45f : 0.35f);
            if (best < 0) return;
            swingVel += (bestLocal.x >= 0f ? -1f : 1f) * 20f;   // pushed by the side it was hit on
            if (armored)   // the plate rings by caliber: a .22 high, a 12 gauge low
            {
                Sparks(bestPoint);
                Play("scrap_metal_drop", steelPitch, 0.5f);
            }
            else Play("debris_impact", 1.4f, 0.35f);
            if (best == 0)
            {
                Pop(bestPoint, "0", Hex(GRADE_COLOR[0]));   // paper: the hole stays, the target too
                return;
            }
            if (civilian)
            {
                score = Mathf.Max(0, score - CIVILIAN_COST);
                streak = 0;
                Pop(bestPoint, "-" + CIVILIAN_COST, JAM);
                Play(HIT, 0.5f, 0.5f);
                hitAt = countAt = time;
                hitColor = JAM;
                SetStatus(Gsx.L("range_game_score", score), TEXT);
                slide = 0f;
                state = St.Hit;
                stateAt = time;
                return;
            }
            if (--hp > 0)
            {
                Play("PING_SONAR2", 1.45f * steelPitch, 0.4f);   // armor rings
                return;
            }
            int before = Grade(gun, score);
            score += best;
            results[index] = best;
            heads[index] = bestHead;
            Pop(bestPoint, "+" + best, PointColor(best));
            if (bestHead)   // a head shot: its own word and a sharper ring
            {
                Pop(bestPoint + new Vector2(0f, 70f), Gsx.L("range_game_head"), JAM);
                Play(HIT, 1.5f, 0.35f, 0.06f);
            }
            streak = best == 3 ? streak + 1 : 0;
            if (streak > 0 && streak % STREAK == 0)
            {
                score += STREAK_BONUS;
                Pop(bestPoint + new Vector2(0f, bestHead ? 140f : 70f), Gsx.L("range_game_streak", STREAK_BONUS), TEXT);
                Play(HIT, 2f, 0.4f, 0.12f);
            }
            hitAt = time;
            hitColor = PointColor(best);
            countAt = time;
            Play(HIT, best == 3 ? 1.26f : best == 2 ? 1f : 0.84f, 0.35f + 0.1f * best);   // a major third a point
            if (Grade(gun, score) > before) slowUntil = Time.unscaledTime + SLOW_TIME;   // a medal won: the shot slows down
            SetStatus(Gsx.L("range_game_score", score), TEXT);
            slide = 0f;
            state = St.Hit;
            stateAt = time;
        }

        /// <summary>Empties the gun and loads it from `from`: the hand dips, the rounds come back one by one.</summary>
        private void Reload(float from)
        {
            rounds = 0;
            trigger = false;
            reloadFrom = from;
            nextShot = from + fire.reload;
            Play(fire.reloadSound, 1f, 0.7f, from - time);
        }

        private void Pump()
        {
            pumpAt = -1f;
            if (fire.bolt)   // bolt back (the brass flies out), then forward
            {
                Play("cocking2-1", 1f, 0.6f);
                Play("cocking2-2", 1f, 0.6f, 0.12f);
                Eject(false);
                Recoil(0.25f);   // the hand comes back a little
                return;
            }
            Play("shotgun_pump", 1f, 0.6f);
            Eject(true);
        }

        private static Color PointColor(int points) => Hex(GRADE_COLOR[Mathf.Clamp(points, 0, 3)]);

        /// <summary>A hole the gun's size: a buckshot pellet 1 pixel, a bullet 2, a revolver or slug a 3 pixel cross.</summary>
        private void AddHole(Vector2 local, int px)
        {
            if (hole != null)
            {
                HolePart(local, hole.rect.size * SCALE, hole);
                return;
            }
            HolePart(local, (px >= 3 ? new Vector2(3f, 1f) : new Vector2(px, px)) * SCALE, null);
            if (px >= 3) HolePart(local, new Vector2(1f, 3f) * SCALE, null);
        }

        private void HolePart(Vector2 local, Vector2 size, Sprite sprite)
        {
            Image h = NewImage("GsxRangeHole", target, sprite != null ? Color.white : DARK, sprite);
            h.rectTransform.sizeDelta = size;
            h.rectTransform.localPosition = local;
            holes.Add(h.gameObject);
        }

        // ---- the result: the medal comes down the rail's wire, rings, swings and glints ----

        private const float END_DROP = 0.55f, END_CLICK = 1.2f;
        private const float HANG_Y = 250f, MEDAL_UNIT = 8f;   // lane units: where the medal hangs, per medal pixel
        private float endAt = -1f, landAt = -1f, medalAngle, medalVel, twinkleAt;
        private int endGrade;
        private bool closable;
        private RectTransform endMedal, endWire, endText;
        private Image veil;
        private TextMeshProUGUI[] endTexts;
        private Color[] endColors;

        private void Finish()
        {
            if (finished) return;
            finished = true;
            Rail(false);
            Cursor.visible = cursorWas;   // for the window's cross
            if (target != null) target.gameObject.SetActive(false);
            if (wire != null) wire.gameObject.SetActive(false);
            if (timer != null) timer.gameObject.SetActive(false);
            if (reticle != null) reticle.gameObject.SetActive(false);
            aim = ZoneCentre();
            endGrade = Grade(gun, score);
            endAt = time;
            Report();
            try
            {
                SetStatus(ResultText(false), TEXT);
                veil = NewImage("GsxRangeVeil", lane, Color.clear, null);
                veil.rectTransform.sizeDelta = new Vector2(VIEW_W, VIEW_H);
                veil.transform.SetSiblingIndex(world.GetSiblingIndex() + 1);   // over the range, under the bench and the gun
                Sprite ms = endGrade > 0 ? medals[endGrade] : null;
                if (ms != null)
                {
                    endWire = NewImage("GsxRangeEndWire", lane, DARK, null).rectTransform;
                    endWire.pivot = new Vector2(0.5f, 0f);
                    Image m = NewImage("GsxRangeEndMedal", lane, MedalTint(endGrade), ms);
                    endMedal = m.rectTransform;
                    endMedal.pivot = new Vector2(0.5f, 1f);
                    endMedal.sizeDelta = ms.rect.size * MEDAL_UNIT;
                    endMedal.anchoredPosition = new Vector2(0f, VIEW_H);
                }
                if (font != null)
                {
                    endText = NewImage("GsxRangeEndText", lane, Color.clear, null).rectTransform;
                    endText.sizeDelta = new Vector2(1000f, 200f);
                    endText.anchoredPosition = new Vector2(0f, ms != null ? HANG_Y - ms.rect.height * MEDAL_UNIT - 110f : 60f);
                    endText.localScale = Vector3.zero;
                    string banner = Gsx.L("range_banner_" + endGrade), line = Gsx.L("range_game_final", score, MAX_SCORE);
                    bool beatVex = score > VexBest;
                    string record = beatVex ? Gsx.L("range_game_beat_vex", VexBest) : newBest ? Gsx.L("range_game_new_best") : best >= 0 ? Gsx.L("range_game_best", best) : "";
                    endTexts = new[]
                    {
                        Text(endText, banner, 76f, new Vector2(5f, 30f)), Text(endText, banner, 76f, new Vector2(0f, 35f)),
                        Text(endText, line, 42f, new Vector2(3f, -43f)), Text(endText, line, 42f, new Vector2(0f, -40f)),
                        Text(endText, record, 34f, new Vector2(3f, -93f)), Text(endText, record, 34f, new Vector2(0f, -90f)),
                    };
                    var shadow = new Color(0.08f, 0.07f, 0.1f, 0.85f);
                    endColors = new[] { shadow, Hex(GRADE_COLOR[endGrade]), shadow, TEXT, shadow, beatVex || newBest ? Hex(GRADE_COLOR[3]) : Hex(GRADE_COLOR[0]) };
                    for (int i = 0; i < endTexts.Length; i++)
                    {
                        endTexts[i].rectTransform.sizeDelta = new Vector2(1000f, 100f);
                        endTexts[i].color = endColors[i];
                    }
                }
                if (endGrade == 0) Play("click_vintage", 0.6f, 0.8f);
                else Play("pistol_move1", 0.8f, 0.5f);   // the wire runs
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range result screen: " + e.Message);
            }
        }

        private string ResultText(bool more) =>
            "<size=130%><color=#" + GRADE_COLOR[endGrade] + ">" + Gsx.L("range_banner_" + endGrade) + "</color></size>\n"
            + Gsx.L("range_game_final", score, MAX_SCORE) + (more ? "  " + Gsx.L("range_game_continue") : "");

        private void UpdateEnd()
        {
            if (endAt < 0f) return;
            float t = time - endAt, dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            try
            {
                if (veil != null) veil.color = new Color(0f, 0f, 0f, 0.55f * Mathf.Clamp01(t / 0.35f));
                if (landAt < 0f && t >= (endMedal != null ? END_DROP : 0.25f)) Land();
                if (endMedal != null)
                {
                    float y;
                    if (landAt < 0f)
                    {
                        float u = t / END_DROP;
                        y = HANG_Y + (VIEW_H / 2f + 40f - HANG_Y) * (1f - u * u);   // runs down, faster and faster
                    }
                    else
                    {
                        float s = time - landAt;
                        y = HANG_Y - 26f * Mathf.Exp(-7f * s) * Mathf.Sin(20f * s);   // the wire's jerk
                        medalVel += (-40f * medalAngle - 2.6f * medalVel) * dt;
                        medalAngle = Mathf.Clamp(medalAngle + medalVel * dt, -20f, 20f);
                    }
                    endMedal.anchoredPosition = new Vector2(0f, y);
                    endMedal.localRotation = Quaternion.Euler(0f, 0f, medalAngle);
                    endWire.anchoredPosition = new Vector2(0f, y);
                    endWire.sizeDelta = new Vector2(SCALE, Mathf.Max(0f, VIEW_H / 2f - y));
                    if (landAt >= 0f && time >= twinkleAt)
                    {
                        twinkleAt = time + UnityEngine.Random.Range(0.2f, 0.45f);
                        Twinkle(MedalPoint(UnityEngine.Random.insideUnitCircle * 5f));
                    }
                }
                if (endText != null && landAt >= 0f)
                {
                    float s = time - landAt;
                    endText.localScale = Vector3.one * (s < 0.1f ? Mathf.Lerp(0.3f, 1.25f, s / 0.1f) : s < 0.22f ? Mathf.Lerp(1.25f, 1f, (s - 0.1f) / 0.12f) : 1f);
                }
                if (!closable && t >= END_CLICK)
                {
                    closable = true;
                    SetStatus(ResultText(true), TEXT);
                    Notice(Gsx.L("range_game_continue"), Hex(GRADE_COLOR[0]),
                        endText != null ? endText.anchoredPosition + new Vector2(0f, -140f) : new Vector2(0f, -100f), float.MaxValue);
                }
            }
            catch (Exception e)
            {
                endAt = -1f;
                closable = true;
                Gsx.Log.Warning("Range result screen: " + e.Message);
            }
            if (closable && Input.GetMouseButtonDown(0)) BeginClose();
        }

        /// <summary>Lane point of a medal pixel offset from the disc's middle (24 pixels under the ribbon's top).</summary>
        private Vector2 MedalPoint(Vector2 px) =>
            (Vector2)lane.InverseTransformPoint(endMedal.TransformPoint(new Vector3(px.x * MEDAL_UNIT, (-24f + px.y) * MEDAL_UNIT, 0f))) - lane.rect.center;

        private void Land()
        {
            landAt = time;
            shakeAt = time;
            shakeSize = endGrade > 0 ? 4f + 2f * endGrade : 0f;
            if (endGrade == 0) return;
            medalVel = (UnityEngine.Random.value < 0.5f ? -1f : 1f) * (60f + 15f * endGrade);
            Vector2 c = endMedal != null ? MedalPoint(Vector2.zero) : Vector2.zero;
            Color gc = Hex(GRADE_COLOR[endGrade]);
            for (int i = 0; i < 10 + 8 * endGrade; i++)
                AddBit(lane, c, Vector2.one * UnityEngine.Random.Range(1f, 2f) * MEDAL_UNIT * 0.5f, i % 3 == 0 ? Color.white : i % 3 == 1 ? TEXT : gc,
                    UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(300f, 750f), UnityEngine.Random.Range(-400f, 400f), 1100f, 0.9f);
            Play("metal_snap", 0.9f, 0.7f);
            Play(MEDAL, endGrade >= 3 ? 1.26f : endGrade == 2 ? 1.12f : 1f, 0.6f);
            if (endGrade >= 3) Play("register", 1f, 0.55f, 0.2f);
            if (newBest)
            {
                Play(HIT, 1.5f, 0.45f, 0.45f);
                Play(HIT, 2f, 0.4f, 0.53f);
            }
        }

        /// <summary>A four-point glint: a 3 pixel cross that fades.</summary>
        private void Twinkle(Vector2 at)
        {
            float u = MEDAL_UNIT * 0.5f;
            AddBit(lane, at, new Vector2(3f, 1f) * u, Color.white, Vector2.zero, 0f, 0f, 0.35f);
            AddBit(lane, at, new Vector2(1f, 3f) * u, Color.white, Vector2.zero, 0f, 0f, 0.35f);
        }

        /// <summary>Hands the score over once, and keeps it as the gun's best if it beats it (a run that started only).</summary>
        private void Report()
        {
            if (reported) return;
            reported = true;
            Action<int> d = done;
            done = null;
            if (d != null && index >= 0 && gun != null && score > best)
            {
                newBest = best >= 0 || score > 0;   // the first run sets the record without a fanfare at 0
                try { ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_BEST + gun.identifier, score); }
                catch (Exception e) { Gsx.Log.Warning("Range: best not kept: " + e.Message); }
            }
            try { d?.Invoke(score); }
            catch (Exception e) { Gsx.Log.Warning("Range: result failed: " + e.Message); }
        }

        private void OnDestroy()
        {
            Report();   // closed early: what was hit so far
            RangeAmbience.Leave();
            Interactable.isPaused = false;
            Cursor.visible = cursorWas;
            if (shade != null) RangeFade.Over(shade.transform.parent, FADE_IN);   // back to the room from black
            if (shade != null) Destroy(shade);   // the lane and all it holds; the sprites stay (game's or cached)
            try { closed?.Invoke(); }
            catch (Exception e) { Gsx.Log.Warning("Range: closing failed: " + e.Message); }
        }

        // ---- feedback: reticle, shake, points, bits ---------------------------

        private float shotAt = -10f, hitAt = -10f, countAt = -10f, shakeAt = -10f, shakeSize;
        private Color hitColor = Color.white;

        private void LookReticle()
        {
            float t = time - shotAt;
            reticle.localScale = Vector3.one * (1f + 0.45f * Mathf.Clamp01(1f - t / 0.12f));
            Color c = jammed ? JAM : time - hitAt < 0.25f ? hitColor : Color.white;
            if (Reloading) c.a = 0.45f;
            reticleImage.color = c;
        }

        private bool Reloading => rounds <= 0 && time < nextShot;

        private void UpdateShake()
        {
            float t = time - shakeAt;
            world.anchoredPosition = t < 0.12f ? UnityEngine.Random.insideUnitCircle.normalized * shakeSize * (1f - t / 0.12f) : Vector2.zero;
        }

        private sealed class Floating
        {
            public RectTransform rt;
            public TextMeshProUGUI[] texts;
            public Color[] colors;
            public Vector2 at;
            public float born;
        }

        private readonly List<Floating> pops = new List<Floating>();

        /// <summary>"+3" at the impact: pops, rises, fades in 0.6 s.</summary>
        private void Pop(Vector2 lanePoint, string text, Color color)
        {
            if (font == null) return;
            RectTransform rt = NewImage("GsxRangePop", world, Color.clear, null).rectTransform;
            rt.sizeDelta = new Vector2(160f, 80f);
            var f = new Floating
            {
                rt = rt,
                at = WorldPoint(lanePoint) + new Vector2(0f, 30f),
                born = time,
                texts = new[] { Text(rt, text, 52f, new Vector2(4f, -4f)), Text(rt, text, 52f, Vector2.zero) },
                colors = new[] { new Color(0.08f, 0.07f, 0.1f, 0.85f), color },
            };
            pops.Add(f);
            UpdatePop(f);
        }

        private void UpdatePops()
        {
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                if (UpdatePop(pops[i])) continue;
                Destroy(pops[i].rt.gameObject);
                pops.RemoveAt(i);
            }
        }

        private bool UpdatePop(Floating f)
        {
            float t = time - f.born;
            if (t >= 0.6f || f.rt == null) return false;
            float s = t < 0.08f ? Mathf.Lerp(0.3f, 1.4f, t / 0.08f) : t < 0.16f ? Mathf.Lerp(1.4f, 1f, (t - 0.08f) / 0.08f) : 1f;
            f.rt.localScale = Vector3.one * s;
            f.rt.anchoredPosition = f.at + new Vector2(0f, 70f * (1f - (1f - t / 0.6f) * (1f - t / 0.6f)));
            float alpha = t < 0.3f ? 1f : 1f - (t - 0.3f) / 0.3f;
            for (int i = 0; i < f.texts.Length; i++)
            {
                Color c = f.colors[i];
                c.a *= alpha;
                f.texts[i].color = c;
            }
            return true;
        }

        private TextMeshProUGUI Text(Transform parent, string text, float size, Vector2 offset)
        {
            var go = new GameObject("GsxRangeText", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;   // one line each ("Headshot!" was cut in two)
            t.raycastTarget = false;
            t.text = text;
            RectTransform rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(240f, 100f);
            rt.anchoredPosition = offset;
            return t;
        }

        private sealed class Bit
        {
            public RectTransform rt;
            public Image img;
            public Vector2 v;
            public float spin, gravity, born, life;
        }

        private readonly List<Bit> bits = new List<Bit>();

        private void AddBit(Transform parent, Vector2 at, Vector2 size, Color color, Vector2 v, float spin, float gravity, float life)
        {
            Image img = NewImage("GsxRangeBit", parent, color, null);
            img.rectTransform.sizeDelta = size;
            img.rectTransform.anchoredPosition = at;
            bits.Add(new Bit { rt = img.rectTransform, img = img, v = v, spin = spin, gravity = gravity, born = time, life = life });
        }

        private void UpdateBits(float dt)
        {
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Bit b = bits[i];
                float t = time - b.born;
                if (b.rt == null || t >= b.life)
                {
                    if (b.rt != null) Destroy(b.rt.gameObject);
                    bits.RemoveAt(i);
                    continue;
                }
                b.v.y -= b.gravity * dt;
                b.rt.anchoredPosition += b.v * dt;
                b.rt.localRotation = Quaternion.Euler(0f, 0f, b.rt.localEulerAngles.z + b.spin * dt);
                Color c = b.img.color;
                c.a = Mathf.Clamp01((b.life - t) / Mathf.Min(0.2f, b.life * 0.5f));
                b.img.color = c;
            }
        }

        /// <summary>A spent case (brass) or, at the pump, a 12 gauge shell (red) thrown up and right of the gun.</summary>
        private void Eject(bool shell)
        {
            if (hand == null) return;
            Vector2 at = hand.anchoredPosition + port;
            Vector2 size = shell ? new Vector2(5f, 2.5f) * PIXEL * HELD : new Vector2(3f, 1.5f) * PIXEL * HELD;
            AddBit(lane, at, size, shell ? Hex("9c3738") : BRASS,
                new Vector2(UnityEngine.Random.Range(380f, 520f), UnityEngine.Random.Range(520f, 720f)),
                UnityEngine.Random.Range(900f, 1500f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f), 2800f, 0.65f);
        }

        private void Dust(Vector2 lanePoint, int n)
        {
            Vector2 at = WorldPoint(lanePoint);
            for (int i = 0; i < n; i++)
                AddBit(world, at, Vector2.one * UnityEngine.Random.Range(1.5f, 2.5f) * SCALE, i % 2 == 0 ? Hex("8c8a84") : Hex("5f6868"),
                    new Vector2(UnityEngine.Random.Range(-160f, 160f), UnityEngine.Random.Range(60f, 220f)), 0f, 500f, 0.4f);
        }

        private const int POCKS = 160;
        private readonly Queue<GameObject> pocks = new Queue<GameObject>();

        /// <summary>A mark on the backstop where a round went past the target; the oldest go first.</summary>
        private void Pock(Vector2 lanePoint)
        {
            Image m = NewImage("GsxRangePock", world, new Color(0.13f, 0.11f, 0.16f, 0.75f), null);
            m.rectTransform.sizeDelta = Vector2.one * SCALE;
            m.rectTransform.anchoredPosition = WorldPoint(lanePoint);
            m.transform.SetSiblingIndex(1);   // on the wall, under the target
            pocks.Enqueue(m.gameObject);
            if (pocks.Count > POCKS) Destroy(pocks.Dequeue());
        }

        /// <summary>Paper torn out of the hole, toward the shooter.</summary>
        private void Shreds(Vector2 lanePoint, int n)
        {
            Vector2 at = WorldPoint(lanePoint);
            for (int i = 0; i < n; i++)
                AddBit(world, at, new Vector2(UnityEngine.Random.Range(1f, 2f), 1f) * SCALE, i % 2 == 0 ? Hex("d8cfb4") : Hex("a89f88"),
                    new Vector2(UnityEngine.Random.Range(-220f, 220f), UnityEngine.Random.Range(40f, 260f)), UnityEngine.Random.Range(-600f, 600f), 900f, 0.5f);
        }

        private void Sparks(Vector2 lanePoint)
        {
            Vector2 at = WorldPoint(lanePoint);
            for (int i = 0; i < 6; i++)
                AddBit(world, at, Vector2.one * UnityEngine.Random.Range(1f, 1.5f) * SCALE, i % 2 == 0 ? TEXT : Hex("e8a050"),
                    UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(300f, 600f), 0f, 1200f, 0.25f);
        }

        private Vector2 WorldPoint(Vector2 lanePoint) =>
            (Vector2)world.InverseTransformPoint(lane.TransformPoint(lanePoint + lane.rect.center)) - world.rect.center;

        // ---- the bench: score, gauge with its medals, one mark per target; the magazine at the bottom left ----
        // On the game's day screen (sprite calendar, as in the store: the screen at SCREEN_X/Y, its beige face at
        // FACE_X/Y), hung from the ceiling at the top left, left of the targets' zone, SCREEN_PX units a pixel (further
        // back than the lane); the game's scan lines (calendar_top-Sheet_0..3, the face's size) roll over it.
        // Ink: the colour of the store screen's text.

        private const int SCREEN_X = 177, SCREEN_Y = 19, SCREEN_W = 125, SCREEN_H = 84, FACE_X = 12, FACE_Y = 11, FACE_W = 100, FACE_H = 61;
        private const float SCREEN_PX = 3f, PAD = 10f, GAUGE_W = FACE_W * SCREEN_PX - 2f * PAD, MAG_W = 320f, MEDAL_PX = 2f;
        // its centre: right edge at -560 (the targets start past -460), top under 70 units of wire
        private static readonly Vector2 SCREEN_AT = new Vector2(-560f - SCREEN_W * SCREEN_PX / 2f, 470f - SCREEN_H * SCREEN_PX / 2f);
        private static readonly Vector2 MAG_AT = new Vector2(-920f, -500f);   // the magazine's bottom left
        private static readonly Color INK = Hex("cc7755"), FACE = Hex("e0d09b");
        private static Color Ink(float a) => new Color(INK.r, INK.g, INK.b, a);
        private static readonly Color PENDING = Ink(0.2f);
        private static Sprite screenFrame;
        private Image scanLines;
        private readonly Sprite[] scanFrames = new Sprite[4];
        private RectTransform counter, gaugeFill;
        private TextMeshProUGUI[] counterTexts;
        private Image gaugeFillImage;
        private readonly List<Image> benchMedals = new List<Image>();
        private readonly float[] medalAt = { -10f, -10f, -10f };
        private readonly List<Image> pips = new List<Image>();
        private readonly List<Image> magazine = new List<Image>();
        private readonly Sprite[] medals = new Sprite[4];
        private Sprite roundSprite;
        private Vector2 roundArt;   // a round's size on screen before it is turned tip up
        private readonly List<Image> headDots = new List<Image>();
        private TextMeshProUGUI magCount;
        private int shownScore = -1, shownRounds = -1;
        private static readonly Color LOCKED = new Color(0.2f, 0.18f, 0.25f, 1f), EMPTY = new Color(0.27f, 0.25f, 0.32f, 0.7f);

        /// <summary>Our medals and rounds (Recipes/range_*.png); the game's medal for all three if one is missing.</summary>
        private void LoadBenchSprites()
        {
            Sprite game = null;
            for (int g = 1; g <= 3; g++)
            {
                medals[g] = ModSprite("gsx_range_medal_" + g) ?? RecipeSprite("gsx_range_medal_" + g, "Recipes/range_medal_" + g + ".png");
                if (medals[g] == null) medals[g] = game ?? (game = GameSprite("scav_medal", 16, 32));
            }
            string r = fire.round.ToString().ToLowerInvariant();   // pistol, revolver, smg, rifle, sniper, shell
            roundSprite = ModSprite("gsx_range_round_" + r) ?? RecipeSprite("gsx_range_round_" + r, "Recipes/range_round_" + r + ".png");
        }

        /// <summary>The game's medal stands in for silver and gold: tinted.</summary>
        private Color MedalTint(int grade) => grade > 1 && medals[grade] != null && !Gsx.IsModSprite(medals[grade])
            ? (grade == 2 ? new Color(0.85f, 0.9f, 0.95f) : new Color(1f, 0.9f, 0.45f)) : Color.white;

        private void BuildBench()
        {
            try
            {
                LoadBenchSprites();
                // Rounds stand tip up (the art is a profile, tip to the right), at a whole scale; past two rows, a count.
                roundArt = roundSprite != null ? roundSprite.rect.size : new Vector2(7f, 3f);
                int px = Mathf.Max(1, Mathf.FloorToInt(36f / roundArt.x));
                roundArt *= px;
                Vector2 rs = new Vector2(roundArt.y, roundArt.x);
                int perRow = Mathf.Clamp(Mathf.FloorToInt(MAG_W / (rs.x + 4f)), 1, 20);
                bool counted = mag > 2 * perRow;
                int shown = counted ? 1 : mag, rows = counted ? 1 : (mag + perRow - 1) / perRow;
                perRow = (shown + rows - 1) / rows;
                // the screen on two wires; without the game's sprite, a plain face of the same size
                Vector2 size = new Vector2(SCREEN_W, SCREEN_H) * SCREEN_PX, topLeft = SCREEN_AT + new Vector2(-size.x, size.y) / 2f;
                foreach (float side in new[] { -0.3f, 0.3f })
                {
                    Image w = NewImage("GsxRangeScreenWire", lane, DARK, null);
                    w.rectTransform.pivot = new Vector2(0.5f, 0f);
                    w.rectTransform.sizeDelta = new Vector2(SCREEN_PX, VIEW_H / 2f - topLeft.y + 2f * SCREEN_PX);
                    w.rectTransform.anchoredPosition = new Vector2(SCREEN_AT.x + side * size.x, topLeft.y - 2f * SCREEN_PX);
                }
                if (screenFrame == null) screenFrame = Cut(GameSprite("calendar", 960, 540), SCREEN_X, SCREEN_Y, SCREEN_W, SCREEN_H);
                Sprite frame = screenFrame;
                Image screen = NewImage("GsxRangeScreen", lane, frame != null ? Color.white : FACE, frame);
                screen.rectTransform.sizeDelta = size;
                screen.rectTransform.anchoredPosition = SCREEN_AT;
                // the gauge across the top, medals hanging from it; score and records under it on the left; marks at the bottom
                float fx = topLeft.x + FACE_X * SCREEN_PX, fy = topLeft.y - FACE_Y * SCREEN_PX;
                if (font != null)
                {
                    counter = NewImage("GsxRangeCounter", lane, Color.clear, null).rectTransform;
                    counter.sizeDelta = new Vector2(140f, 100f);
                    counter.anchoredPosition = new Vector2(fx + PAD + 45f, fy - 56f);
                    // left-aligned on the face's padding: the text box is 240 wide, the counter's centre 45 in
                    counterTexts = new[] { Text(counter, "0", 54f, new Vector2(75f, 0f)) };
                    counterTexts[0].color = INK;
                    counterTexts[0].alignment = TextAlignmentOptions.Left;
                    // the gun's best, and Vex's with that kind of gun, under the score
                    var under = new List<string>();
                    if (best >= 0) under.Add(Gsx.L("range_game_best", best));
                    under.Add(Gsx.L("range_game_vex", VexBest));
                    for (int i = 0; i < under.Count; i++)
                    {
                        TextMeshProUGUI b = Text(counter, under[i], 14f, new Vector2(75f, -46f - 20f * i));
                        b.alignment = TextAlignmentOptions.Left;
                        b.color = Ink(0.8f);
                        b.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
                    }
                }
                float x0 = fx + PAD, gy = fy - PAD - 7f;
                Image gauge = NewImage("GsxRangeGauge", lane, Ink(0.25f), null);
                gauge.rectTransform.pivot = new Vector2(0f, 0.5f);
                gauge.rectTransform.sizeDelta = new Vector2(GAUGE_W, 14f);
                gauge.rectTransform.anchoredPosition = new Vector2(x0, gy);
                gaugeFillImage = NewImage("GsxRangeGaugeFill", gauge.rectTransform, INK, null);
                gaugeFill = gaugeFillImage.rectTransform;
                gaugeFill.anchorMin = gaugeFill.anchorMax = new Vector2(0f, 0.5f);
                gaugeFill.pivot = new Vector2(0f, 0.5f);
                gaugeFill.sizeDelta = new Vector2(0f, 14f);
                int[] need = Needed(gun);
                for (int g = 0; g < 3; g++)
                {
                    float x = x0 + GAUGE_W * need[g] / MAX_SCORE;
                    Sprite ms = medals[g + 1];
                    if (ms != null)
                    {
                        Image m = NewImage("GsxRangeMedal", lane, LOCKED, ms);   // hangs from the gauge by its ribbon
                        m.rectTransform.pivot = new Vector2(0.5f, 1f);
                        m.rectTransform.sizeDelta = ms.rect.size * MEDAL_PX;
                        m.rectTransform.anchoredPosition = new Vector2(x, gy - 7f);
                        benchMedals.Add(m);
                    }
                    Image n = NewImage("GsxRangeNotch", lane, DARK, null);
                    n.rectTransform.sizeDelta = new Vector2(5f, 24f);
                    n.rectTransform.anchoredPosition = new Vector2(x, gy);
                }
                float py = fy - FACE_H * SCREEN_PX + PAD + 12f;
                for (int i = 0; i < TARGETS; i++)
                {
                    Image p = NewImage("GsxRangePip", lane, PENDING, null);
                    p.rectTransform.sizeDelta = new Vector2(18f, 18f);
                    p.rectTransform.anchoredPosition = new Vector2(x0 + 9f + i * (GAUGE_W - 18f) / (TARGETS - 1), py);
                    pips.Add(p);
                    Image dot = NewImage("GsxRangeHeadDot", p.rectTransform, DARK, null);   // a head shot
                    dot.rectTransform.sizeDelta = new Vector2(6f, 6f);
                    dot.gameObject.SetActive(false);
                    headDots.Add(dot);
                }
                // the magazine on the floor at the bottom left, rows going up
                float step = perRow > 1 ? Mathf.Min(rs.x + 6f, (MAG_W - rs.x) / (perRow - 1)) : 0f;
                float mx = MAG_AT.x, ry = MAG_AT.y + rs.y / 2f;
                for (int i = 0; i < shown; i++)
                {
                    Vector2 at = new Vector2(mx + rs.x / 2f + (i % perRow) * step, ry + (i / perRow) * (rs.y + 8f));
                    // a drop shadow two art pixels down right, under the round, darker than the floor
                    foreach (bool shadow in new[] { true, false })
                    {
                        Image c = NewImage(shadow ? "GsxRangeRoundShadow" : "GsxRangeRound", lane,
                            shadow ? new Color(0.08f, 0.07f, 0.1f, 0.85f) : roundSprite != null ? Color.white : BRASS, roundSprite);
                        c.rectTransform.sizeDelta = roundArt;
                        c.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // tip up
                        c.rectTransform.anchoredPosition = at + (shadow ? new Vector2(2f * px, -2f * px) : Vector2.zero);
                        if (!shadow) magazine.Add(c);
                    }
                }
                scanFrames[0] = GameSprite("calendar_top-Sheet_0", FACE_W, FACE_H);
                if (scanFrames[0] != null)
                {
                    for (int i = 1; i < scanFrames.Length; i++) scanFrames[i] = GameSprite("calendar_top-Sheet_" + i, FACE_W, FACE_H) ?? scanFrames[0];
                    scanLines = NewImage("GsxRangeScanLines", lane, Color.white, scanFrames[0]);
                    scanLines.rectTransform.sizeDelta = new Vector2(FACE_W, FACE_H) * SCREEN_PX;
                    scanLines.rectTransform.anchoredPosition = new Vector2(fx, fy) + new Vector2(FACE_W, -FACE_H) * SCREEN_PX / 2f;
                }
                if (counted && font != null)
                {
                    RectTransform at = NewImage("GsxRangeMagCount", lane, Color.clear, null).rectTransform;
                    at.sizeDelta = Vector2.zero;
                    at.anchoredPosition = new Vector2(mx + rs.x + 12f, ry);
                    magCount = Text(at, "", 34f, new Vector2(120f, 0f));   // left edge on the anchor
                    magCount.alignment = TextAlignmentOptions.Left;
                    magCount.color = TEXT;
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range bench: " + e.Message);
            }
        }

        private void UpdateBench()
        {
            if (counterTexts != null)
            {
                if (shownScore != score)
                {
                    shownScore = score;
                    foreach (TextMeshProUGUI t in counterTexts) t.text = score.ToString();
                }
                float t0 = time - countAt;
                counter.localScale = Vector3.one * (1f + 0.35f * Mathf.Clamp01(1f - t0 / 0.2f));
            }
            if (gaugeFill != null)
            {
                gaugeFill.sizeDelta = new Vector2(GAUGE_W * Mathf.Clamp01((float)score / MAX_SCORE), 14f);
                gaugeFillImage.color = score >= need[0] ? INK : Ink(0.6f);
                for (int g = 0; g < benchMedals.Count; g++)
                {
                    if (score < need[g]) continue;
                    RectTransform rt = benchMedals[g].rectTransform;
                    if (medalAt[g] < 0f)   // just won: it lights up, swings on its ribbon, rings
                    {
                        medalAt[g] = time;
                        Play(MEDAL, Mathf.Pow(1.12f, g), 0.5f);
                        Vector2 c = rt.anchoredPosition - new Vector2(0f, rt.sizeDelta.y * 0.75f);
                        for (int i = 0; i < 8; i++)
                            AddBit(lane, c, Vector2.one * 2f * MEDAL_PX, i % 2 == 0 ? TEXT : Hex(GRADE_COLOR[g + 1]),
                                UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(160f, 320f), 0f, 400f, 0.45f);
                    }
                    float t = time - medalAt[g];
                    benchMedals[g].color = MedalTint(g + 1);
                    rt.localScale = Vector3.one * (1f + 0.4f * Mathf.Clamp01(1f - t / 0.2f));
                    rt.localRotation = Quaternion.Euler(0f, 0f, 14f * Mathf.Exp(-3f * t) * Mathf.Sin(12f * t));
                }
            }
            for (int i = 0; i < pips.Count; i++)
            {
                int r = results[i];
                Color c = r >= 0 ? Ink(0.35f + 0.65f * r / 3f) : r == -1 ? MISS : PENDING;
                if (r == -2 && i == index && !finished) c = Color.Lerp(PENDING, INK, 0.5f + 0.5f * Mathf.Sin(time * 12f));
                pips[i].color = c;
                if (i < headDots.Count && headDots[i].gameObject.activeSelf != heads[i]) headDots[i].gameObject.SetActive(heads[i]);
            }
            if (scanLines != null) scanLines.sprite = scanFrames[(int)(Time.unscaledTime / 0.15f) % scanFrames.Length];
            int full = Reloading ? Mathf.FloorToInt(Mathf.Clamp01((time - reloadFrom) / fire.reload) * mag) : rounds;
            for (int i = 0; i < magazine.Count; i++)
                magazine[i].color = i < full ? (roundSprite != null ? Color.white : BRASS) : EMPTY;
            if (magCount != null && shownRounds != full)
            {
                shownRounds = full;
                magCount.text = full + "/" + mag;
            }
        }

        // ---- the gun in hand ------------------------------------------------
        // Like the game's Arm (shotgun mode): breathing, heartbeat, a kick up and right with each shot, the game's muzzle
        // flash at the muzzle. Here it also leans toward the aim, and dips while a revolver reloads.

        private sealed class Held
        {
            public string key;          // our picture (Recipes, SceneRecipes), or null for the game's own
            public string game;         // the game's sprite of that kind (the pistol in hand, the shotgun)
            public int w, h;
            public Vector2 rest;        // its top-left corner at rest, in screen pixels (Screen), drawn HELD times larger
            public Vector2 muzzle;      // sprite pixels from its top-left
            public Vector2 eject;       // ejection port, sprite pixels; zero: 0.45 of the way to the muzzle
            public Held fallback;       // when our picture cannot be rebuilt
        }

        // The game's shooting camera (Shooting_camera, ortho 1.35) shows the arm at twice the scale of its store views
        // (960x540 pictures): the hand covers a third of the screen width, its centre at 3/4 across, its bottom cut off.
        private const float HELD = 2f;

        private static readonly Held PISTOL = new Held { game = "one_hand", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(6, 5) };
        // drawn on the game's pictures (Recipes/range_hand_*.txt), same sizes and places
        private static readonly Held REVOLVER = new Held { key = "gsx_range_hand_revolver", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(5, 9), fallback = PISTOL };
        private static readonly Held SMG = new Held { key = "gsx_range_hand_smg", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(14, 12), fallback = PISTOL };
        private static readonly Held RIFLE = new Held { key = "gsx_range_hand_rifle", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(0, 10), fallback = PISTOL };
        private static readonly Held SNIPER = new Held { key = "gsx_range_hand_sniper", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(2, 3), eject = new Vector2(100, 50), fallback = PISTOL };
        private static readonly Held HANDGUN = new Held { key = "gsx_range_hand_pistol", w = 160, h = 112, rest = new Vector2(560, 360), muzzle = new Vector2(1, 11), eject = new Vector2(44, 18), fallback = PISTOL };

        private RectTransform hand, flash;
        private Image flashImage;
        private Vector2 handRest, muzzle, port;   // lane units: rest centre, muzzle and ejection port from the centre
        private float recoilAt = -10f, recoilSize, flashAt = -10f;

        /// <summary>The kind of gun for the picture in hand: revolvers, SMGs, other long guns (rifle, sniper with a scope
        /// on), the rest as a pistol; the 12 gauge keeps the game's one_hand.</summary>
        // Marksman rifles drawn without a scope: the scoped picture all the same.
        private static readonly string[] MARKSMAN = { "gsx_lancet" };

        private static Held Kind(GameItem g)
        {
            if (g.IsTag("GUN_CALIBER_TAG") && g.GetTagReadonly("GUN_CALIBER_TAG").GetInt() == 12) return PISTOL;   // one_hand is the game's sawed-off
            string id = g.identifier;
            if (id == "revolver" || Array.IndexOf(Guns.REVOLVERS, id) >= 0) return REVOLVER;
            if (id == "smg" || id == Guns.COMPACT_SMG || id == ProbablyNuclear.C20R) return SMG;   // C20-R: 96 px wide, an SMG all the same
            if (Array.IndexOf(MARKSMAN, id) >= 0) return SNIPER;
            Sprite s = GunSprite(g);
            if (s != null && s.rect.width >= 96f) return Scoped(g) ? SNIPER : RIFLE;
            return HANDGUN;
        }

        /// <summary>The picture of that kind, else its fallback (the game's), else the pistol in hand.</summary>
        private static Sprite HeldSprite(ref Held k)
        {
            Sprite s = k.key != null ? SceneRecipes.Build(k.key) : GameSprite(k.game, k.w, k.h);
            if (s != null && (int)s.rect.width == k.w && (int)s.rect.height == k.h) return s;
            if (k.fallback != null)
            {
                k = k.fallback;
                return HeldSprite(ref k);
            }
            if (k == PISTOL) return null;
            k = PISTOL;
            return HeldSprite(ref k);
        }

        private void BuildHand()
        {
            try
            {
                Held k = Kind(gun);
                Sprite s = HeldSprite(ref k);
                if (s == null) return;   // no hand: the reticle alone, as before
                Image img = NewImage("GsxRangeHand", lane, Color.white, s);
                hand = img.rectTransform;
                hand.sizeDelta = new Vector2(k.w, k.h) * PIXEL * HELD;
                handRest = Screen(k.rest.x + k.w * HELD / 2f, k.rest.y + k.h * HELD / 2f);
                muzzle = (k.muzzle - new Vector2(k.w / 2f, k.h / 2f)) * PIXEL * HELD;
                muzzle.y = -muzzle.y;
                port = k.eject == Vector2.zero ? muzzle * 0.45f : new Vector2(k.eject.x - k.w / 2f, k.h / 2f - k.eject.y) * PIXEL * HELD;
                Sprite f = GameSprite("muzzleflash2", 173, 156);
                if (f != null)
                {
                    flashImage = NewImage("GsxRangeFlash", hand, Color.white, f);
                    flash = flashImage.rectTransform;
                    flash.sizeDelta = f.rect.size * PIXEL * HELD;
                    flash.anchoredPosition = muzzle;
                    flash.gameObject.SetActive(false);
                }
                MoveHand(ZoneCentre());
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range hand: " + e.Message);
                hand = null;
            }
        }

        private void MoveHand(Vector2 point)
        {
            if (hand == null) return;
            // Arm: breathing 0.02 x 0.04 units at 0.25 Hz, heartbeat 0.005 at 1.1 Hz; 1 unit = 100 picture pixels
            float b = time * 0.25f * Mathf.PI * 2f;
            Vector2 breath = new Vector2(Mathf.Sin(b * 0.7f) * 2f, Mathf.Sin(b) * 4f + Beat(time) * 0.5f) * PIXEL * HELD;
            Vector2 lean = new Vector2(point.x * 0.25f, (point.y - ZoneCentre().y) * 0.2f);
            float dip = Reloading && time >= reloadFrom ? -150f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((time - reloadFrom) / fire.reload)) : 0f;
            hand.anchoredPosition = handRest + lean + breath + RecoilOffset() + new Vector2(0f, dip);
            if (flash == null) return;
            // flash: 0.24 s, grows to half size in the first fifth, fades out (Arm.FlashRoutine); small when suppressed
            float t = time - flashAt;
            if (t < 0f || t >= 0.24f)
            {
                if (flash.gameObject.activeSelf) flash.gameObject.SetActive(false);
                return;
            }
            float rise = 0.24f * 0.2f;
            float u = t < rise ? t / rise : 1f - (t - rise) / (0.24f - rise);
            flash.localScale = Vector3.one * Mathf.Lerp(0.25f, 0.5f, u) * (suppressed ? 0.45f : 1f);
            flashImage.color = new Color(1f, 1f, 1f, u);
            if (!flash.gameObject.activeSelf) flash.gameObject.SetActive(true);
        }

        /// <summary>Arm.RecoilRoutine: up to (25, 15) picture pixels in 0.05 s, back in 0.25 s; scaled by the kick.</summary>
        private Vector2 RecoilOffset()
        {
            float t = time - recoilAt;
            if (t < 0f || t >= 0.3f) return Vector2.zero;
            float u = t < 0.05f ? t / 0.05f : 1f - (t - 0.05f) / 0.25f;
            return new Vector2(25f, 15f) * PIXEL * HELD * recoilSize * u;
        }

        private void Recoil(float size)
        {
            recoilAt = time;
            recoilSize = size;
        }

        private void Flash()
        {
            if (flash != null) flashAt = time;
        }

        private static float Beat(float t)
        {
            float p = t * 1.1f % 1f;
            return Pulse(p, 0f, 0.08f) + 0.5f * Pulse(p, 0.15f, 0.048f);
        }

        private static float Pulse(float phase, float centre, float width)
        {
            float d = phase - centre;
            if (d > 0.5f) d -= 1f;
            if (d < -0.5f) d += 1f;
            return Mathf.Exp(-d * d / (2f * width * width));
        }

        // ---- helpers -------------------------------------------------------

        /// <summary>Lane units (centred, y up) of a scene picture pixel (from its top-left), zoomed on (CX, CY).</summary>
        private static Vector2 Lane(float x, float y) => new Vector2(x - CX, CY - y) * SCALE;

        /// <summary>Lane units of a point on the screen's 960x540 grid (PIXEL units each, not zoomed): the gun in hand.</summary>
        private static Vector2 Screen(float x, float y) => new Vector2(x - SCENE_W / 2f, SCENE_H / 2f - y) * PIXEL;

        private static Vector2 ZoneCentre() => Lane((ZONE_X0 + ZONE_X1) / 2f, (ZONE_Y0 + ZONE_Y1) / 2f);

        private bool Inside(Vector2 p) => Mathf.Abs(p.x) <= VIEW_W / 2f && Mathf.Abs(p.y) <= VIEW_H / 2f && !OnClose(p);

        private static Vector2 Clamp(Vector2 p) =>
            new Vector2(Mathf.Clamp(p.x, -VIEW_W / 2f, VIEW_W / 2f), Mathf.Clamp(p.y, -VIEW_H / 2f, VIEW_H / 2f));

        // ---- sounds -----------------------------------------------------------

        private string shotId;
        private AudioSource lastShot;
        private float lastShotAt = -10f;
        private bool tailDue;

        /// <summary>The class's sound, another mod's own sound kept: the game gives its shotgun the UMP's burst
        /// (AudioHelper.InitUMP), and its select sound.</summary>
        private static string Own(string id, string byClass) => !string.IsNullOrEmpty(id) && id.IndexOf(':') > 0 ? id : byClass;

        private float ShotVolume => suppressed ? 0.25f : 0.7f;

        private void ShotSound()
        {
            bool burst = BURSTS.TryGetValue(shotId, out var b);
            if (!burst && fire.auto) RangeSounds.Release(lastShot, 0.04f);   // a clip we do not know fades under the next
            lastShot = RangeSounds.Play(CrateWheel.Clip(shotId), UnityEngine.Random.Range(0.95f, 1.05f), ShotVolume,
                SINGLES.TryGetValue(shotId, out float from) ? from : 0f, burst ? b.shot : -1f);
            lastShotAt = time;
            tailDue = burst || fire.auto;
        }

        /// <summary>Once the firing stops: a burst clip's echo, or the last shot of an unknown clip fades out.</summary>
        private void UpdateTail()
        {
            if (!tailDue || time < lastShotAt + fire.delay + 0.03f) return;
            tailDue = false;
            if (BURSTS.TryGetValue(shotId, out var b)) RangeSounds.Play(CrateWheel.Clip(shotId), 1f, ShotVolume * 0.9f, b.tail, -1f);
            else RangeSounds.Release(lastShot, 0.2f);
        }

        private void SetStatus(string text, Color color)
        {
            status.SetText(text);
            if (status.text != null) status.text.color = color;
        }

        // ---- the game's window unseen, a cross to close; short notices in the game's floating-text style ----

        private const float CLOSE_SIZE = 44f, HINT_LEAD = 3.2f;
        private const int HINT_RUNS = 3;                      // the hint shows on the first runs only
        private const string KEY_HINT = "range_hint_runs";
        private static readonly Vector2 JAM_AT = new Vector2(-100f, -290f);   // over the floor, between bench and hand
        private static readonly Vector2 CLOSE_AT = new Vector2(VIEW_W / 2f - 40f, VIEW_H / 2f - 40f);
        private bool crossShown;
        private RectTransform noticeRoot;
        private TextMeshProUGUI[] notice;
        private float noticeUntil = -1f, noticeAlpha;
        private Color noticeColor = Color.white;

        private void BuildHeader()
        {
            if (font == null) return;   // no font: the window stays as it is
            try
            {
                transform.localScale = Vector3.zero;   // unseen, still closes it and takes Escape
                Image close = NewImage("GsxRangeClose", lane, new Color(0.18f, 0.17f, 0.23f, 0.88f), null);
                close.rectTransform.sizeDelta = new Vector2(CLOSE_SIZE, CLOSE_SIZE);
                close.rectTransform.anchoredPosition = CLOSE_AT;
                Text(close.rectTransform, "×", 40f, new Vector2(0f, 3f)).color = Hex(GRADE_COLOR[0]);
                crossShown = true;
                noticeRoot = NewImage("GsxRangeNotice", lane, Color.clear, null).rectTransform;
                noticeRoot.sizeDelta = Vector2.zero;
                notice = new[] { Text(noticeRoot, "", 34f, new Vector2(3f, -3f)), Text(noticeRoot, "", 34f, Vector2.zero) };
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range header: " + e.Message);
                transform.localScale = Vector3.one;
                crossShown = false;
                notice = null;
            }
        }

        /// <summary>One line or two, shadowed like the points, until `until` (game seconds), then it fades.</summary>
        private void Notice(string text, Color color, Vector2 at, float until, float width = 0f)
        {
            if (notice == null) return;
            noticeRoot.anchoredPosition = at;
            foreach (TextMeshProUGUI t in notice)
            {
                t.text = text;
                t.enableWordWrapping = width > 0f;
                if (width > 0f) t.rectTransform.sizeDelta = new Vector2(width, 200f);
            }
            noticeColor = color;
            noticeUntil = until;
        }

        private void UpdateNotice(float dt)
        {
            if (notice == null) return;
            float want = time < noticeUntil ? 1f : 0f;
            noticeAlpha = Mathf.MoveTowards(noticeAlpha, want, dt * 5f);
            Color shade = new Color(0.08f, 0.07f, 0.1f, 0.85f * noticeAlpha), c = noticeColor;
            c.a *= noticeAlpha;
            notice[0].color = shade;
            notice[1].color = c;
        }

        private bool OnClose(Vector2 p) => crossShown
            && Mathf.Abs(p.x - CLOSE_AT.x) <= CLOSE_SIZE / 2f && Mathf.Abs(p.y - CLOSE_AT.y) <= CLOSE_SIZE / 2f;

        // Our sounds (Sounds/range_*.ogg), before the game's of the same id.
        private const string HIT = "range_hit", MEDAL = "range_medal", RAIL_IN = "range_rail_in", RAIL_BUMP = "range_rail_bump", RAIL_LOOP = "range_rail_loop";

        private static AudioClip ModClip(string id)
        {
            LoadedMod mod = Gsx.Mod;
            return mod != null && mod.Sounds.TryGetValue(id, out AudioClip c) ? c : null;
        }

        private static void Play(string id, float pitch, float volume, float delay = 0f) =>
            CrateSounds.Play(ModClip(id) ?? CrateWheel.Clip(id), pitch, volume, delay);

        private AudioSource rail;

        /// <summary>The carrier's rolling, looped while a target slides.</summary>
        private void Rail(bool on)
        {
            if (rail == null)
            {
                if (!on) return;
                AudioClip clip = ModClip(RAIL_LOOP);
                if (clip == null) return;
                rail = gameObject.AddComponent<AudioSource>();
                AudioSource template = AudioManager.Exists ? AudioManager.Instance.audioSource2 : null;
                if (template != null) rail.outputAudioMixerGroup = template.outputAudioMixerGroup;
                rail.clip = clip;
                rail.loop = true;
                rail.playOnAwake = false;
                rail.spatialBlend = 0f;
                rail.volume = (template != null ? template.volume : 1f) * 0.35f;
            }
            if (on == rail.isPlaying) return;
            if (on)
            {
                rail.pitch = 0.9f + Mathf.Abs(slide) / 300f;   // faster carriers roll higher
                rail.Play();
            }
            else rail.Stop();
        }

        private static Sprite ModSprite(string key)
        {
            LoadedMod mod = Gsx.Mod;
            return mod != null && mod.Sprites.TryGetValue(key, out Sprite s) ? s : null;
        }

        /// <summary>The gun's own picture, from its atlas or from the mod that adds it.</summary>
        private static Sprite GunSprite(GameItem g)
        {
            if (g == null || string.IsNullOrEmpty(g.spritePath)) return null;
            if (!g.useSpriteFromMod) return RenderHandler.LoadFromAtlas(g.spriteAtlasPath, g.spritePath);
            LoadedMod m = ModLoader.Mods.Find(x => x.Manifest.ID.Equals(g.spriteAtlasPath));
            return m != null && m.Sprites.TryGetValue(g.spritePath, out Sprite s) ? s : null;
        }

        /// <summary>Without the range picture: the store's concrete wall (the game's wall2), dimmed.</summary>
        private static Sprite Backdrop()
        {
            Sprite s = GameSprite("wall2", 960, 540);
            if (s == null) Gsx.Log.Warning("Range: no picture, no wall");
            return s;
        }

        /// <summary>Adds `count` different scoring indexes from `from` on.</summary>
        private static void Pick(HashSet<int> into, int count, int from)
        {
            var pool = new List<int>();
            for (int i = from; i < TARGETS; i++) pool.Add(i);
            for (int i = 0; i < count && i < pool.Count; i++)
            {
                int pick = UnityEngine.Random.Range(i, pool.Count);
                into.Add(pool[pick]);
                pool[pick] = pool[i];
            }
        }

        /// <summary>Our PNG from Recipes/, made a mod sprite once (kept in the mod's sprite table, like the armory's).
        /// Kept readable: the poster's silhouette is read from it.</summary>
        private static Sprite RecipeSprite(string key, string file)
        {
            try
            {
                LoadedMod mod = Gsx.Mod;
                byte[] png = mod != null ? ModHelper.ReadModFileBytes(Gsx.MOD_ID, file) : null;
                if (png == null) return null;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = key };
                if (!ImageConversion.LoadImage(tex, png))
                {
                    Destroy(tex);
                    return null;
                }
                Sprite s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                s.name = key;
                mod.Sprites[key] = s;
                return s;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range sprite " + file + ": " + e.Message);
                return null;
            }
        }

        /// <summary>A part of a game sprite (pixels from its top-left), on the same texture; null if it cannot be cut
        /// (packed tight or turned in an atlas).</summary>
        private static Sprite Cut(Sprite s, int x, int y, int w, int h)
        {
            if (s == null) return null;
            try
            {
                if (s.packed && s.packingRotation != SpritePackingRotation.None) return null;
                Rect r = s.textureRect;
                Vector2 o = s.textureRectOffset;
                float tx = r.x + x - o.x, ty = r.y + s.rect.height - y - h - o.y;
                if (tx < r.x || ty < r.y || tx + w > r.xMax || ty + h > r.yMax) return null;
                Sprite cut = Sprite.Create(s.texture, new Rect(tx, ty, w, h), new Vector2(0.5f, 0.5f), s.pixelsPerUnit);
                cut.name = s.name + "_screen";
                return cut;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range screen: " + e.Message);
                return null;
            }
        }

        /// <summary>A game sprite by name and size, never another mod's (used as it is, nothing copied).</summary>
        private static Sprite GameSprite(string name, int w, int h) => PixelUtil.FindLoaded(name, w, h, s => !Gsx.IsModSprite(s));

        /// <summary>Our art at SCALE units a pixel; a stand-in at the whole factor nearest the wanted width.</summary>
        private static Vector2 Size(Sprite s, float want)
        {
            if (!Gsx.IsModSprite(s)) return s.rect.size * Mathf.Max(1f, Mathf.Round(want / s.rect.width));
            return s.rect.size * SCALE;
        }

        private static Image NewImage(string name, Transform parent, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            if (sprite != null) rt.sizeDelta = sprite.rect.size * PIXEL;
            return img;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }
    }

    /// <summary>A black cover fading out over the room after the range closes.</summary>
    internal sealed class RangeFade : MonoBehaviour
    {
        private Image image;
        private float start, seconds;

        public static void Over(Transform canvas, float seconds)
        {
            try
            {
                if (canvas == null || !canvas.gameObject.activeInHierarchy) return;
                var go = new GameObject("GsxRangeFadeOut", typeof(RectTransform));
                go.transform.SetParent(canvas, false);
                go.transform.SetAsLastSibling();
                RectTransform rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(10000f, 10000f);
                RangeFade f = go.AddComponent<RangeFade>();
                f.image = go.AddComponent<Image>();
                f.image.color = Color.black;
                f.image.raycastTarget = false;
                f.start = Time.unscaledTime;
                f.seconds = seconds;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range fade: " + e.Message);
            }
        }

        private void Update()
        {
            float a = 1f - Mathf.Clamp01((Time.unscaledTime - start) / seconds);
            image.color = new Color(0f, 0f, 0f, a);
            if (a <= 0f) Destroy(gameObject);
        }
    }

    /// <summary>The range's own background (Sounds/range_ambience.ogg) in the game's ambience player while the lane
    /// is open, the neon's buzz muted; the location's comes back after, where it was.</summary>
    internal static class RangeAmbience
    {
        private static AudioClip was;
        private static float wasAt;
        private static bool wasPlaying, wasLoop, on;

        private static AudioSource Source => StoreSoundPlayer.Instance != null ? StoreSoundPlayer.Instance.ambianceAudioSource : null;

        public static void Enter()
        {
            try
            {
                AudioSource src = Source;
                LoadedMod mod = Gsx.Mod;
                if (on || src == null || mod == null || !mod.Sounds.TryGetValue("range_ambience", out AudioClip clip) || clip == null) return;
                was = src.clip;
                wasAt = src.time;
                wasPlaying = src.isPlaying;
                wasLoop = src.loop;
                on = true;
                src.clip = clip;
                src.loop = true;
                src.Play();
                src.time = UnityEngine.Random.Range(0f, clip.length * 0.9f);   // a different stretch each time
                ArmoryNeon.Quiet(true);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range ambience: " + e.Message);
            }
        }

        public static void Leave()
        {
            if (!on) return;
            on = false;
            try
            {
                ArmoryNeon.Quiet(false);
                AudioSource src = Source;
                if (src == null) return;
                src.clip = was;
                src.loop = wasLoop;
                if (was == null || !wasPlaying)
                {
                    src.Stop();
                    return;
                }
                src.Play();
                src.time = Mathf.Min(wasAt, was.length - 0.05f);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range ambience: " + e.Message);
            }
            finally
            {
                was = null;
            }
        }
    }

    /// <summary>The lane's shots, each on its own source with a gain set per sample: a burst clip is cut after its first
    /// shot and a sound fades out, without a click. On its own object: the last echo rings on after the window closes.</summary>
    internal sealed class RangeSounds : MonoBehaviour
    {
        // Each shot rings in a concrete hall: a reverb after the voice, which keeps playing silence for its tail.
        private const int MAX_VOICES = 24;
        private const float TAIL = 2f;
        private static RangeSounds instance;
        private readonly List<Voice> voices = new List<Voice>();
        private int next;

        /// <summary>From `from` clip seconds; cut > 0 fades out just before that clip second.</summary>
        public static AudioSource Play(AudioClip clip, float pitch, float volume, float from, float cut)
        {
            if (clip == null || from >= clip.length) return null;
            if (instance == null) instance = new GameObject("GsxRangeSounds").AddComponent<RangeSounds>();
            return instance.Start(clip, pitch, volume, from, cut);
        }

        /// <summary>Fades a sound out over `seconds`.</summary>
        public static void Release(AudioSource src, float seconds)
        {
            Voice v = src != null && src.isPlaying ? src.GetComponent<Voice>() : null;
            v?.Release(seconds);
        }

        private AudioSource Start(AudioClip clip, float pitch, float volume, float from, float cut)
        {
            Voice v = voices.Find(x => x != null && !x.src.isPlaying);
            if (v == null && voices.Count < MAX_VOICES)
            {
                var go = new GameObject("GsxRangeVoice");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.loop = true;
                v = go.AddComponent<Voice>();
                v.src = src;
                go.AddComponent<AudioReverbFilter>().reverbPreset = AudioReverbPreset.Hallway;
                voices.Add(v);
            }
            if (v == null) v = voices[next++ % voices.Count];   // all busy: taken in turn
            AudioSource template = AudioManager.Exists ? AudioManager.Instance.audioSource2 : null;
            v.src.Stop();
            v.src.outputAudioMixerGroup = template != null ? template.outputAudioMixerGroup : null;
            v.src.clip = clip;
            v.src.pitch = pitch;
            v.src.volume = (template != null ? template.volume : 1f) * volume;
            v.Begin(from, pitch, cut, clip.length);
            v.src.time = from;
            v.src.Play();
            return v.src;
        }

        private void Update()
        {
            foreach (Voice v in voices)
            {
                if (v == null || !v.Done || !v.src.isPlaying) continue;
                if (v.stopAt <= 0f) v.stopAt = Time.unscaledTime + TAIL;
                else if (Time.unscaledTime >= v.stopAt) v.src.Stop();
            }
        }

        private sealed class Voice : MonoBehaviour
        {
            private const double CUT_FADE = 0.012;   // clip seconds of fade before a cut
            public AudioSource src;
            public float stopAt;
            private double pos, step, cut = -1.0, end;
            private float gain = 1f, fall;
            private volatile bool done;

            public bool Done => done;

            public void Begin(float from, float pitch, float cutAt, float length)
            {
                pos = from;
                end = length;
                stopAt = 0f;
                step = pitch / (double)Mathf.Max(1, AudioSettings.outputSampleRate);
                cut = cutAt;
                gain = 1f;
                fall = 0f;
                done = false;
            }

            public void Release(float seconds) =>
                fall = Mathf.Max(fall, 1f / Mathf.Max(1f, seconds * AudioSettings.outputSampleRate));

            private void OnAudioFilterRead(float[] data, int channels)
            {
                if (done)
                {
                    Array.Clear(data, 0, data.Length);
                    return;
                }
                for (int i = 0; i < data.Length; i += channels)
                {
                    float g = pos >= end ? 0f : gain;   // past the end the looping clip starts again: silence
                    if (cut > 0.0)
                    {
                        double left = cut - pos;
                        if (left < CUT_FADE) g *= left <= 0.0 ? 0f : (float)(left / CUT_FADE);
                    }
                    for (int c = 0; c < channels; c++) data[i + c] *= g;
                    pos += step;
                    if (fall > 0f) gain = Math.Max(0f, gain - fall);
                }
                if ((cut > 0.0 && pos >= cut) || pos >= end || gain <= 0f) done = true;
            }
        }
    }
}
