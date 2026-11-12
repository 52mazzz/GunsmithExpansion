using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using static GunsmithExpansion.PixelUtil;

namespace GunsmithExpansion
{
    /// <summary>
    /// Rebuilds at run time the mod's sprites derived from the game's own (attachments, ammo, crates, perk and
    /// scenario icons). The modding code of conduct forbids shipping game assets, so the mod ships only recipes
    /// (Recipes/sprites.txt): per pixel, which vanilla pixel to take and how to recolor it, plus the mod's own pixels.
    /// The result is registered like a PNG from Textures/Items. Item atlases are read when items are registered; the
    /// scenario and perk icons live in the menu scene, so they are built when IconProvider / StartingPerkIconLoader start.
    /// </summary>
    internal static class SpriteRecipes
    {
        private const byte FILL = 251, OWN = 250;

        private sealed class Source
        {
            public readonly string kind, atlas, name;
            public readonly int w, h;
            public readonly uint hash;
            public Color32[] pixels;     // top row first; null until read
            public bool warned;
            public Source(string kind, string atlas, string name, int w, int h, uint hash)
            {
                this.kind = kind; this.atlas = atlas; this.name = name; this.w = w; this.h = h; this.hash = hash;
            }
        }

        private sealed class Recipe
        {
            public string key;
            public int w, h;
            public readonly List<uint> own = new List<uint>();
            public readonly List<Dictionary<uint, uint>> tables = new List<Dictionary<uint, uint>>();
            public byte[] data;          // 4 bytes per pixel, top row first: source (or 0 / OWN / FILL), x, y, table
            public bool built;
        }

        private static List<Source> Sources;
        private static List<Recipe> Recipes;
        private static int builtCount;

        /// <summary>Builds every recipe whose vanilla sprites can be read now. Safe to call repeatedly.</summary>
        public static void TryBuild()
        {
            try
            {
                LoadedMod mod = Gsx.Mod;
                if (mod == null || !Load()) return;
                int before = builtCount;
                foreach (Recipe r in Recipes)
                {
                    if (r.built) continue;
                    try
                    {
                        if (!SourcesReady(r.data)) continue;
                        mod.Sprites[r.key] = Build(r);
                        r.built = true;
                        builtCount++;
                    }
                    catch (Exception e)
                    {
                        r.built = true;   // a broken recipe is not retried
                        Gsx.Log.Error("Sprite " + r.key + " could not be rebuilt: " + e);
                    }
                }
                if (builtCount > before)
                {
                    Gsx.Log.Log("Rebuilt " + (builtCount - before) + " sprite(s) from the game's sprites (" + builtCount + "/" + Recipes.Count + ").");
                }
            }
            catch (System.Exception e)
            {
                PatchGuard.Fail(nameof(SpriteRecipes), e);
            }
        }

        public static bool AllBuilt => Recipes != null && builtCount == Recipes.Count;

