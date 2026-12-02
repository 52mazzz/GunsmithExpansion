using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's poster: her ad in place of the "Eat more Nutrifruit" poster on the store wall (StorePoster). It keeps the
    /// poster's job (covers the hidden stash, flips up on a click) and never goes over another mod's poster. The game's
    /// sprites are kept and put back when the Nutrifruit poster returns. Recipes/vex_poster.png is a 960x540 layer like
    /// the game's (same pivot and pixels per unit), so it lands where the old one was.
    /// Vex sells it as an item (a document); double-clicked in the store it goes up and the Nutrifruit poster comes
    /// down as an item, which goes back up the same way.
    /// </summary>
    internal static class VexPoster
    {
        private const string FILE = "Recipes/vex_poster.png";

        /// <summary>The game's own poster sprites (sharedassets1: poster, poster_no_shadow, poster_down).</summary>
        private static readonly string[] GameSprites = { "poster", "poster_no_shadow", "poster_down" };

        private static Sprite vexSprite, vexPulled;
        private static bool failed, pulledFailed, loggedForeign;
        private static StorePoster known;
        private static Sprite gameNormale, gameNoShadow, gamePulled;

        public const string ITEM_VEX = "gsx_poster_vex";
        public const string ITEM_GAME = "gsx_poster_nutrifruit";
        public const int PRICE = 35;            // Vex's price: value 25 x 1.4, like her attachments
        private const int VALUE = 25;
        private const string KEY_UP = "vex_poster_up";            // her poster is on the wall
        private const string KEY_CHECKED = "vex_poster_checked";  // a 1.1.x save is looked at once (OnGameLoaded)

        /// <summary>FNV hash of the game's poster: tells which reading of its texture is right.</summary>
        private const uint GAME_HASH = 0xc6849cb6;
        private const uint PULLED_HASH = 0x458e2e99;

        /// <summary>Vex's poster colors, dark to light: the flipped-up poster's visible front is recolored with them.</summary>
        private static readonly Color32[] PulledRamp =
        {
            new Color32(86, 40, 58, 255), new Color32(113, 34, 47, 255), new Color32(129, 41, 53, 255),
            new Color32(156, 55, 56, 255), new Color32(204, 119, 85, 255),
        };

        private static bool WallIsVex => ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_UP, false);

        public static void Register()
        {
            ModHook.OnModItemDirectoryInit += RegisterItems;
            ModHook.OnGameLoadedLate += OnGameLoaded;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnWakingUpLate += KeepGamePoster;
        }

        public static void Unregister()
        {
            ModHook.OnModItemDirectoryInit -= RegisterItems;
            ModHook.OnGameLoadedLate -= OnGameLoaded;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnWakingUpLate -= KeepGamePoster;
        }

        private static void OnNewGame(string _)
        {
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_CHECKED, true);
            Refresh();
        }

        /// <summary>Every load (LoadStorePoster has just shown the game's poster; a load rebuilds the scene): ours if it is
        /// up. A 1.1.x save where Vex's poster went up on its own: it comes down and she leaves one with you.</summary>
        private static void OnGameLoaded()
        {
            try
            {
                if (!ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_CHECKED, false))
                {
                    ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_CHECKED, true);
                    if (VexIntro.Introduced && !Owns(ITEM_VEX))
                    {
                        Gsx.Give(Gsx.Make(ITEM_VEX));
                        Gsx.Log.Log("Save from 1.1.x: Vex's poster now comes down as an item (given).");
                    }
                }
            }
            catch (System.Exception e)
            {
                Gsx.Log.Warning("Poster check on load failed: " + e.Message);
            }
            KeepGamePoster();
            Refresh();
        }

        /// <summary>A poster made before the game's poster loaded got the deed's sprite, which the save keeps
        /// (SaveManager.DecodeSaveItem); on load and every morning each poster gets the sprite that exists now.</summary>
        private static void FixSprites()
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            if (store == null) return;
            foreach (GameItem item in store.GetAllOwnedItems())
            {
                if (item == null || (item.identifier != ITEM_VEX && item.identifier != ITEM_GAME)) continue;
                bool mod = EnsureItemSprite(item.identifier);
                if (mod && item.useSpriteFromMod && item.spriteAtlasPath == Gsx.MOD_ID && item.spritePath == item.identifier) continue;
                if (!mod && !item.useSpriteFromMod && item.spritePath == "deed") continue;
                item.useSpriteFromMod = mod;
                if (mod) item.SetSprite(Gsx.MOD_ID, item.identifier);
                else item.SetSprite("Items/items_misc", "deed");
            }
        }

        /// <summary>On load and every morning: the posters' icons. The Nutrifruit poster is not given back when thrown
        /// away: the player may keep, sell or bin it, and Vex's poster stays up.</summary>
        private static void KeepGamePoster()
        {
            try
            {
                FixSprites();
            }
            catch (System.Exception e)
            {
                Gsx.Log.Warning("Poster icon check failed: " + e.Message);
            }
        }

        private static bool Owns(string id)
        {
            EmporiumEntry store = EmporiumEntry.Instance;
            return store != null && store.GetAllOwnedItems().Any(i => i != null && i.identifier == id);
        }

        /// <summary>Vex hangs her poster until the player has one (up on the wall or owned).</summary>
        internal static bool ForSale() => !WallIsVex && !Owns(ITEM_VEX);

        // ---- items ------------------------------------------------------------------------

        private static void RegisterItems(ModItemDirectory dir)
        {
            dir.Add(ITEM_VEX, () => Item(ITEM_VEX));
            dir.Add(ITEM_GAME, () => Item(ITEM_GAME));
        }

        /// <summary>A sheet of paper like the game's documents (newspaper, deed): kept in the dossier, never stolen.</summary>
        private static GameItem Item(string id)
        {
            GameItem item = ItemDirectory.CreateEmptyItem(id);
            if (EnsureItemSprite(id)) item.SetSpriteAndShapeFromMod(Gsx.MOD_ID, id);
            else item.SetSpriteAndShape("Items/items_misc", "deed");   // game's poster not loaded yet (never in the store)
            item.name = Gsx.L(id + "_name");
            item.shortDescription = Gsx.L(id + "_desc");
            item.flavorText = Gsx.L(id + "_flavor");
            item.EnableTag("DOCUMENT");        // MiscItemDirectory.Dossier takes DOCUMENT
            item.SetGameItemType("DOCUMENT");  // no client buys it (PlayerStore.IsEligibleForRepo: not seized either)
            item.EnableTag("IMPORTANT_TAG");   // never stolen (PlayerStore.GetRandomItem)
            item.unitValue = id == ITEM_VEX ? VALUE : 0L;
            AudioHelper.InitPaperSheet(item);
            item.mayActivateSlotItemFunc = (GameItem i, GameInventory _, SlotMarker _) => GeneralHelper.IsItemOwned(i) && !ModHelper.IsOutsideStore();
            item.canActivateSlotItemFunc = (GameItem i, GameInventory _, SlotMarker _) => CanSwap(i);
            item.onActivateSlotItemFunc = (GameItem i, GameInventory _, SlotMarker _) => Swap(i);
            return item;
        }

        /// <summary>Owned, in the store, and this poster is not the one on the wall already.</summary>
        private static bool CanSwap(GameItem item)
        {
            if (item == null || !GeneralHelper.IsItemOwned(item) || ModHelper.IsOutsideStore()) return false;
            StorePoster poster = StorePoster.Instance;
            if (poster == null) return false;
            Remember(poster);
            bool toVex = item.identifier == ITEM_VEX;
            if (toVex == WallIsVex) return false;
            return !toVex || (!Foreign(poster) && Build(gameNormale) != null);
        }

        /// <summary>The double-clicked poster goes up; the one on the wall takes its place in the same grid.</summary>
        private static void Swap(GameItem item)
        {
            if (!CanSwap(item)) return;
            bool toVex = item.identifier == ITEM_VEX;
            GameItem other = Gsx.Make(toVex ? ITEM_GAME : ITEM_VEX);
            if (other == null)
            {
                Gsx.Log.Error("Poster item could not be made: no swap.");
                return;
            }
            GameInventory inv = item.parentInventory;
            GridShape shape = item.modifiedShape?.Clone();
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_UP, toVex);
            item.Destroy();
            Refresh();
            if (inv == null || shape == null || !PlaceAt(other, inv, shape)) Gsx.Give(other);
            if (PaperUIManager.Instance != null) PaperUIManager.Instance.audioSourcePickup.Play();
            Gsx.Log.Log(toVex ? "Vex's poster put up." : "Nutrifruit poster put back up.");
        }

        /// <summary>Like GraphUtils.PlaceAtShape (private): the same cells, rotation and flip.</summary>
        private static bool PlaceAt(GameItem item, GameInventory inv, GridShape shape)
        {
            int n = item.unitCount;
            var marker = new SlotMarker { item = item, inventory = inv, itemGridShape = shape, numTransfer = n };
            return marker.TryAcceptOnce() >= n;
        }

        // ---- item sprites, made in game from the wall posters ----

        private const int ITEM = 48, ITEM_ROWS = 16, ITEM_W = 46, ITEM_H = 14, PALETTE = 24;   // 3 x 1 cells
        private static readonly Color32 Outline = new Color32(0x29, 0x22, 0x34, 255);
        private static bool warnedSprite;

        /// <summary>The game's poster is not shipped (code of conduct): it is read from the player's copy once the store
        /// scene is loaded, like the recipes (SpriteRecipes).</summary>
        private static bool EnsureItemSprite(string id)
        {
            LoadedMod mod = Gsx.Mod;
            if (mod == null) return false;
            if (mod.Sprites.ContainsKey(id)) return true;
            try
            {
                Color32[] layer = null;
                int w = 0, h = 0;
                if (id == ITEM_VEX)
                {
                    byte[] png = ModHelper.ReadModFileBytes(Gsx.MOD_ID, FILE);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (png != null && ImageConversion.LoadImage(tex, png))
                    {
                        w = tex.width; h = tex.height;
                        layer = PixelUtil.TopFirst(tex.GetPixels32(), w, 0, 0, w, h);
                    }
                    Object.Destroy(tex);
                }
                else
                {
                    Sprite game = GamePoster();
                    if (game != null)
                    {
                        w = (int)game.rect.width; h = (int)game.rect.height;
                        layer = PixelUtil.ReadMatching(game, w, h, GAME_HASH, out bool exact);
                        if (!exact) Gsx.Log.Warning("The game's poster has changed: the Nutrifruit poster item is made from it as it is.");
                    }
                }
                Color32[] px = layer != null ? Shrink(layer, w, h) : null;
                if (px == null)
                {
                    if (!warnedSprite) Gsx.Log.Warning("Poster item sprite " + id + " not made yet (poster not loaded).");
                    warnedSprite = true;
                    return false;
                }
                mod.Sprites[id] = PixelUtil.MakeSprite(id, px, ITEM, ITEM_ROWS);
                return true;
            }
            catch (System.Exception e)
            {
                Gsx.Log.Warning("Poster item sprite " + id + " failed: " + e.Message);
                return false;
            }
        }

        private static Sprite GamePoster()
        {
            if (IsGame(gameNormale)) return gameNormale;
            StorePoster poster = StorePoster.Instance;
            if (poster != null && IsGame(poster.normale)) return poster.normale;
            return PixelUtil.FindLoaded("poster", 960, 540, s => !Gsx.IsModSprite(s));
        }

        /// <summary>The poster folded in three, middle panel up (its emblem): the poster's box shrunk to ITEM_W wide (area
        /// average, snapped to the poster's PALETTE commonest colors), its middle ITEM_H rows in ITEM_W+2 x ITEM_H+2
        /// (3 cells) with an outline, the fold's edge shaded.</summary>
        internal static Color32[] Shrink(Color32[] src, int sw, int sh)
        {
            int bx0 = sw, by0 = sh, bx1 = -1, by1 = -1;
            var counts = new Dictionary<uint, int>();
            for (int y = 0; y < sh; y++)
            {
                for (int x = 0; x < sw; x++)
                {
                    Color32 c = src[y * sw + x];
                    if (c.a == 0) continue;
                    if (x < bx0) bx0 = x;
                    if (x > bx1) bx1 = x;
                    if (y < by0) by0 = y;
                    if (y > by1) by1 = y;
                    if (c.a == 255)
                    {
                        uint k = PixelUtil.Pack(c);
                        counts.TryGetValue(k, out int n);
                        counts[k] = n + 1;
                    }
                }
            }
            if (bx1 < 0 || counts.Count == 0) return null;
            int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
            Color32[] pal = counts.OrderByDescending(kv => kv.Value).Take(PALETTE).Select(kv => PixelUtil.Unpack(kv.Key)).ToArray();
            var outPx = new Color32[ITEM * ITEM_ROWS];
            int scaledH = (int)System.Math.Round((double)ITEM_W * bh / bw), start = System.Math.Max(0, (scaledH - ITEM_H) / 2);
            for (int y = 0; y < ITEM_H; y++)
            {
                double fy0 = (start + y) * (double)bh / scaledH, fy1 = (start + y + 1) * (double)bh / scaledH;
                for (int x = 0; x < ITEM_W; x++)
                {
                    double fx0 = x * (double)bw / ITEM_W, fx1 = (x + 1) * (double)bw / ITEM_W;
                    double r = 0, g = 0, b = 0, a = 0;
                    for (int j = (int)fy0; j < System.Math.Min(bh, (int)System.Math.Ceiling(fy1)); j++)
                    {
                        double wy = System.Math.Min(fy1, j + 1) - System.Math.Max(fy0, j);
                        for (int i = (int)fx0; i < System.Math.Min(bw, (int)System.Math.Ceiling(fx1)); i++)
                        {
                            double wx = System.Math.Min(fx1, i + 1) - System.Math.Max(fx0, i);
                            Color32 c = src[(by0 + j) * sw + bx0 + i];
                            double k = c.a / 255.0 * wx * wy;
                            r += c.r * k; g += c.g * k; b += c.b * k; a += k;
                        }
                    }
                    if (a < 0.5 * (fx1 - fx0) * (fy1 - fy0)) continue;
                    r /= a; g /= a; b /= a;
                    Color32 best = pal[0];
                    double bestD = double.MaxValue;
                    foreach (Color32 q in pal)
                    {
                        double d = (q.r - r) * (q.r - r) + (q.g - g) * (q.g - g) + (q.b - b) * (q.b - b);
                        if (d < bestD) { bestD = d; best = q; }
                    }
                    if (y == ITEM_H - 1) best = new Color32((byte)(best.r * 0.72), (byte)(best.g * 0.72), (byte)(best.b * 0.72), 255);
                    outPx[(1 + y) * ITEM + 1 + x] = best;
                }
            }
            var filled = (Color32[])outPx.Clone();
            for (int y = 0; y < ITEM_ROWS; y++)
            {
                for (int x = 0; x < ITEM; x++)
                {
                    if (filled[y * ITEM + x].a != 0) continue;
                    if ((x > 0 && filled[y * ITEM + x - 1].a == 255) || (x < ITEM - 1 && filled[y * ITEM + x + 1].a == 255)
                        || (y > 0 && filled[(y - 1) * ITEM + x].a == 255) || (y < ITEM_ROWS - 1 && filled[(y + 1) * ITEM + x].a == 255))
                    {
                        outPx[y * ITEM + x] = Outline;
                    }
                }
            }
            return outPx;
        }

        // By name, but not a mod's sprite of the same name (a mod's Paper/poster.png is named "poster" too).
        private static bool IsGame(Sprite s) => s != null && System.Array.IndexOf(GameSprites, s.name) >= 0 && !Gsx.IsModSprite(s);

        private static bool IsVex(Sprite s) => s != null && (s == vexSprite || s == vexPulled);

        /// <summary>Another mod (a shop decoration mod that repaints the walls) has put its own sprite on the poster: theirs stays.</summary>
        private static bool Foreign(StorePoster poster)
        {
            Sprite shown = poster.spriteRenderer != null ? poster.spriteRenderer.sprite : null;
            Sprite field = IsVex(poster.normale) ? gameNormale : poster.normale;
            bool foreign = (shown != null && !IsGame(shown) && !IsVex(shown)) || (field != null && !IsGame(field));
            if (foreign && !loggedForeign)
            {
                loggedForeign = true;
                Gsx.Log.Log("The store poster belongs to another mod (" + (shown != null ? shown.name : "-") + " / "
                    + (field != null ? field.name : "-") + "): Vex's poster stays off.");
            }
            return foreign;
        }

        /// <summary>A new store scene: remember its own sprites.</summary>
        private static void Remember(StorePoster poster)
        {
            if (poster == known) return;
            known = poster;
            gameNormale = poster.normale;
            gameNoShadow = poster.normaleNoShadow;
            gamePulled = poster.pulled;
        }

        /// <summary>Shows the right poster for this run. Safe to call any time.</summary>
        public static void Refresh()
        {
            try
            {
                RefreshPoster();
            }
            catch (System.Exception e)
            {
                Gsx.Log.Error("Vex poster (refresh): " + e);
            }
        }

        private static void RefreshPoster()
        {
            StorePoster poster = StorePoster.Instance;
            if (poster == null) return;
            Remember(poster);
            bool on = WallIsVex && !Foreign(poster);
            Sprite vex = on ? Build(gameNormale) : null;
            Sprite shown = poster.spriteRenderer != null ? poster.spriteRenderer.sprite : null;
            if (vex != null)
            {
                poster.normale = vex;
                poster.normaleNoShadow = vex;
                // Flipped up, the poster's curl and corner show its front: Vex's colors, not Nutrifruit's.
                if (IsGame(poster.pulled) || IsVex(poster.pulled))
                {
                    Sprite pulled = BuildPulled(gamePulled);
                    if (pulled != null) poster.pulled = pulled;
                }
            }
            else
            {
                if (IsVex(poster.normale) || IsVex(poster.normaleNoShadow))   // ours goes, the earlier ones come back
                {
                    poster.normale = gameNormale;
                    poster.normaleNoShadow = gameNoShadow;
                }
                if (IsVex(poster.pulled)) poster.pulled = gamePulled;
            }
            // What StorePoster.PullDown / PullUp show, only over the game's poster or ours, never another mod's.
            if (poster.spriteRenderer != null && (shown == null || IsGame(shown) || IsVex(shown)))
            {
                poster.spriteRenderer.sprite = poster.isPulled ? poster.pulled
                    : NetworkUpgrade.IsMarketplaceRequestsUnlocked() ? poster.normale : poster.normaleNoShadow;
            }
        }

        /// <summary>The game's flipped-up poster (read from the player's copy, not shipped) with its warm pixels, the
        /// poster's front seen in the curl and the bottom corner, mapped by brightness onto Vex's colors.</summary>
        private static Sprite BuildPulled(Sprite like)
        {
            if (vexPulled != null) return vexPulled;
            if (pulledFailed || like == null || !IsGame(like)) return null;
            try
            {
                int w = (int)like.rect.width, h = (int)like.rect.height;
                Color32[] px = PixelUtil.ReadMatching(like, w, h, PULLED_HASH, out bool exact);
                if (px == null) { pulledFailed = true; return null; }
                if (!exact) Gsx.Log.Warning("The game's flipped-up poster has changed: Vex's colors are put on it as it is.");
                bool Warm(Color32 c) => c.a > 3 && c.r >= 80 && c.r - c.g >= 15;
                float Light(Color32 c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (Color32 c in px)
                {
                    if (!Warm(c)) continue;
                    lo = Mathf.Min(lo, Light(c));
                    hi = Mathf.Max(hi, Light(c));
                }
                var bottomFirst = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        Color32 c = px[y * w + x];
                        if (Warm(c))
                        {
                            int i = hi > lo ? Mathf.RoundToInt((Light(c) - lo) / (hi - lo) * (PulledRamp.Length - 1)) : PulledRamp.Length - 2;
                            Color32 to = PulledRamp[i];
                            c = new Color32(to.r, to.g, to.b, c.a);
                        }
                        bottomFirst[(h - 1 - y) * w + x] = c;
                    }
                }
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "gsx_vex_poster_pulled",
                };
                tex.SetPixels32(bottomFirst);
                tex.Apply(false, true);
                var pivot = new Vector2(like.pivot.x / like.rect.width, like.pivot.y / like.rect.height);
                vexPulled = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, like.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                vexPulled.name = "gsx_vex_poster_pulled";
                return vexPulled;
            }
            catch (System.Exception e)
            {
                pulledFailed = true;
                Gsx.Log.Warning("Vex's flipped-up poster failed: " + e.Message);
                return null;
            }
        }

        private static Sprite Build(Sprite like)
        {
            if (vexSprite != null) return vexSprite;
            if (failed || like == null) return null;
            byte[] png = ModHelper.ReadModFileBytes(Gsx.MOD_ID, FILE);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (png == null || !ImageConversion.LoadImage(tex, png)
                || tex.width != (int)like.rect.width || tex.height != (int)like.rect.height)
            {
                failed = true;
                Gsx.Log.Warning(FILE + " is missing or not the size of the game's poster ("
                    + like.rect.width + "x" + like.rect.height + "): the Nutrifruit poster stays.");
                Object.Destroy(tex);
                return null;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "gsx_vex_poster";
            var pivot = new Vector2(like.pivot.x / like.rect.width, like.pivot.y / like.rect.height);
            vexSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, like.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            vexSprite.name = "gsx_vex_poster";
            return vexSprite;
        }
    }

}
