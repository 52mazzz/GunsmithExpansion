using System;
using HarmonyLib;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>
    /// Cosmetic gun finishes. The paint is an innate sprite layer (getItemSpriteModifierForItemFunc, chained after any
    /// other mod's) that recolors the gun's five gunmetal shades; the outline and colored details stay the game's.
    /// The finish id is the item tag TAG: without the mod the tag stays and the gun looks normal again.
    /// </summary>
    internal class Finish : MonoBehaviour
    {
        public const string TAG = "GSX_FINISH";

        private static readonly Color32[] OUTLINES = { Hex(0x292234), Hex(0x493341) };
        private static readonly Color32[] SHADES = { Hex(0x2f2b3a), Hex(0x373541), Hex(0x44464c), Hex(0x5f6868), Hex(0x88948a) };

        internal enum Pattern { Blobs, Stripes, Splinter, Digital, Scales, Gold, Diamond, Pulse, Void }

        internal sealed class Def
        {
            public string id;
            public Pattern pattern;
            public Color32[][] ramps;
            public float[] cuts;
            public int cell, seed;
            public int frames = 1, frameMs;
            public int need, alt, golds;   // sales to make (alt: weapons without wear), or Gold weapons owned
            public bool fresh;             // only sales in New condition count
        }

        // five tones each, dark to light, matching SHADES
        private static readonly Color32[] SAND = Ramp(0x3a3230, 0x4b4038, 0x665646, 0x87775c, 0xb3a381);
        private static readonly Color32[] BLACK = Ramp(0x29262f, 0x2e2b35, 0x36343e, 0x4a4a52, 0x6e7273);
        private static readonly Color32[] BROWN = Ramp(0x30292b, 0x3a2f2e, 0x4d3c34, 0x675140, 0x8c7558);
        private static readonly Color32[] GREEN = Ramp(0x262c28, 0x2c352d, 0x394536, 0x4f5f45, 0x758a63);
        private static readonly Color32[] URBAN = Ramp(0x3d3e45, 0x4b4d54, 0x5f6268, 0x7d8283, 0xa6aca4);
        private static readonly Color32[] CHALK = Ramp(0x4f5157, 0x62656a, 0x7b7f80, 0x9aa09a, 0xc6c9bb);
        private static readonly Color32[] WHITE = Ramp(0x5b5f68, 0x777c83, 0x979c9e, 0xbcc1bd, 0xe6e9df);
        private static readonly Color32[] RED = Ramp(0x3a2430, 0x542a33, 0x7a3236, 0xa44a3c, 0xcf7a55);
        private static readonly Color32[] STEEL = Ramp(0x262f42, 0x2e3c56, 0x3e5374, 0x5f7c9c, 0x9ebdd0);
        private static readonly Color32[] NIGHT = Ramp(0x232838, 0x273456, 0x355271, 0x3e6979, 0x8abfbb);
        private static readonly Color32[] TEAL = Ramp(0x263236, 0x2e4446, 0x3e6979, 0x5f8f8c, 0xa6cfc4);
        private static readonly Color32[] GOLD = Ramp(0x5a3a2a, 0x8a5a2a, 0xc08a30, 0xe8be4a, 0xfff0a0);
        private static readonly Color32[] DIAMOND = Ramp(0x2f4a6e, 0x4f7fae, 0x86b8de, 0xc4e6f6, 0xffffff);
        private static readonly Color32[] VOID = Ramp(0x2c2638, 0x322b42, 0x3b3350, 0x4b4266, 0x6a5c8e);   // darkest above the outline, or the silhouette is lost
        private static readonly Color32[] VEIN = Ramp(0x3c2470, 0x5a2fa0, 0x7e45d0, 0xa874ff, 0xe0c8ff);

        /// <summary>Unlock order: base camos, then the masteries (gold, diamond, then the two animated ones).</summary>
        internal static readonly List<Def> FINISHES = new List<Def>
        {
            new Def { id = "woodland", need = 1, pattern = Pattern.Blobs, ramps = new[] { BLACK, BROWN, GREEN, SAND }, cuts = new[] { 0.38f, 0.52f, 0.66f }, cell = 9, seed = 3 },
            new Def { id = "red_tiger", need = 3, pattern = Pattern.Stripes, ramps = new[] { RED, BLACK } },
            new Def { id = "splinter", need = 1, fresh = true, alt = 4, pattern = Pattern.Splinter, ramps = new[] { URBAN, BLACK, STEEL }, seed = 3 },
            new Def { id = "arctic", need = 5, pattern = Pattern.Digital, ramps = new[] { WHITE, CHALK, URBAN }, cuts = new[] { 0.45f, 0.62f }, cell = 8, seed = 5 },
            new Def { id = "night_digital", need = 3, fresh = true, alt = 7, pattern = Pattern.Digital, ramps = new[] { BLACK, STEEL, NIGHT }, cuts = new[] { 0.45f, 0.62f }, cell = 5, seed = 17 },
            new Def { id = "scales", need = 10, pattern = Pattern.Scales, ramps = new[] { TEAL, BLACK } },
            new Def { id = "gold", pattern = Pattern.Gold, ramps = new[] { GOLD } },
            new Def { id = "diamond", golds = 3, pattern = Pattern.Diamond, ramps = new[] { DIAMOND }, seed = 7 },
            new Def { id = "pulsar", golds = 6, pattern = Pattern.Pulse, ramps = new[] { VOID, VEIN }, frames = 12, frameMs = 70 },
            new Def { id = "void", golds = 10, pattern = Pattern.Void, ramps = new[] { VOID, VEIN }, frames = 12, frameMs = 110 },
        };

        private static readonly Dictionary<int, bool> mostlyMetal = new Dictionary<int, bool>();
        private static readonly Dictionary<string, Sprite[]> painted = new Dictionary<string, Sprite[]>();
        private static readonly HashSet<Sprite> ours = new HashSet<Sprite>();
        private static readonly Dictionary<Sprite, Def> animatedFirst = new Dictionary<Sprite, Def>();
        private static Sprite[] blank;
        private static Finish ticker;
        private static readonly Dictionary<GameItemElement, Sprite[]> playing = new Dictionary<GameItemElement, Sprite[]>();
        private static readonly List<GameItemElement> dead = new List<GameItemElement>();

        private static bool Paintable(GameItem item) => item.IsGameItemType("FIREARM") || item.IsGameItemType("MELEE_WEAPON");

        // ---- menu: right click > Configure (the game's button, shown only for CONFIGURE_TAG items) -----

        private const string WINDOW = "gsx_finish";
        private const int SWATCH = 24;
        private static readonly Dictionary<string, Sprite> swatches = new Dictionary<string, Sprite>();
        private static Sprite preview;

        private static void FitMenu(GameItem gun)
        {
            if (gun.onConfigureSlotItemFunc != null || gun.IsTag("SPRITE_ANIMATION_TAG")) return;
            gun.EnableTag(GeneralHelper.CONFIGURE_TAG, skipValidate: true);
            gun.onConfigureSlotItemFunc = (self, _, _) => Open(self);
        }

        private static void Open(GameItem gun)
        {
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            try
            {
                ui.CloseWindow(WINDOW);
                CustomUIBuilder b = ui.CreateWindow(WINDOW, gun.name, "overlay", null, CustomUIManager.Style.Machinery)
                    .SetSize(480f, 420f).SetDraggable(true).SetCloseOnEscape();
                Sprite view = Preview(gun, out float w, out float h);
                b.AddImage(view, w, h, "view");
                CustomUIElement image = b.Last;
                // checked here, not when the item is made: it reads the sprite back from the GPU
                if (!MostlyMetal(gun))
                {
                    b.AddLabel(Gsx.L("gsx_finish_refused"));
                    b.Center();
                    b.Show();
                    return;
                }
                b.AddLabel(NameOf(IdOf(gun)), "name");
                CustomUIElement label = b.Last;
                string model = gun.identifier;
                int sold = ModHelper.GetModDataInt(Gsx.MOD_ID, SOLD + model), fresh = Fresh(model, gun), golds = GoldCount();
                int reached = devAll ? FINISHES.Count : Reached(model, fresh, golds);
                b.BeginGrid(5, 48f, 48f, 6f);
                for (int i = 0; i < FINISHES.Count; i++)
                {
                    Def def = FINISHES[i];
                    bool open = i < reached;
                    b.AddIconButton(open ? Swatch(def) : Locked(def), 48f, () => { if (open) Pick(gun, def.id, image, label); })
                        .WithTooltip(NameOf(def.id) + (open ? "" : "\n" + Challenge(def, sold, fresh, golds)));
                }
                b.End();
                b.AddButton(NameOf(""), () => Pick(gun, "", image, label));
                b.Center();
                b.Show();
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Finish menu skipped: " + e.Message);
            }
        }

        private static void Pick(GameItem gun, string id, CustomUIElement image, CustomUIElement label)
        {
            if (!(gun is GameItemElement el) || el.IsDestroyed() || !GeneralHelper.IsItemOwned(gun))
            {
                CustomUIManager.Instance?.CloseWindow(WINDOW);
                return;
            }
            AudioManager.Instance?.Play("interface_click");
            Set(gun, id);
            image.SetSprite(Preview(gun, out _, out _));
            label.SetText(NameOf(id));
        }

        private static string NameOf(string id) => Gsx.L("gsx_finish_" + (string.IsNullOrEmpty(id) ? "none" : id));

        /// <summary>The weapon as the menu shows it: its sprite with the finish on top, up to 3x.</summary>
        private static Sprite Preview(GameItem gun, out float w, out float h)
        {
            w = h = 0f;
            Sprite source = Source(gun);
            if (source == null) return null;
            Color32[] px = Pixels(source, out int pw, out int ph);
            if (px == null) return null;
            Color32[] paint = Pixels(Layer(gun)[0], out int lw, out int lh);
            if (paint != null && lw == pw && lh == ph)
                for (int i = 0; i < px.Length; i++)
                    if (paint[i].a > 0) px[i] = paint[i];
            if (preview != null)
            {
                Destroy(preview.texture);
                Destroy(preview);
            }
            var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            preview = Sprite.Create(tex, new Rect(0, 0, pw, ph), new Vector2(0.5f, 0.5f), 100f);
            float scale = Mathf.Min(3f, 420f / pw);
            w = pw * scale;
            h = ph * scale;
            return preview;
        }

        /// <summary>A square chip of the finish, painted like a flat gun side (lit top rows, dark bottom).</summary>
        private static Sprite Swatch(Def def)
        {
            if (swatches.TryGetValue(def.id, out Sprite s)) return s;
            var px = new Color32[SWATCH * SWATCH];
            for (int i = 0; i < px.Length; i++)
            {
                int row = i / SWATCH; // bottom first
                px[i] = SHADES[row < 3 ? 1 : row >= SWATCH - 3 ? 3 : 2];
            }
            var tex = new Texture2D(SWATCH, SWATCH, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            Sprite plain = Sprite.Create(tex, new Rect(0, 0, SWATCH, SWATCH), new Vector2(0.5f, 0.5f), 100f);
            Sprite[] frames = Paint(plain, def);
            Destroy(plain);
            Destroy(tex);
            return swatches[def.id] = frames?[0];
        }

        /// <summary>The chip of a finish not unlocked yet: dark grey.</summary>
        private static Sprite Locked(Def def)
        {
            string key = "locked_" + def.id;
            if (swatches.TryGetValue(key, out Sprite s)) return s;
            Sprite open = Swatch(def);
            if (open == null) return null;
            Color32[] px = open.texture.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)(Lum(px[i]) / 25);
                px[i] = new Color32(v, v, (byte)(v + 6), 255);
            }
            var tex = new Texture2D(SWATCH, SWATCH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return swatches[key] = Sprite.Create(tex, new Rect(0, 0, SWATCH, SWATCH), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---- challenges: selling a model unlocks its finishes in order (camos, Gold, then the masteries) -----

        private const string SOLD = "finish_sold_", SOLD_NEW = "finish_new_";
        private const int GOLD_AT = 6;   // index of Gold, after the six camos
        internal static bool devAll;   // F9: every finish offered, not saved

        public static void Register()
        {
            ModHook.OnGameLoadedLate += RestoreMenuTags;
        }

        public static void Unregister()
        {
            ModHook.OnGameLoadedLate -= RestoreMenuTags;
            End();
        }

        /// <summary>DecodeNodesInternal overwrites itemState with the save's, clearing CONFIGURE_TAG added at creation on pre-3.0 guns.</summary>
        private static void RestoreMenuTags()
        {
            try
            {
                EmporiumEntry store = EmporiumEntry.Instance;
                if (store == null) return;
                foreach (GameItem item in store.GetAllItems())
                {
                    if (item != null && Paintable(item) && item.onConfigureSlotItemFunc != null
                        && !item.IsTag("SPRITE_ANIMATION_TAG") && !item.IsTag(GeneralHelper.CONFIGURE_TAG))
                    {
                        item.EnableTag(GeneralHelper.CONFIGURE_TAG, skipValidate: true);
                    }
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Finish (restore configure menu): " + e);
            }
        }

        /// <summary>Wires the client at the counter right before a sale, so clients added during the day count too
        /// (onItemBought: the client buys; onItemSold is the client selling to us).</summary>
        internal static void Wire(StoreClient c)
        {
            if (c == null || c.identifier == "businessPermitOfficial") return;
            c.onItemBought -= OnSold;
            c.onItemBought += OnSold;
        }

        internal static void OnSold(GameItem item, int cost)
        {
            try
            {
                if (item == null || cost <= 0 || !Paintable(item) || item.IsTag("SPRITE_ANIMATION_TAG") || !MostlyMetal(item)) return;
                string model = item.identifier;
                int golds = GoldCount(), before = Reached(model, Fresh(model, item), golds);
                Add(SOLD + model, 1);
                if (HasWear(item)) Add(SOLD_NEW + model, GunFrameHelper.GetCondition(item) == ItemFeatureList.EquipmentCondition.New ? 1 : 0);
                else ModHelper.SetModDataInt(Gsx.MOD_ID, SOLD_NEW + model, -1);   // clears a counter written by older versions
                int now = GoldCount(), after = Reached(model, Fresh(model, item), now);
                string name = item.GetDisplayName();
                for (int i = before; i < after; i++)
                    if (!Crossed(FINISHES[i], golds, now)) Notify(FINISHES[i], name);
                foreach (Def d in FINISHES)
                    if (Crossed(d, golds, now)) Notify(d, Gsx.L("gsx_finish_every_gold"));
            }
            catch (Exception e) { PatchGuard.Fail("Finish.OnSold", e); }
        }

        /// <summary>A mastery reached by every Gold weapon at once: one notice for all.</summary>
        private static bool Crossed(Def d, int before, int now) => d.golds > before && d.golds <= now;

        private static void Add(string key, int n) => ModHelper.SetModDataInt(Gsx.MOD_ID, key, ModHelper.GetModDataInt(Gsx.MOD_ID, key) + n);

        /// <summary>Can reach New. Printed blades get a condition too, but never New.</summary>
        private static bool HasWear(GameItem item) =>
            !item.IsGameItemType("MELEE_WEAPON") && item.FindItemFeatureByCategory("CATEGORY_EQUIPMENT_CONDITION") != null;

        /// <summary>New-condition sales, or -1 for a weapon without wear (blades: every sale counts).</summary>
        private static int Fresh(string model, GameItem item) =>
            HasWear(item) ? Math.Max(0, ModHelper.GetModDataInt(Gsx.MOD_ID, SOLD_NEW + model)) : -1;

        /// <summary>How many finishes, in order, a model has unlocked (each needs the one before).</summary>
        private static int Reached(string model, int fresh, int golds)
        {
            int sold = ModHelper.GetModDataInt(Gsx.MOD_ID, SOLD + model);
            for (int i = 0; i < FINISHES.Count; i++)
            {
                Goal(FINISHES[i], sold, fresh, golds, out int have, out int need);
                if (have < need) return i;
            }
            return FINISHES.Count;
        }

        private static void Goal(Def d, int sold, int fresh, int golds, out int have, out int need)
        {
            bool byNew = d.fresh && fresh >= 0;
            have = d.golds > 0 ? golds : byNew ? fresh : sold;
            need = d.golds > 0 ? d.golds : d.fresh && !byNew ? d.alt : d.need;
        }

        /// <summary>Models with Gold. The New counter is written on every sale of a weapon with wear, so its absence means none.</summary>
        private static int GoldCount()
        {
            int n = 0;
            foreach (string key in ModHelper.GetModDataKeys(Gsx.MOD_ID))
            {
                if (!key.StartsWith(SOLD, StringComparison.Ordinal)) continue;
                string model = key.Substring(SOLD.Length);
                if (Reached(model, ModHelper.GetModDataInt(Gsx.MOD_ID, SOLD_NEW + model, -1), 0) > GOLD_AT) n++;
            }
            return n;
        }

        private static string Challenge(Def d, int sold, int fresh, int golds)
        {
            Goal(d, sold, fresh, golds, out int have, out int need);
            string key = d.golds > 0 ? "gsx_finish_golds" : need == 0 ? "gsx_finish_camos" : d.fresh && fresh >= 0 ? "gsx_finish_sell_new" : "gsx_finish_sell";
            return Gsx.L(key, need, Math.Min(have, need), LocHelper.GetLocalizedMechanic("mech_condition_equip_new"));   // the game's own word
        }

        // ---- unlock notice: slides down from the top, holds, slides back --------------------------

        private const string NOTICE = "gsx_finish_notice";
        private const float NOTICE_W = 380f, NOTICE_H = 136f, NOTICE_TIME = 3.5f, SLIDE = 0.25f;
        private static readonly Color FLASH = new Color(1f, 0.85f, 0.35f);
        private static readonly Queue<KeyValuePair<Def, string>> notices = new Queue<KeyValuePair<Def, string>>();
        private static CustomUIWindow notice;
        private static TextMeshProUGUI noticeTitle;
        private static float noticeAt, noticeRest;

        internal static void Notify(Def def, string line)
        {
            if (!Settings.FinishNotice) return;
            notices.Enqueue(new KeyValuePair<Def, string>(def, line));
            StartTicker();
        }

        private static void ShowNotices()
        {
            if (notice != null && notice.IsAlive)
            {
                float e = Time.unscaledTime - noticeAt;
                if (e < NOTICE_TIME)
                {
                    float up = Mathf.Clamp01(Mathf.Max(1f - e / SLIDE, (e - NOTICE_TIME + SLIDE) / SLIDE));
                    notice.SetPosition(new Vector2(0f, noticeRest + up * (NOTICE_H + 24f)));
                    if (noticeTitle != null) noticeTitle.color = Color.Lerp(FLASH, Color.white, e / 0.8f);
                    return;
                }
                notice.Close();
            }
            notice = null;
            if (notices.Count == 0)
            {
                burstPinged = false;
                return;
            }
            KeyValuePair<Def, string> n = notices.Dequeue();
            CustomUIManager ui = CustomUIManager.Instance;
            if (ui == null) return;
            try
            {
                CustomUIBuilder b = ui.CreateWindow(NOTICE, Gsx.L("gsx_finish_unlocked"), "overlay", null, CustomUIManager.Style.Machinery).SetSize(NOTICE_W, NOTICE_H);
                b.BeginRow(10f, TextAnchor.MiddleLeft);
                b.AddImage(Swatch(n.Key), 48f, 48f);
                b.BeginColumn(2f);
                b.AddHeader(NameOf(n.Key.id));
                b.AddLabel(n.Value);
                b.End();
                b.End();
                notice = b.Show();
                notice.frame?.closeButton?.gameObject.SetActive(false);   // a notice, not a window to close
                noticeTitle = notice.frame?.titleText;
                RectTransform root = ui.GetLayerRoot("overlay");
                noticeRest = (root != null ? root.rect.height / 2f : 300f) - NOTICE_H / 2f - 16f;
                noticeAt = Time.unscaledTime;
                notice.SetPosition(new Vector2(0f, noticeRest + NOTICE_H + 24f));
                if (!burstPinged && Time.unscaledTime - lastPingAt >= 4f)
                {
                    burstPinged = true;
                    lastPingAt = Time.unscaledTime;
                    AudioManager.Instance?.Play2("PING_SONAR");    // C4 held under a C5 ping
                    AudioManager.Instance?.Play3("PING_SONAR2");
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Finish notice skipped: " + e.Message);
                notice = null;
            }
        }

        // ---- the layer -----------------------------------------------------------------------------

        /// <summary>Hooks a gun's or melee weapon's paint layer. Called for every created item (saves included).</summary>
        public static void Fit(GameItem gun)
        {
            if (!Paintable(gun)) return;
            Func<GameItem, List<ItemSpriteModifier>> previous = gun.getItemSpriteModifierForItemFunc;
            gun.getItemSpriteModifierForItemFunc = self =>
            {
                var list = new List<ItemSpriteModifier>();
                List<ItemSpriteModifier> before = previous?.Invoke(self);
                if (before != null) list.AddRange(before);
                try
                {
                    // always a layer, blank when unpainted: its node is then made on the first Validate, before the attachments'
                    Sprite[] frames = Layer(self);
                    list.Add(new ItemSpriteModifier(frames[0], Vector2.zero));
                    if (self is GameItemElement el)
                    {
                        Lower(el.rotator, el.background);
                        Lower(el.fakeRotator, el.fakeBackground);
                        Play(el, frames);
                    }
                }
                catch (Exception e)
                {
                    Gsx.Log.Warning("Finish layer skipped: " + e.Message);
                }
                return list;
            };
            FitMenu(gun);
        }

        public static void Set(GameItem gun, string id) => gun.ModifyTag(TAG, state => state.Enable().SetString(id ?? ""));

        private static string IdOf(GameItem gun) => gun.IsTag(TAG) ? gun.GetTagReadonly(TAG).GetString() : null;

        private static Sprite[] Layer(GameItem gun)
        {
            string id = IdOf(gun);
            Def def = string.IsNullOrEmpty(id) || gun.IsTag("SPRITE_ANIMATION_TAG") ? null : FINISHES.Find(d => d.id == id);
            Sprite source = def == null ? null : Source(gun);
            if (source == null || !MostlyMetal(gun)) return Blank();
            string key = source.GetInstanceID() + "|" + id;
            if (!painted.TryGetValue(key, out Sprite[] frames))
            {
                frames = Paint(source, def) ?? Blank();
                painted[key] = frames;
                ours.UnionWith(frames);
                if (frames.Length > 1) animatedFirst[frames[0]] = def;
            }
            return frames;
        }

        private static Sprite Source(GameItem item)
        {
            Sprite s = (item as GameItemElement)?.ResolveSpriteByName(item.spritePath);
            return s == RenderHandler.unknownSprite ? null : s;
        }

        /// <summary>Most of the drawn weapon is metal: a gilded gun or a red crowbar would only get a few painted parts.</summary>
        private static bool MostlyMetal(GameItem item)
        {
            Sprite source = Source(item);
            if (source == null) return false;
            int key = source.GetInstanceID();
            if (mostlyMetal.TryGetValue(key, out bool ok)) return ok;
            Color32[] px = Pixels(source, out _, out _);
            int body = 0, metal = 0;
            if (px != null)
                foreach (Color32 c in px)
                {
                    if (c.a <= 128 || IsOutline(c)) continue;
                    body++;
                    if (IsMetal(c)) metal++;
                }
            return mostlyMetal[key] = metal * 2 >= body && metal > 0;
        }

        private static Sprite[] Blank()
        {
            if (blank != null) return blank;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels32(new[] { new Color32(0, 0, 0, 0) });
            tex.Apply(false, false);
            blank = new[] { Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0f, 1f), 100f) };
            ours.Add(blank[0]);
            return blank;
        }

        /// <summary>Puts our layer right above the gun's own sprite, under the attachments the game may have drawn first.</summary>
        private static void Lower(TreeNodeRender rotator, TreeNodeRender background)
        {
            if (rotator == null || background == null || background.rectTransform.parent != rotator.rectTransform) return;
            Transform parent = rotator.rectTransform;
            int at = background.rectTransform.GetSiblingIndex() + 1;
            for (int i = at; i < parent.childCount; i++)
            {
                Image image = parent.GetChild(i).GetComponent<Image>();
                if (image == null || !ours.Contains(image.sprite)) continue;
                if (i != at) parent.GetChild(i).SetSiblingIndex(at);
                return;
            }
        }

        // ---- animation (like the game's SpriteAnimationHelper, but on our own layer) ---------------

        private static void Play(GameItemElement el, Sprite[] frames)
        {
            if (frames.Length < 2)
            {
                playing.Remove(el);
                return;
            }
            playing[el] = frames;
            StartTicker();
        }

        private static void StartTicker()
        {
            if (ticker != null) return;
            var go = new GameObject("gsx_finish");
            DontDestroyOnLoad(go);
            ticker = go.AddComponent<Finish>();
        }

        private static float lastPingAt = -99f;
        private static bool burstPinged;

        private static void End()
        {
            playing.Clear();
            notices.Clear();
            burstPinged = false;
            lastPingAt = -99f;
            if (notice != null && notice.IsAlive) notice.Close();
            notice = null;
            if (ticker != null) Destroy(ticker.gameObject);
            ticker = null;
        }

        private void Update()
        {
            if (notices.Count == 0 && notice == null && playing.Count == 0) return;
            ShowNotices();
            if (playing.Count == 0) return;
            double ms = Time.unscaledTimeAsDouble * 1000.0;
            foreach (KeyValuePair<GameItemElement, Sprite[]> p in playing)
            {
                GameItemElement el = p.Key;
                if (el.IsDestroyed() || el.handler == null)
                {
                    dead.Add(el);
                    continue;
                }
                if (!el.handler.gameObject.activeInHierarchy) continue;
                Sprite[] frames = p.Value;
                Sprite frame = frames[(int)(ms / animatedFirst[frames[0]].frameMs) % frames.Length];
                foreach (TreeNodeRender node in el.GetActiveInnateSpriteMods())
                    if (node.image.sprite != frame && Array.IndexOf(frames, node.image.sprite) >= 0) node.image.sprite = frame;
            }
            foreach (GameItemElement el in dead) playing.Remove(el);
            dead.Clear();
        }

        // ---- painting ------------------------------------------------------------------------------

        private static Sprite[] Paint(Sprite source, Def def)
        {
            Color32[] px = Pixels(source, out int w, out int h);
            if (px == null) return null;
            // shade per pixel (-1: not paint), rows from the top
            var shade = new int[w * h];
            Dictionary<int, int> tones = Tones(px);
            int left = w, right = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[(h - 1 - y) * w + x];
                    int s = c.a > 128 && tones.TryGetValue(Key(c), out int v) ? v : -1;
                    shade[y * w + x] = s;
                    if (s < 0) continue;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
            if (right < 0) return null;
            var frames = new Sprite[def.frames];
            Vector2 pivot = new Vector2(source.pivot.x / source.rect.width, source.pivot.y / source.rect.height);
            for (int f = 0; f < def.frames; f++)
            {
                float t = f / (float)def.frames;
                int[] label = Labels(def, shade, w, h, t);
                var outPx = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (shade[y * w + x] >= 0) outPx[(h - 1 - y) * w + x] = Tone(def, shade, label, w, h, x, y, t, left, right);
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(outPx);
                tex.Apply(false, false); // kept readable: the layer's image uses alphaHitTestMinimumThreshold
                frames[f] = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, source.pixelsPerUnit);
                frames[f].name = source.name + "_" + def.id + "_" + f;
            }
            return frames;
        }

        /// <summary>The sprite's pixels (bottom row first). The game's atlases are not readable: read back from the GPU.</summary>
        private static Color32[] Pixels(Sprite s, out int w, out int h)
        {
            w = (int)s.rect.width;
            h = (int)s.rect.height;
            Rect r = s.textureRect;
            Vector2 offset = s.textureRectOffset;
            Texture2D src = s.texture;
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.SetPixels32(new Color32[w * h]);
                tex.ReadPixels(r, (int)offset.x, (int)offset.y);
                tex.Apply();
                Color32[] px = tex.GetPixels32();
                UnityEngine.Object.Destroy(tex);
                return px;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>Shade 0-4 of each metal colour of the sprite (low saturation, not the outline): spread by brightness when
        /// it has five or more, else the game's nearest grey. Coloured parts (grips, lights, circuits) keep their colour.</summary>
        private static Dictionary<int, int> Tones(Color32[] px)
        {
            var metal = new List<Color32>();
            var seen = new HashSet<int>();
            foreach (Color32 c in px)
                if (c.a > 128 && IsMetal(c) && seen.Add(Key(c))) metal.Add(c);
            metal.Sort((a, b) => Lum(a).CompareTo(Lum(b)));
            var tones = new Dictionary<int, int>();
            for (int i = 0; i < metal.Count; i++)
                tones[Key(metal[i])] = metal.Count >= SHADES.Length ? Mathf.RoundToInt(i * 4f / (metal.Count - 1)) : Nearest(metal[i]);
            return tones;
        }

        private static bool IsMetal(Color32 c)
        {
            if (IsOutline(c)) return false;
            int max = Math.Max(c.r, Math.Max(c.g, c.b)), min = Math.Min(c.r, Math.Min(c.g, c.b));
            return (max - min) * 10 < max * 3;
        }

        private static bool IsOutline(Color32 c)
        {
            foreach (Color32 o in OUTLINES)
                if (Math.Abs(c.r - o.r) + Math.Abs(c.g - o.g) + Math.Abs(c.b - o.b) <= 6) return true;
            return false;
        }

        private static int Nearest(Color32 c)
        {
            int best = 0;
            for (int i = 1; i < SHADES.Length; i++)
                if (Math.Abs(Lum(SHADES[i]) - Lum(c)) < Math.Abs(Lum(SHADES[best]) - Lum(c))) best = i;
            return best;
        }

        private static int Lum(Color32 c) => c.r * 3 + c.g * 6 + c.b;

        private static int Key(Color32 c) => c.r << 16 | c.g << 8 | c.b;

        /// <summary>Which ramp each paint pixel takes.</summary>
        private static int[] Labels(Def def, int[] shade, int w, int h, float t)
        {
            var label = new int[w * h];
            float veinAt = 0.5f + 0.05f * Mathf.Sin(2f * Mathf.PI * t);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (shade[y * w + x] < 0) continue;
                    int l;
                    switch (def.pattern)
                    {
                        case Pattern.Blobs: l = Band(Fbm(x, y, def.cell, def.seed), def.cuts); break;
                        case Pattern.Stripes: l = Mathf.Sin(x * 0.55f + y * 0.30f + Fbm(x, y, 7, 9) * 5f) > 0.55f ? 1 : 0; break;
                        case Pattern.Splinter: l = (int)(Rnd(Floor(x + 2 * y, 9), Floor(x - y, 8), def.seed) * 3); break;
                        case Pattern.Digital: l = Band(Fbm(x / 2 * 2, y / 2 * 2, def.cell, def.seed), def.cuts); break;
                        case Pattern.Scales: l = Scale(x, y) > 0.8f ? 1 : 0; break;
                        case Pattern.Void: l = Mathf.Abs(Fbm(x, y, 12, 13) - veinAt) < 0.028f ? 1 : 0; break;
                        default: l = 0; break;
                    }
                    label[y * w + x] = l;
                }
            if (def.pattern != Pattern.Scales && def.ramps.Length > 1) Cleanup(label, shade, w, h);
            return label;
        }

        /// <summary>The color of one paint pixel.</summary>
        private static Color32 Tone(Def def, int[] shade, int[] label, int w, int h, int x, int y, float t, int left, int right)
        {
            int i = y * w + x, s = shade[i];
            switch (def.pattern)
            {
                case Pattern.Gold: // diagonal glints on the lit faces
                    return def.ramps[0][s == 3 && (x + y) % 11 < 2 ? 4 : s];
                case Pattern.Diamond: // facets: each one shifts the light by a step
                    return def.ramps[0][Mathf.Clamp(s + (int)(Rnd(Floor(x + 2 * y, 8), Floor(x - 2 * y, 8), def.seed) * 3) - 1, 0, 4)];
                case Pattern.Pulse: // dim glowing edges; an energy front runs from the stock to the muzzle
                    if (!Edge(shade, w, h, x, y)) return def.ramps[0][s];
                    float d = left - 8 + t * (right - left + 16) - x;
                    int k = d < 0 ? 0 : d < 2 ? 3 : d < 6 ? 2 : d < 12 ? 1 : 0;
                    return def.ramps[1][k == 0 ? 0 : Math.Min(4, Math.Max(s, 1) + k - 1)];
                case Pattern.Void: // drifting veins and twinkling stars
                    if (label[i] == 1) return def.ramps[1][Math.Min(4, s + 1)];
                    if (Star(x, y, t) > 0.5f) return def.ramps[1][4];
                    foreach (int n in Neighbours(w, h, x, y))
                        if (shade[n] >= 0 && label[n] == 0 && Star(n % w, n / w, t) > 0.85f) return def.ramps[1][2];
                    return def.ramps[0][s];
                default:
                    return def.ramps[label[i]][s];
            }
        }

        private static float Star(int x, int y, float t) =>
            Rnd(x, y, 2) < 0.012f ? Mathf.Sin(2f * Mathf.PI * (t + Rnd(x, y, 4))) : -1f;

        private static bool Edge(int[] shade, int w, int h, int x, int y)
        {
            int n = 0;
            foreach (int j in Neighbours(w, h, x, y))
                if (shade[j] >= 0) n++;
            return n < 4;
        }

        private static IEnumerable<int> Neighbours(int w, int h, int x, int y)
        {
            int i = y * w + x;
            if (x > 0) yield return i - 1;
            if (x < w - 1) yield return i + 1;
            if (y > 0) yield return i - w;
            if (y < h - 1) yield return i + w;
        }

        /// <summary>Scales: staggered half-circles, 0 at a scale's center, above 0.8 on its rim.</summary>
        private static float Scale(int x, int y)
        {
            const int W = 6, H = 4;
            int j = y / H, off = j % 2 == 1 ? W / 2 : 0, i = (x + off) / W;
            float cx = i * W - off + W / 2f, cy = j * H;
            return Mathf.Sqrt(Sq((x - cx) / (W / 2f)) + Sq((y - cy) / H));
        }

        /// <summary>No lone pixel: one without a same-label neighbour takes its neighbours' most common label.</summary>
        private static void Cleanup(int[] label, int[] shade, int w, int h)
        {
            var count = new int[8];
            for (int pass = 0; pass < 3; pass++)
            {
                var copy = (int[])label.Clone();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (shade[i] < 0) continue;
                        Array.Clear(count, 0, count.Length);
                        bool alone = true, any = false;
                        foreach (int n in Neighbours(w, h, x, y))
                        {
                            if (shade[n] < 0) continue;
                            any = true;
                            count[copy[n]]++;
                            if (copy[n] == copy[i]) alone = false;
                        }
                        if (!any || !alone) continue;
                        int best = 0;
                        for (int k = 1; k < count.Length; k++) if (count[k] > count[best]) best = k;
                        label[i] = best;
                    }
            }
        }

        private static int Band(float v, float[] cuts)
        {
            int n = 0;
            foreach (float c in cuts) if (v > c) n++;
            return n;
        }

        private static int Floor(int v, int cell) => Mathf.FloorToInt(v / (float)cell);

        private static float Sq(float v) => v * v;

        private static float Rnd(int i, int j, int seed)
        {
            unchecked
            {
                uint h = (uint)(i * 73856093 ^ j * 19349663 ^ seed * 83492791);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xffffff) / 16777216f;
            }
        }

        private static float Noise(int x, int y, int cell, int seed)
        {
            int i = x / cell, j = y / cell;
            float fx = (x % cell) / (float)cell, fy = (y % cell) / (float)cell;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            float a = Mathf.Lerp(Rnd(i, j, seed), Rnd(i + 1, j, seed), fx);
            float b = Mathf.Lerp(Rnd(i, j + 1, seed), Rnd(i + 1, j + 1, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        private static float Fbm(int x, int y, int cell, int seed) => 0.65f * Noise(x, y, cell, seed) + 0.35f * Noise(x, y, Math.Max(2, cell / 2), seed + 7);

        private static Color32[] Ramp(params int[] hex) => Array.ConvertAll(hex, Hex);

        private static Color32 Hex(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
    }

    /// <summary>No ModHook for sales: wire the client at the counter before the game calls its onItemBought.</summary>
    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SellItem))]
    internal static class FinishSalePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FinishSalePatch));

        private static void Prefix()
        {
            try { Finish.Wire(PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint()); }
            catch (Exception e) { PatchGuard.Fail(nameof(FinishSalePatch), e); }
        }
    }

    /// <summary>A delivered gun order pays with ModCash and destroys the gun, without onItemBought: count it here.
    /// Service orders are the client's own gun, not a sale.</summary>
    [HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.OnOfferAcceptClick))]
    internal static class FinishOrderPatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(FinishOrderPatch));

        [HarmonyPriority(Priority.Last)]
        private static void Prefix(bool __runOriginal)
        {
            if (!__runOriginal) return;   // another mod's prefix stopped the delivery
            try
            {
                StoreClient c = PlayerStore.Instance?.currentClientInstance?.GetClientBlueprint();
                GunOrderData order = c?.gunOrderData;
                if (order == null || c.clientIntent != StoreClient.ClientIntent.GUNSMITH || c.isBusinessComplete
                    || order.isServiceOrder || !order.IsAccepted() || NegociationUIManager.IsTradeLocked()) return;
                GameItem gun = GunOrderData.ResolveOrderGun();
                if (gun != null) Finish.OnSold(gun, order.GetCreditReward(gun));   // paid in goods too
            }
            catch (Exception e) { PatchGuard.Fail(nameof(FinishOrderPatch), e); }
        }
    }
}
