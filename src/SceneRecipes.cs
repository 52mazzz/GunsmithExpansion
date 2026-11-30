using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static GunsmithExpansion.PixelUtil;

namespace GunsmithExpansion
{
    /// <summary>
    /// Rebuilds pictures in game from the game's own scene and item sprites: the Patron's auction house (background and
    /// map card) and Vex's shooting range (its lane and the guns held in hand). The mod ships only Recipes/*.txt: vanilla
    /// sprite names, sizes and pixel hashes, colour tables into the game's palette, and per pixel which sprite, where and
    /// through which table. Missing or failed sprites leave things as they were (placeholder card, no background).
    /// </summary>
    internal static class SceneRecipes
    {
        private sealed class Source
        {
            public string name, atlas;   // atlas: an item atlas loaded on demand (null: a scene sprite)
            public int w, h;
            public uint hash;
            public Color32[] pixels;     // top row first
        }

        private sealed class Recipe
        {
            public string key, file;
            public bool loaded, built, failed;
            public bool onDemand;        // built by Build(key) only, when first needed
            public int w, h;
            public readonly Dictionary<string, Source> sources = new Dictionary<string, Source>();
            public readonly Dictionary<int, Dictionary<uint, uint>> tables = new Dictionary<int, Dictionary<uint, uint>>();
            public readonly Dictionary<int, uint> own = new Dictionary<int, uint>();
            public readonly List<string[]> rows = new List<string[]>();
        }

        private static readonly Recipe[] Recipes =
        {
            new Recipe { key = "gsx_range_scene", file = "Recipes/range_scene.txt", onDemand = true },
            new Recipe { key = "gsx_range_hand_revolver", file = "Recipes/range_hand_revolver.txt", onDemand = true },
            new Recipe { key = "gsx_range_hand_smg", file = "Recipes/range_hand_smg.txt", onDemand = true },
            new Recipe { key = "gsx_range_hand_rifle", file = "Recipes/range_hand_rifle.txt", onDemand = true },
            new Recipe { key = "gsx_range_hand_sniper", file = "Recipes/range_hand_sniper.txt", onDemand = true },
            new Recipe { key = "gsx_range_hand_pistol", file = "Recipes/range_hand_pistol.txt", onDemand = true },
        };

        private static int registered;   // the auction house and the range both register

        // The scene sprites exist once a game is loaded or started; the map and the location may come before a later try.
        public static void Register()
        {
            if (registered++ > 0) return;
            ModHook.OnGameLoadedLate += TryBuild;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnShutterClosedLate += TryBuild;
            ModHook.OnAfterhourArriveEarly += OnArrive;
        }

        public static void Unregister()
        {
            if (registered == 0 || --registered > 0) return;
            ModHook.OnGameLoadedLate -= TryBuild;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnShutterClosedLate -= TryBuild;
            ModHook.OnAfterhourArriveEarly -= OnArrive;
        }

        private static void OnNewGame(string scenarioId) => TryBuild();

        private static void OnArrive(string locationId) => TryBuild();

        /// <summary>Builds each sprite whose game sources are loaded (on-demand ones excepted). Safe to call often.</summary>
        public static void TryBuild()
        {
            foreach (Recipe r in Recipes)
            {
                if (!r.onDemand) TryBuild(r);
            }
        }

        /// <summary>The sprite of a recipe, built now if its game sources are loaded; null otherwise.</summary>
        public static Sprite Build(string key)
        {
            LoadedMod mod = Gsx.Mod;
            if (mod == null) return null;
            foreach (Recipe r in Recipes)
            {
                if (r.key != key) continue;
                TryBuild(r);
                return r.built && mod.Sprites.TryGetValue(key, out Sprite s) ? s : null;
            }
            return null;
        }

        private static void TryBuild(Recipe r)
        {
            LoadedMod mod = Gsx.Mod;
            if (mod == null || r.built || r.failed) return;
            try
            {
                if (!Load(r)) return;
                foreach (Source s in r.sources.Values)
                {
                    if (s.pixels == null && !Read(s)) return;   // not loaded yet: later
                }
                mod.Sprites[r.key] = MakeSprite(r.key, Build(r), r.w, r.h);
                r.built = true;
                r.rows.Clear();
                foreach (Source s in r.sources.Values) s.pixels = null;
                Gsx.Log.Log(r.key + " built from the game's sprites.");
            }
            catch (Exception e)
            {
                r.failed = true;
                Gsx.Log.Error("Rebuilding " + r.key + " failed: " + e);
            }
        }

