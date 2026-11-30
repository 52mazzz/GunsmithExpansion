using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static GunsmithExpansion.PixelUtil;

namespace GunsmithExpansion
{
    /// <summary>
    /// Rebuilds Vex's Armory background and portrait in game from the game's own art (drjackson2, femaleLower_4, femaleEng_0).
    /// The modding code of conduct forbids shipping game assets, so the mod ships only Recipes/armory.txt (vanilla sprite names,
    /// sizes and pixel hashes, Vex's color tables, and per pixel which portrait and table it comes from) and
    /// Recipes/armory_scene.png (our own pixels). Sprites are read once the game scene is loaded and registered as
    /// gsx_shop_scene, gsx_shop_card and gsx_vex.
    /// </summary>
    internal static class ArmoryRecipes
    {
        private sealed class Source
        {
            public string id, name;
            public int w, h;
            public uint hash;
            public Color32[] pixels;     // top row first
        }

        private static bool loaded, built, failed;
        private static readonly Dictionary<string, Source> Sources = new Dictionary<string, Source>();
        private static readonly Dictionary<int, Dictionary<uint, uint>> Tables = new Dictionary<int, Dictionary<uint, uint>>();
        private static readonly Dictionary<int, uint> OwnColours = new Dictionary<int, uint>();
        private static readonly List<string[]> Rows = new List<string[]>();
        private static int vexW, vexH, vexX, vexY;
        private static Color32[] sceneLayer;   // top row first, 960 x 540
        private static Color32[] frontLayer;   // the grille, drawn over Vex (null if missing)
        private static Color32[] lightLit, lightUnlit, neonOff;   // light maps (multiplier x 128), the unlit sign

        // The sign box and the overlay shown when the neon cuts out.
        private const int SIGN_X = 594, SIGN_Y = 20, SIGN_W = 114, SIGN_H = 76;
        /// <summary>The armory with the neon off, over the part of the background the neon lights (null: no lighting).</summary>
        public static Sprite NeonOffOverlay { get; private set; }
        /// <summary>Where NeonOffOverlay goes, in world units (the background is drawn at the origin, 100 px per unit).</summary>
        public static Vector3 NeonOffPosition { get; private set; }

        private static Sprite vexHoverOutline;

        /// <summary>Vex is baked into the background. Draw her hover outline separately, behind the grille.</summary>
        internal static Sprite GetVexHoverOutline(out Vector3 position)
        {
            TryBuild();
            position = Vector3.zero;
            if (!built) return null;

            Source scene = Sources["scene"];
            position = new Vector3((vexX + vexW / 2f - scene.w / 2f) / 100f,
                (scene.h / 2f - vexY - vexH / 2f) / 100f, 0f);
            if (vexHoverOutline != null) return vexHoverOutline;

            Color32[] vex = BuildVex();
            int width = vexW + 2, height = vexH + 2;
            var outline = new Color32[width * height];
            bool hasGrille = frontLayer != null && frontLayer.Length == scene.w * scene.h;
            // Interactable.HOVER_COLOR is private.
            var yellow = new Color32(225, 209, 156, 255);

            bool IsVex(int x, int y) => x >= 0 && x < vexW && y >= 0 && y < vexH && vex[y * vexW + x].a > 0;

            for (int y = -1; y <= vexH; y++)
            {
                for (int x = -1; x <= vexW; x++)
                {
                    int sx = vexX + x, sy = vexY + y;
                    if (sx < 0 || sx >= scene.w || sy < 0 || sy >= scene.h || IsVex(x, y)) continue;
                    if (hasGrille && frontLayer[sy * scene.w + sx].a > 0) continue;
                    if (IsVex(x - 1, y) || IsVex(x + 1, y) || IsVex(x, y - 1) || IsVex(x, y + 1))
                        outline[(y + 1) * width + x + 1] = yellow;
                }
            }
            vexHoverOutline = MakeSprite("gsx_vex_hover_outline", outline, width, height);
            return vexHoverOutline;
        }

        /// <summary>Builds the background and Vex if the game's sprites are loaded. Safe to call often.</summary>
        public static void TryBuild()
        {
            if (built || failed) return;
            LoadedMod mod = Gsx.Mod;
            if (mod == null || !Load(mod)) return;
            foreach (Source s in Sources.Values)
            {
                if (s.pixels == null && !Read(s)) return;      // not loaded yet: later
            }
            try
            {
                Color32[] vex = BuildVex();
                Color32[] scene = BuildScene(vex);
                mod.Sprites["gsx_vex"] = MakeSprite("gsx_vex", vex, vexW, vexH);
                Sprite bg = MakeSprite("gsx_shop_scene", scene, Sources["scene"].w, Sources["scene"].h);
                mod.Sprites["gsx_shop_scene"] = bg;
                mod.Sprites["gsx_shop_card"] = bg;
                built = true;
                Gsx.Log.Log("Vex's Armory built from the game's sprites.");
            }
            catch (Exception e)
            {
                failed = true;
                Gsx.Log.Error("Rebuilding Vex's Armory failed: " + e);
            }
        }

