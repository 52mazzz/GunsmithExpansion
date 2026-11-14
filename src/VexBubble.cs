using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's speech bubbles: the black market's dark bubble with an edge in the orange tube of her VEX neon (a red body
    /// read as Security's bubble). DialogUIManager.SetClientBubbleColor picks the sprites per client; the postfix swaps in
    /// recolored copies when the client is Vex. They are built at run time from the player's own sprites (nothing of the
    /// game is shipped), keep their 9-slice borders and are cached. The next client's call restores the game's.
    /// </summary>
    internal static class VexBubble
    {
        private static readonly Color32 GLOW = new Color32(0x85, 0x37, 0x37, 0xff);   // darker inner lines
        private static readonly Color32 TUBE = new Color32(0xcc, 0x77, 0x55, 0xff);   // edge (the neon tube)

        private static readonly Dictionary<Sprite, Sprite> cache = new Dictionary<Sprite, Sprite>();
        private static readonly HashSet<Sprite> recoloured = new HashSet<Sprite>();

        public static bool IsVex(StoreClient client)
        {
            string id = client?.identifier;
            return id == Gsx.MOD_ID + ".vex" || id == Gsx.MOD_ID + ".vex_intro" || id == Gsx.MOD_ID + ".vex_range";
        }

        public static void Apply(DialogUIManager ui)
        {
            if (ui == null) return;
            if (ui.clientBubble?.backgroundImage != null)
                ui.clientBubble.backgroundImage.sprite = Neon(ui.clientBubble.backgroundImage.sprite);
            if (ui.clientNameBubbleImage != null)
                ui.clientNameBubbleImage.sprite = Neon(ui.clientNameBubbleImage.sprite);
        }

        // The phone has its own bubbles (DialoguePhoneUIManager): every contact gets the default light one. Vex's line gets
        // the store's neon bubble and text colors; the colors are read before tinting and restored only if we tinted
        // (another mod may color its own contacts).
        private static Color? phoneText, phoneName;
        private static bool phoneTinted;

        public static bool IsVexOnPhone() =>
            PhoneUIManager.Instance?.currentPhoneClient?.dialogFuncId == VexPhone.DIALOG_ID;

        public static void ApplyPhone(DialoguePhoneUIManager ui)
        {
            if (ui == null) return;
            TMPro.TextMeshProUGUI text = ui.clientBubble?.textfield, name = ui.clientNameTMP;

            if (!IsVexOnPhone())
            {
                if (!phoneTinted) return;
                phoneTinted = false;
                if (text != null && phoneText != null) text.color = phoneText.Value;
                if (name != null && phoneName != null) name.color = phoneName.Value;
                return;
            }
            if (!phoneTinted)
            {
                phoneText = text != null ? text.color : (Color?)null;
                phoneName = name != null ? name.color : (Color?)null;
                phoneTinted = true;
            }
            DialogBubbleList bubbles = StoreUIManager.Instance?.dialogBubbleList;
            if (bubbles != null)
            {
                if (ui.clientBubble?.backgroundImage != null) ui.clientBubble.backgroundImage.sprite = Neon(bubbles.GetSprite("darkp"));
                if (ui.clientNameBubbleImage != null) ui.clientNameBubbleImage.sprite = Neon(bubbles.GetSprite("dark"));
            }
            DialogUIManager store = DialogUIManager.Instance;
            if (store != null)
            {
                if (text != null && store.clientBubble?.textfield != null) text.color = store.clientBubble.textfield.color;
                if (name != null && store.clientNameTMP != null) name.color = store.clientNameTMP.color;
            }
        }

        private static Sprite Neon(Sprite source)
        {
            if (source == null || recoloured.Contains(source)) return source;
            if (cache.TryGetValue(source, out Sprite done)) return done;
            Sprite result = source;
            try
            {
                Color32[] px = PixelUtil.ReadVariants(source).FirstOrDefault(p => p != null);
                if (px != null) result = Recolour(source, px);
            }
            finally
            {
                cache[source] = result;
                if (result != source) recoloured.Add(result);
            }
            return result;
        }

        private static int Lum(Color32 c) => c.r * 299 + c.g * 587 + c.b * 114;

        /// <summary>The bubble keeps its dark body (most used color) and outline (darkest); lighter lines become the tube,
        /// darker ones the red glow. With no lighter line (the name tag) the tube goes on the inner edge.</summary>
        private static Sprite Recolour(Sprite source, Color32[] px)
        {
            int Key(Color32 c) => (c.r << 16) | (c.g << 8) | c.b;
            int KeyLum(int k) => Lum(new Color32((byte)(k >> 16), (byte)(k >> 8), (byte)k, 255));

            var counts = new Dictionary<int, int>();
            foreach (Color32 c in px)
            {
                if (c.a <= 3) continue;
                int key = Key(c);
                counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
            }
            if (counts.Count == 0) return source;
            int body = counts.OrderByDescending(kv => kv.Value).First().Key;
            int outline = counts.Keys.OrderBy(KeyLum).First();
            int bodyLum = KeyLum(body);

            int w = (int)source.rect.width, h = (int)source.rect.height;
            bool hasLighter = counts.Keys.Any(k => k != body && k != outline && KeyLum(k) > bodyLum);
            bool TouchesOutline(int x, int y)
            {
                foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    Color32 n = px[ny * w + nx];
                    if (n.a > 3 && Key(n) == outline) return true;
                }
                return false;
            }
            var outPx = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[y * w + x];                 // top row first
                    Color32 o = c;
                    if (c.a > 3)
                    {
                        int key = Key(c);
                        if (key == body) o = !hasLighter && TouchesOutline(x, y) ? TUBE : c;
                        else if (key != outline) o = Lum(c) > bodyLum ? TUBE : GLOW;
                        o.a = c.a;
                    }
                    outPx[(h - 1 - y) * w + x] = o;            // Unity textures: bottom row first
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(outPx);
            tex.Apply();
            Vector2 pivot = new Vector2(source.pivot.x / w, source.pivot.y / h);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit, 0, SpriteMeshType.FullRect, source.border);
            sprite.name = source.name + "_vex";
            return sprite;
        }
    }

    [HarmonyPatch(typeof(DialoguePhoneUIManager), nameof(DialoguePhoneUIManager.SetClientBubbleColor), new System.Type[0])]
    internal static class VexPhoneBubblePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(VexPhoneBubblePatch));

        private static void Postfix(DialoguePhoneUIManager __instance)
        {
            try
            {
                VexBubble.ApplyPhone(__instance);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Vex's phone bubble: " + e);
            }
        }
    }

    /// <summary>The game has just picked the client's bubble: Vex's turns neon.</summary>
    [HarmonyPatch(typeof(DialogUIManager), nameof(DialogUIManager.SetClientBubbleColor), new System.Type[0])]
    internal static class VexBubblePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(VexBubblePatch));

        private static void Postfix(DialogUIManager __instance)
        {
            try
            {
                if (VexBubble.IsVex(PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()))
                    VexBubble.Apply(__instance);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Vex's bubble: " + e);
            }
        }
    }
}