        private static bool Load(Recipe r)
        {
            if (r.loaded) return true;
            string text = ModHelper.ReadModFileText(Gsx.MOD_ID, r.file);
            if (text == null) throw new Exception(r.file + " is missing");
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] k = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                switch (k[0])
                {
                    case "source":
                        r.sources[k[1]] = new Source
                        {
                            name = k[2].Replace('+', ' '), w = int.Parse(k[3]), h = int.Parse(k[4]),
                            hash = uint.Parse(k[5], NumberStyles.HexNumber),
                            atlas = k.Length > 6 ? k[6] : null,
                        };
                        break;
                    case "table":
                        var t = new Dictionary<uint, uint>();
                        for (int i = 2; i < k.Length; i++)
                        {
                            string[] p = k[i].Split('>');
                            t[uint.Parse(p[0], NumberStyles.HexNumber)] = uint.Parse(p[1], NumberStyles.HexNumber);
                        }
                        r.tables[int.Parse(k[1])] = t;
                        break;
                    case "own":
                        r.own[int.Parse(k[1])] = uint.Parse(k[2], NumberStyles.HexNumber);
                        break;
                    case "size":
                        r.w = int.Parse(k[1]);
                        r.h = int.Parse(k[2]);
                        break;
                    case "row":
                        var toks = new string[k.Length - 1];
                        Array.Copy(k, 1, toks, 0, toks.Length);
                        r.rows.Add(toks);
                        break;
                }
            }
            if (r.w <= 0 || r.h <= 0 || r.rows.Count != r.h) throw new Exception(r.file + ": bad size or row count");
            r.loaded = true;
            return true;
        }

        private static bool Read(Source src)
        {
            bool exact;
            if (src.atlas != null)
            {
                Sprite sprite = RenderHandler.TryLoadFromAtlas(src.atlas, src.name);
                if (sprite == null) return false;
                src.pixels = ReadMatching(sprite, src.w, src.h, src.hash, out exact);
                if (src.pixels == null) return false;
            }
            else
            {
                // The one whose hash matches among all sprites of that name (another mod may load one named the same).
                src.pixels = ReadLoaded(src.name, src.w, src.h, src.hash, out bool found, out exact);
                if (!found || src.pixels == null) return false;
            }
            if (!exact) Gsx.Log.Warning("Game sprite " + src.name + " has changed since this picture was made; using it as is.");
            return true;
        }

        // Tokens: ".N" N empty; "oI[*N]" N times own colour I; "^N" N pixels as in the row above;
        // "S:X,Y[/T][*N][@DX,DY]" N pixels read from source S.
        private static Color32[] Build(Recipe r)
        {
            var px = new Color32[r.w * r.h];
            for (int y = 0; y < r.h; y++)
            {
                int x = 0;
                foreach (string t in r.rows[y])
                {
                    if (t[0] == '.')
                    {
                        x += int.Parse(t.Substring(1));
                        continue;
                    }
                    if (t[0] == '^')
                    {
                        int n = int.Parse(t.Substring(1));
                        if (y == 0) throw new Exception(r.file + ": row 0 copies the row above");
                        for (int j = 0; j < n; j++, x++) Set(px, r, x, y, px[(y - 1) * r.w + x]);
                        continue;
                    }
                    int colon = t.IndexOf(':');
                    if (t[0] == 'o' && colon < 0)
                    {
                        int star = t.IndexOf('*');
                        int i = int.Parse(star < 0 ? t.Substring(1) : t.Substring(1, star - 1));
                        int n = star < 0 ? 1 : int.Parse(t.Substring(star + 1));
                        Color32 c = Unpack(r.own[i]);
                        for (int j = 0; j < n; j++) Set(px, r, x++, y, c);
                        continue;
                    }
                    Source src = r.sources[t.Substring(0, colon)];
                    string rest = t.Substring(colon + 1);
                    int dx = 1, dy = 0, count = 1, table = 0;
                    int at = rest.IndexOf('@');
                    if (at >= 0)
                    {
                        string[] st = rest.Substring(at + 1).Split(',');
                        dx = int.Parse(st[0]);
                        dy = int.Parse(st[1]);
                        rest = rest.Substring(0, at);
                    }
                    int mul = rest.IndexOf('*');
                    if (mul >= 0)
                    {
                        count = int.Parse(rest.Substring(mul + 1));
                        rest = rest.Substring(0, mul);
                    }
                    int slash = rest.IndexOf('/');
                    if (slash >= 0)
                    {
                        table = int.Parse(rest.Substring(slash + 1));
                        rest = rest.Substring(0, slash);
                    }
                    string[] xy = rest.Split(',');
                    int sx = int.Parse(xy[0]), sy = int.Parse(xy[1]);
                    Dictionary<uint, uint> map = table != 0 ? r.tables[table] : null;
                    for (int j = 0; j < count; j++)
                    {
                        int ox = sx + dx * j, oy = sy + dy * j;
                        if (ox < 0 || oy < 0 || ox >= src.w || oy >= src.h) throw new Exception(r.file + ": read outside " + src.name);
                        Color32 c = Norm(src.pixels[oy * src.w + ox]);
                        if (map != null && map.TryGetValue(Pack(c), out uint to)) c = Unpack(to);   // unknown colour: kept as is
                        Set(px, r, x++, y, c);
                    }
                }
            }
            return px;
        }

        private static void Set(Color32[] px, Recipe r, int x, int y, Color32 c)
        {
            if (x >= r.w) throw new Exception(r.file + ": row " + y + " is too long");
            px[y * r.w + x] = c;
        }
    }
}