        // The game scene's sprites exist once a game is loaded or started (MapUIManager, SpriteDict). ArmoryNeon builds again before
        // any location is shown, and VexIntro before her visit, in case the first try came too early.
        public static void Register()
        {
            ModHook.OnGameLoadedLate += Prepare;
            ModHook.OnNewGameStarted += OnNewGame;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= Prepare;
            ModHook.OnNewGameStarted -= OnNewGame;
            SpriteDict dict = SpriteDict.Instance;   // Unity's == null: a destroyed scene object counts as gone
            if (dict != null && dict.spriteDictionary != null) dict.spriteDictionary.Remove(VexIntro.SPRITE_KEY);
        }

        private static void OnNewGame(string scenarioId) => Prepare();

        /// <summary>Builds the armory and puts Vex's portrait in SpriteDict's public dictionary (no add API; rebuilt with each scene).</summary>
        public static void Prepare()
        {
            TryBuild();
            SpriteDict dict = SpriteDict.Instance;
            Dictionary<string, Sprite> portraits = dict != null ? dict.spriteDictionary : null;
            if (portraits == null || portraits.ContainsKey(VexIntro.SPRITE_KEY) || CustomUIManager.Instance == null) return;
            Sprite vex = CustomUIManager.Instance.GetModSprite(Gsx.MOD_ID, VexIntro.SPRITE_KEY, quiet: true);
            if (vex != null) portraits[VexIntro.SPRITE_KEY] = vex;   // not built yet: the game picks a stand-in, as before
        }

        // ---- recipe -------------------------------------------------------------------

