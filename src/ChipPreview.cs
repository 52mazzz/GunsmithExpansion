using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace GunsmithExpansion
{
    /// <summary>
    /// Picture of what a printer chip prints, in the chip's tooltip (ModHook.OnCreateTooltipLate, before the
    /// description). Any chip: ours, the game's or another mod's, read from the same tag the printer uses. Tooltips are
    /// TextMeshPro text, so the picture is an inline sprite from a small sprite asset of our own per printed item,
    /// registered under its own name; the game's sprite assets, fonts and tooltip window are left as they are.
    /// </summary>
    internal static class ChipPreview
    {
        private const string CHIP_TAG = "PRINTER_CHIP_TAG";
        private const string TARGET_TAG = "PROGRESS_ITEM_TARGET_ITEM_ID_TAG";
        private const string ASSET_PREFIX = "gsxchip";
        // Same scale as in a grid; bigger items are halved (or more) to stay a small picture.
        private const int MAX_W_CELLS = 8, MAX_H_CELLS = 4;
        private const float RETRY_SECONDS = 30f;

        private sealed class Entry
        {
            public string name;
            public TMP_SpriteAsset asset;
            public float height;
            public float ratio;
        }

        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private static readonly HashSet<string> noPicture = new HashSet<string>();
        private static readonly Dictionary<string, float> retryAt = new Dictionary<string, float>();
        private static readonly Dictionary<Texture, Material> materials = new Dictionary<Texture, Material>();
        private static int count;

        public static void Register() => ModHook.OnCreateTooltipLate += AddPicture;

        public static void Unregister() => ModHook.OnCreateTooltipLate -= AddPicture;

        private static void AddPicture(RichTextBuilder builder, GameItem item)
        {
            try
            {
                if (builder == null || item == null || !item.IsTag(CHIP_TAG) || !item.IsTag(TARGET_TAG)) return;
                string target = item.GetTagReadonly(TARGET_TAG).GetString();
                if (string.IsNullOrEmpty(target)) return;
                TMP_FontAsset font = TooltipFont();
                if (font == null) return;
                float ascent = font.faceInfo.ascentLine, descent = font.faceInfo.descentLine;
                if (ascent <= 0f || ascent - descent <= 0f || font.faceInfo.pointSize <= 0 || font.faceInfo.scale <= 0f) return;
                Entry entry = EntryFor(target, ascent / (ascent - descent));
                if (entry == null) return;
                // Font size whose ascent + descent is the picture's height: the line is exactly as tall as the picture.
                float size = entry.height * font.faceInfo.pointSize / ((ascent - descent) * font.faceInfo.scale);
                // One slice with a visible character: a slice of tags only is copied into every layer of the tooltip
                // (underline, strikethrough, text, background), which drew the picture four times at offset heights.
                builder.NextLine();
                builder.Add("<size=" + Px(size) + "><sprite=\"" + entry.name + "\" index=0></size> ", RenderHandler.ColorPalette.None, "\n");
            }
            catch (Exception e)
            {
                PatchGuard.Fail(nameof(ChipPreview), e);
            }
        }

        private static string Px(float v) => v.ToString("0.###", CultureInfo.InvariantCulture) + "px";

        /// <summary>Same font as the game's text nodes (TreeNodeRender.InstantiateText).</summary>
        private static TMP_FontAsset TooltipFont()
        {
            TMP_FontAsset font = null;
            var locale = LocalizationSettings.SelectedLocale;
            if (FontLoader.Instance != null && locale != null) font = FontLoader.Instance.GetFontByRole(FontLoader.FontRole.Noto_Sans, locale);
            return font != null ? font : TMP_Settings.defaultFontAsset;
        }

        /// <param name="ratio">ascent / (ascent + descent) of the tooltip font: the picture spans both, from the line's
        /// top to its bottom (the sprite asset has no face info, so TMP lays it out with the font's lines).</param>
        private static Entry EntryFor(string target, float ratio)
        {
            if (entries.TryGetValue(target, out Entry known))
            {
                if (known.asset != null && Mathf.Abs(known.ratio - ratio) < 0.0001f) return known;
                entries.Remove(target);   // another language's font: built again for its lines
            }
            if (noPicture.Contains(target)) return null;
            if (retryAt.TryGetValue(target, out float at) && Time.realtimeSinceStartup < at) return null;

            GameItem probe = null;
            Sprite sprite;
            try
            {
                probe = Gsx.Make(target);
                if (probe == null)
                {
                    noPicture.Add(target);
                    return null;
                }
                sprite = (probe as GameItemElement)?.ResolveSpriteByName(probe.spritePath);
            }
            finally
            {
                probe?.Destroy();
            }
            // Sprite not there yet (rebuilt after loading, say): try again later, not every frame.
            if (sprite == null || sprite == RenderHandler.unknownSprite || sprite.texture == null)
            {
                retryAt[target] = Time.realtimeSinceStartup + RETRY_SECONDS;
                return null;
            }
            Entry entry = Build(sprite, ratio);
            if (entry == null)
            {
                noPicture.Add(target);
                return null;
            }
            entries[target] = entry;
            return entry;
        }

        private static Entry Build(Sprite sprite, float ratio)
        {
            // Packed rotated or tight sprites have no plain rectangle in their texture.
            if (sprite.packed && (sprite.packingMode == SpritePackingMode.Tight || sprite.packingRotation != SpritePackingRotation.None)) return null;
            Rect r = sprite.textureRect;
            if (r.width < 1f || r.height < 1f) return null;
            Material material = MaterialFor(sprite.texture);
            if (material == null) return null;

            int grid = UISettings.current != null && UISettings.current.gridSize > 0 ? UISettings.current.gridSize : 16;
            int divide = Math.Max(1, Math.Max(Mathf.CeilToInt(sprite.rect.width / (grid * MAX_W_CELLS)), Mathf.CeilToInt(sprite.rect.height / (grid * MAX_H_CELLS))));

            string name = ASSET_PREFIX + (++count);
            var asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            asset.name = name;
            asset.hideFlags = HideFlags.HideAndDontSave;
            asset.spriteSheet = sprite.texture;
            asset.material = material;
            // Legacy sprite list: UpdateLookupTables turns it into the glyph and character tables (internal setters).
            // TMP draws the sprite as tall as the font's ascent; scale 1/ratio makes it ascent + descent, and the
            // bearing puts its top on the ascent line, so its bottom sits on the descent line.
            asset.spriteInfoList = new List<TMP_Sprite>
            {
                new TMP_Sprite
                {
                    id = 0, name = name, unicode = 0, sprite = sprite, scale = 1f / ratio,
                    x = r.x, y = r.y, width = r.width, height = r.height,
                    xOffset = 0f, yOffset = r.height * ratio, xAdvance = r.width,
                },
            };
            asset.UpdateLookupTables();
            if (asset.spriteCharacterTable.Count == 0)
            {
                UnityEngine.Object.Destroy(asset);
                return null;
            }
            MaterialReferenceManager.AddSpriteAsset(TMP_TextParsingUtilities.GetHashCodeCaseSensitive(name), asset);
            return new Entry { name = name, asset = asset, height = r.height / divide, ratio = ratio };
        }

        /// <summary>One material per texture, copied from TextMeshPro's own sprite material.</summary>
        private static Material MaterialFor(Texture texture)
        {
            if (materials.TryGetValue(texture, out Material known) && known != null) return known;
            Material source = null;
            try { source = TMP_Settings.defaultSpriteAsset != null ? TMP_Settings.defaultSpriteAsset.material : null; }
            catch (Exception) { }
            Material material = null;
            if (source != null) material = new Material(source);
            else
            {
                Shader shader = Shader.Find("TextMeshPro/Sprite");
                if (shader != null) material = new Material(shader);
            }
            if (material == null) return null;
            material.mainTexture = texture;
            material.hideFlags = HideFlags.HideAndDontSave;
            materials[texture] = material;
            return material;
        }
    }
}