        private static bool Load()
        {
            if (Recipes != null) return Recipes.Count > 0;
            Sources = new List<Source>();
            Recipes = new List<Recipe>();
            string text = ModHelper.ReadModFileText(Gsx.MOD_ID, "Recipes/sprites.txt");
            if (text == null)
            {
                Gsx.Log.Error("Recipes/sprites.txt is missing: the attachment, ammo, crate and icon sprites cannot be rebuilt.");
                return false;
            }
            Recipe cur = null;
            int row = 0;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] f = line.Split(' ');
                switch (f[0])
                {
                    case "source":
                        Sources.Add(new Source(f[2], f[3] == "-" ? "" : f[3], f[4], int.Parse(f[5]), int.Parse(f[6]),
                                               uint.Parse(f[7], NumberStyles.HexNumber)));
                        break;
                    case "sprite":
                        cur = new Recipe { key = f[1], w = int.Parse(f[2]), h = int.Parse(f[3]) };
                        cur.data = new byte[cur.w * cur.h * 4];
                        row = 0;
                        break;
                    case "own":
                        cur.own.Add(uint.Parse(f[2], NumberStyles.HexNumber));
                        break;
                    case "table":
                        var tab = new Dictionary<uint, uint>();
                        for (int i = 2; i < f.Length; i++)
                        {
                            string[] ab = f[i].Split('>');
                            tab[uint.Parse(ab[0], NumberStyles.HexNumber)] = uint.Parse(ab[1], NumberStyles.HexNumber);
                        }
                        cur.tables.Add(tab);
                        break;
                    case "row":
                        int x = 0;
                        for (int i = 1; i < f.Length; i++)
                        {
                            string t = f[i];
                            if (t[0] == '.')
                            {
                                x += t.Length == 1 ? 1 : int.Parse(t.Substring(1));
                                continue;
                            }
                            int o = 4 * (row * cur.w + x);
                            if (t == "_")
                            {
                                cur.data[o] = FILL;
                            }
                            else if (t[0] == 'o')
                            {
                                cur.data[o] = OWN;
                                cur.data[o + 1] = byte.Parse(t.Substring(1));
                            }
                            else
                            {
                                string[] st = t.Split('/');
                                string[] sxy = st[0].Split(':');
                                string[] xy = sxy[1].Split(',');
                                cur.data[o] = byte.Parse(sxy[0]);
                                cur.data[o + 1] = byte.Parse(xy[0]);
                                cur.data[o + 2] = byte.Parse(xy[1]);
                                cur.data[o + 3] = st.Length > 1 ? byte.Parse(st[1]) : (byte)0;
                            }
                            x++;
                        }
                        row++;
                        break;
                    case "end":
                        Recipes.Add(cur);
                        cur = null;
                        break;
                }
            }
            return Recipes.Count > 0;
        }

        private static bool SourcesReady(byte[] data)
        {
            for (int i = 0; i < data.Length; i += 4)
            {
                byte s = data[i];
                if (s == 0 || s == FILL || s == OWN) continue;
                Source src = Sources[s - 1];
                if (src.pixels == null && !Read(src)) return false;     // not loaded yet (menu icons); retried later
            }
            return true;
        }

        private static bool Read(Source src)
        {
            Sprite sprite = Find(src);
            if (sprite == null) return false;
            src.pixels = ReadMatching(sprite, src.w, src.h, src.hash, out bool exact);
            if (src.pixels == null) return false;
            if (!exact && !src.warned)
            {
                src.warned = true;
                Gsx.Log.Warning("Game sprite " + src.name + " has changed since the recipes were made; colours matched to the nearest.");
            }
            return true;
        }

        private static Sprite Find(Source src)
        {
            if (src.kind == "atlas")
            {
                return RenderHandler.TryLoadFromAtlas(src.atlas, src.name);
            }
            // menu icons (sharedassets): the gunsmith scenario icon and the perk icons
            if (IconProvider.Instance != null && IconProvider.Instance.gunsmith != null && IconProvider.Instance.gunsmith.name == src.name)
            {
                return IconProvider.Instance.gunsmith;
            }
            foreach (Sprite s in StartingPerkIconLoader.perkIcons.Values)
            {
                if (s != null && s.name == src.name) return s;
            }
            return FindLoaded(src.name, src.w, src.h);
        }

        private static Sprite Build(Recipe r)
        {
            var px = new Color32[r.w * r.h];
            for (int i = 0; i < r.w * r.h; i++)
            {
                byte a = r.data[4 * i], b = r.data[4 * i + 1], c = r.data[4 * i + 2], t = r.data[4 * i + 3];
                int x = i % r.w, y = i / r.w;
                Color32 col;
                if (a == 0) col = new Color32(0, 0, 0, 0);
                else if (a == FILL) col = new Color32(0, 0, 0, 3);
                else if (a == OWN) col = Unpack(r.own[b]);
                else
                {
                    Source src = Sources[a - 1];
                    Color32 sc = Norm(src.pixels[c * src.w + b]);
                    col = t == 0 ? sc : Unpack(Map(r.tables[t - 1], Pack(sc)));
                }
                px[(r.h - 1 - y) * r.w + x] = col;        // Unity textures: bottom row first
            }
            var tex = new Texture2D(r.w, r.h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = r.key,
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);                       // stays readable: the item shape is read from it
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, r.w, r.h), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = r.key;
            return sprite;
        }

        /// <summary>Color mapping; a color missing from the table (changed by a game update) takes the nearest one.</summary>
        private static uint Map(Dictionary<uint, uint> table, uint src)
        {
            if (table.TryGetValue(src, out uint dst)) return dst;
            uint best = src;
            int bestD = int.MaxValue;
            foreach (KeyValuePair<uint, uint> kv in table)
            {
                int dr = (int)(kv.Key >> 24) - (int)(src >> 24);
                int dg = (int)((kv.Key >> 16) & 255) - (int)((src >> 16) & 255);
                int db = (int)((kv.Key >> 8) & 255) - (int)((src >> 8) & 255);
                int d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = kv.Value; }
            }
            return best;
        }
    }

    // The menu icons exist once the menu scene starts, so their recipes are built then (no ModHook for it; patched).
    [HarmonyPatch(typeof(IconProvider), "Awake", new System.Type[0])]
    internal static class IconProviderAwakePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(IconProviderAwakePatch));

        private static void Postfix() => SpriteRecipes.TryBuild();
    }

    [HarmonyPatch(typeof(StartingPerkIconLoader), "Start", new System.Type[0])]
    internal static class PerkIconLoaderStartPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(PerkIconLoaderStartPatch));

        private static void Postfix() => SpriteRecipes.TryBuild();
    }
}