        private static bool Load(LoadedMod mod)
        {
            if (loaded) return true;
            if (failed) return false;
            try
            {
                string text = ModHelper.ReadModFileText(Gsx.MOD_ID, "Recipes/armory.txt");
                byte[] png = ModHelper.ReadModFileBytes(Gsx.MOD_ID, "Recipes/armory_scene.png");
                if (text == null || png == null) throw new Exception("Recipes/armory.txt or armory_scene.png is missing");
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] k = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    switch (k[0])
                    {
                        case "source":
                            Sources[k[1]] = new Source
                            {
                                id = k[1], name = k[2], w = int.Parse(k[3]), h = int.Parse(k[4]),
                                hash = uint.Parse(k[5], NumberStyles.HexNumber),
                            };
                            break;
                        case "table":
                            var t = new Dictionary<uint, uint>();
                            for (int i = 2; i < k.Length; i++)
                            {
                                string[] p = k[i].Split('>');
                                t[uint.Parse(p[0], NumberStyles.HexNumber)] = uint.Parse(p[1], NumberStyles.HexNumber);
                            }
                            Tables[int.Parse(k[1])] = t;
                            break;
                        case "own":
                            OwnColours[int.Parse(k[1])] = uint.Parse(k[2], NumberStyles.HexNumber);
                            break;
                        case "vex":
                            vexW = int.Parse(k[1]); vexH = int.Parse(k[2]); vexX = int.Parse(k[3]); vexY = int.Parse(k[4]);
                            break;
                        case "row":
                            var toks = new string[k.Length - 1];
                            Array.Copy(k, 1, toks, 0, toks.Length);
                            Rows.Add(toks);
                            break;
                    }
                }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, png))
                {
                    throw new Exception("armory_scene.png could not be read");
                }
                Color32[] bottomFirst = tex.GetPixels32();
                sceneLayer = TopFirst(bottomFirst, tex.width, 0, 0, tex.width, tex.height);
                UnityEngine.Object.Destroy(tex);
                // night lighting and grille: optional
                frontLayer = ReadLayer("Recipes/armory_front.png", 960, 540);
                lightLit = ReadLayer("Recipes/armory_light_lit.png", 960, 540);
                lightUnlit = ReadLayer("Recipes/armory_light_unlit.png", 960, 540);
                neonOff = ReadLayer("Recipes/armory_neon_off.png", SIGN_W, SIGN_H);
                loaded = true;
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Gsx.Log.Error("Recipes/armory.txt / armory_scene.png could not be loaded: " + e);
                return false;
            }
        }

        private static Color32[] ReadLayer(string file, int w, int h)
        {
            byte[] png = ModHelper.ReadModFileBytes(Gsx.MOD_ID, file);
            if (png == null) { Gsx.Log.Warning(file + " is missing."); return null; }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(tex, png) || tex.width != w || tex.height != h)
                {
                    Gsx.Log.Warning(file + " could not be read (or is not " + w + "x" + h + ").");
                    return null;
                }
                return TopFirst(tex.GetPixels32(), tex.width, 0, 0, w, h);
            }
            finally { UnityEngine.Object.Destroy(tex); }
        }

        // ---- reading the game's sprites ------------------------------------------------------

        private static bool Read(Source src)
        {
            // The one whose hash matches among all sprites of that name (another mod may load one named the same).
            src.pixels = ReadLoaded(src.name, src.w, src.h, src.hash, out bool found, out bool exact);
            if (!found || src.pixels == null) return false;
            if (!exact) Gsx.Log.Warning("Game sprite " + src.name + " has changed since Vex's Armory was made; using it as is.");
            return true;
        }

        // ---- rebuilding -----------------------------------------------------------------

        private static Color32[] BuildVex()
        {
            var px = new Color32[vexW * vexH];
            Source head = Sources["head"], body = Sources["body"];
            for (int y = 0; y < Rows.Count && y < vexH; y++)
            {
                int x = 0;
                foreach (string t in Rows[y])
                {
                    if (t[0] == '.')
                    {
                        x += int.Parse(t.Substring(1));
                    }
                    else if (t[0] == 'o')
                    {
                        px[y * vexW + x] = Unpack(OwnColours[int.Parse(t.Substring(1))]);
                        x++;
                    }
                    else
                    {
                        Source src = t[0] == 'h' ? head : body;
                        int star = t.IndexOf('*');
                        int table = int.Parse(t.Substring(1, star - 1));
                        int n = int.Parse(t.Substring(star + 1));
                        for (int i = 0; i < n; i++, x++)
                        {
                            Color32 c = Norm(src.pixels[y * src.w + x]);
                            if (table != 0 && Tables.TryGetValue(table, out var map) && map.TryGetValue(Pack(c), out uint to))
                            {
                                c = Unpack(to);
                            }
                            px[y * vexW + x] = c;
                        }
                    }
                }
            }
            return px;
        }

        private static Color32[] BuildScene(Color32[] vex)
        {
            Source scene = Sources["scene"];
            int W = scene.w, H = scene.h;
            var px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++)
            {
                px[i] = sceneLayer[i].a > 0 ? sceneLayer[i] : Norm(scene.pixels[i]);   // our pixels over the game's
            }
            for (int y = 0; y < vexH; y++)
            {
                for (int x = 0; x < vexW; x++)
                {
                    Color32 c = vex[y * vexW + x];
                    int sx = vexX + x, sy = vexY + y;
                    if (c.a == 0 || sx < 0 || sy < 0 || sx >= W || sy >= H) continue;
                    px[sy * W + sx] = c;
                }
            }
            if (frontLayer != null && frontLayer.Length == px.Length)
            {
                for (int i = 0; i < px.Length; i++) if (frontLayer[i].a > 0) px[i] = frontLayer[i];
            }
            ApplyLighting(px, W, H);
            return px;
        }

        /// <summary>Night lighting: the picture times the lit map, plus a neon-off overlay (unlit map, sign tubes off) over the neon area.</summary>
        private static void ApplyLighting(Color32[] px, int W, int H)
        {
            if (lightLit == null || lightUnlit == null || lightLit.Length != px.Length || lightUnlit.Length != px.Length) return;
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    Color32 a = lightLit[y * W + x], b = lightUnlit[y * W + x];
                    if (a.r == b.r && a.g == b.g && a.b == b.b) continue;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
            }
            if (x1 >= 0)
            {
                int w = x1 - x0 + 1, h = y1 - y0 + 1;
                var over = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int sx = x0 + x, sy = y0 + y;
                        Color32 c = px[sy * W + sx];
                        int nx = sx - SIGN_X, ny = sy - SIGN_Y;
                        if (neonOff != null && nx >= 0 && ny >= 0 && nx < SIGN_W && ny < SIGN_H && neonOff[ny * SIGN_W + nx].a > 0)
                            c = neonOff[ny * SIGN_W + nx];
                        over[y * w + x] = Mul(c, lightUnlit[sy * W + sx]);
                    }
                }
                NeonOffOverlay = MakeSprite("gsx_shop_scene_neon_off", over, w, h);
                NeonOffPosition = new Vector3((x0 + w / 2f - W / 2f) / 100f, (H / 2f - (y0 + h / 2f)) / 100f, 0f);
            }
            for (int i = 0; i < px.Length; i++) px[i] = Mul(px[i], lightLit[i]);
        }

        private static Color32 Mul(Color32 c, Color32 m) => new Color32(
            (byte)Math.Min(255, (c.r * m.r + 64) / 128), (byte)Math.Min(255, (c.g * m.g + 64) / 128),
            (byte)Math.Min(255, (c.b * m.b + 64) / 128), c.a);
    }
}
