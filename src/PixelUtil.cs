using System;
using System.Collections.Generic;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>Pixel helpers shared by the sprites rebuilt from the game's art (SpriteRecipes, ArmoryRecipes) and
    /// VexBubble. Pixel arrays are top row first.</summary>
    internal static class PixelUtil
    {
        public static Sprite FindLoaded(string name, int w, int h, System.Func<Sprite, bool> accept = null)
        {
            foreach (Sprite s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s != null && s.name == name && (int)s.rect.width == w && (int)s.rect.height == h && (accept == null || accept(s))) return s;
            }
            return null;
        }

        /// <summary>Pixels of the loaded sprite of this name and size whose hash matches, else the first readable one.
        /// The game holds several sprites under one name, so FindLoaded alone may pick the wrong one.</summary>
        public static Color32[] ReadLoaded(string name, int w, int h, uint hash, out bool found, out bool exact)
        {
            found = false;
            exact = false;
            Color32[] first = null, gameFirst = null;
            foreach (Sprite s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s == null || s.name != name || (int)s.rect.width != w || (int)s.rect.height != h) continue;
                found = true;
                Color32[] px = ReadMatching(s, w, h, hash, out bool ok);
                if (ok)
                {
                    exact = true;
                    return px;
                }
                if (px != null && gameFirst == null && !Gsx.IsModSprite(s)) gameFirst = px;   // a game sprite before another mod's
                if (first == null) first = px;
            }
            return gameFirst ?? first;
        }

        /// <summary>The sprite's pixels: the reading whose hash matches, else the first readable one (exact = false).</summary>
        public static Color32[] ReadMatching(Sprite sprite, int w, int h, uint hash, out bool exact)
        {
            exact = false;
            Color32[] first = null;
            foreach (Color32[] px in ReadVariants(sprite))
            {
                if (px == null || px.Length != w * h) continue;
                if (Hash(px, w, h) == hash)
                {
                    exact = true;
                    return px;
                }
                if (first == null) first = px;
            }
            return first;
        }

        /// <summary>Game textures are not CPU-readable: copied through a render texture, trying both color spaces (a hash picks).</summary>
        public static IEnumerable<Color32[]> ReadVariants(Sprite sprite)
        {
            Texture2D tex = sprite.texture;
            Rect r = sprite.rect;
            int x0 = (int)r.x, y0 = (int)r.y, w = (int)r.width, h = (int)r.height;
            if (tex.isReadable)
            {
                yield return TopFirst(tex.GetPixels32(), tex.width, x0, y0, w, h);
            }
            foreach (RenderTextureReadWrite mode in new[] { RenderTextureReadWrite.sRGB, RenderTextureReadWrite.Linear })
            {
                Color32[] all = Blit(tex, mode);
                if (all != null) yield return TopFirst(all, tex.width, x0, y0, w, h);
            }
        }

        private static readonly Dictionary<(Texture2D, RenderTextureReadWrite), Color32[]> BlitCache =
            new Dictionary<(Texture2D, RenderTextureReadWrite), Color32[]>();

        private static Color32[] Blit(Texture2D tex, RenderTextureReadWrite mode)
        {
            if (BlitCache.TryGetValue((tex, mode), out Color32[] cached)) return cached;
            RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, mode);
            RenderTexture prev = RenderTexture.active;
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, mode == RenderTextureReadWrite.Linear);
                copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                copy.Apply();
                Color32[] px = copy.GetPixels32();
                UnityEngine.Object.Destroy(copy);
                BlitCache[(tex, mode)] = px;
                return px;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Could not read texture " + tex.name + ": " + e);
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>Region (x0, y0 from the bottom, Unity's order) of a bottom-first texture, as rows top first.</summary>
        public static Color32[] TopFirst(Color32[] all, int texW, int x0, int y0, int w, int h)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                Array.Copy(all, (y0 + h - 1 - y) * texW + x0, px, y * w, w);
            }
            return px;
        }

        /// <summary>Nearly transparent pixels (the game's shape cells, alpha 3) count as empty.</summary>
        public static Color32 Norm(Color32 c) => c.a <= 3 ? new Color32(0, 0, 0, 0) : c;

        /// <summary>FNV-1a over the size and the normalised RGBA pixels.</summary>
        public static uint Hash(Color32[] px, int w, int h)
        {
            uint hash = 0x811C9DC5;
            void Add(byte b) { hash = (hash ^ b) * 0x01000193; }
            Add((byte)(w & 255)); Add((byte)(w >> 8)); Add((byte)(h & 255)); Add((byte)(h >> 8));
            foreach (Color32 c0 in px)
            {
                Color32 c = Norm(c0);
                Add(c.r); Add(c.g); Add(c.b); Add(c.a);
            }
            return hash;
        }

        public static uint Pack(Color32 c) => ((uint)c.r << 24) | ((uint)c.g << 16) | ((uint)c.b << 8) | c.a;

        public static Color32 Unpack(uint v) => new Color32((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

        /// <summary>A point-filtered sprite (100 px per unit, centered) from top-first pixels. The texture
        /// stays readable: the game reads item shapes from it.</summary>
        public static Sprite MakeSprite(string key, Color32[] topFirst, int w, int h)
        {
            var bottomFirst = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                Array.Copy(topFirst, y * w, bottomFirst, (h - 1 - y) * w, w);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = key,
            };
            tex.SetPixels32(bottomFirst);
            tex.Apply(false, false);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = key;
            return sprite;
        }
    }
}
