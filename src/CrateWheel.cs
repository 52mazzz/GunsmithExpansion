using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>
    /// Collector's crate opening: a reel of the crate's possible weapons slows down under a marker and stops on the one
    /// inside. A window of the game's mod UI (CustomUIManager) over a dark shade. The contents are already placed when
    /// it opens (Crates.Open), so closing it early (Escape) loses nothing.
    /// </summary>
    internal class CrateWheel : MonoBehaviour
    {
        private const string WINDOW = "gsx_crate_wheel";
        private const float PIXEL = 2f;                               // UI units per game pixel (as Guide.PIXEL)
        private const float CELL_W = 152f * PIXEL, CELL_H = 68f * PIXEL, GAP = 6f, STEP = CELL_W + GAP;
        private const float VIEW_W = 3.2f * STEP, VIEW_H = CELL_H + 40f, BAR = 6f;   // room for the landed cell to grow
        private const int CELLS = 46, WIN = 40, START = 2;            // the reel: 38 weapons go by before the one inside
        private const float SECONDS = 6.5f, TICK_GAP = 0.03f, STOP_LEFT = 2f;   // lands once less than a game pixel is left
        private const int TENSE = 6;                                  // the last ticks climb in pitch (+6% a cell)

        // game sounds by dictionary id (AudioDirectory) plus two scene clips: REGISTER (cash register), COIN (feature reveal)
        private const string TICK = "click_vintage", LAND = "pistol_select", SELECT = "select", THUD = "OPEN_CASE_PLASTIC",
            NOTE = "PING_SONAR2", HUM = "PING_SONAR", BOOM = "grenade_explosion", REGISTER = "register", COIN = "coin";
        private const float M3 = 1.2599f, P5 = 1.4983f;               // NOTE is a C5, HUM a C4: pitched to a C major chord

        // landing sounds by tier: (delay, sound, pitch, volume), mixed offline from the game's clips; SELECT = weapon's own
        private static readonly (float at, string id, float pitch, float volume)[][] LAND_CUES =
        {
            new[] { (0f, SELECT, 1f, 0.7f), (0f, THUD, 1f, 0.55f), (0.08f, NOTE, 1f, 0.5f) },
            new[] { (0f, SELECT, 1f, 0.7f), (0f, THUD, 1f, 0.55f), (0f, COIN, 1f, 0.51f), (0f, REGISTER, 1f, 0.7f),
                (0.08f, NOTE, 1f, 0.55f), (0.17f, NOTE, M3, 0.6f), (0.26f, NOTE, P5, 0.65f), (0.26f, HUM, 1f, 0.45f) },
            new[] { (0f, BOOM, 0.7f, 0.3f), (0f, SELECT, 1f, 0.7f), (0f, THUD, 1f, 0.55f), (0f, COIN, 1f, 0.51f), (0f, REGISTER, 1f, 0.7f),
                (0.08f, NOTE, 1f, 0.55f), (0.16f, NOTE, M3, 0.6f), (0.24f, NOTE, P5, 0.65f), (0.32f, NOTE, 2f, 0.7f),
                (0.32f, HUM, 1f, 0.5f), (0.32f, HUM, 2f, 0.35f), (0.5f, NOTE, 2f * M3, 0.4f), (0.58f, NOTE, 2f * P5, 0.35f) },
        };

        // the landing, by tier (common / gold / red): how much the cell grows, the flash, the shake, the sparks
        private static readonly float[] POP = { 0.12f, 0.2f, 0.28f }, FLASH = { 0.3f, 0.55f, 0.85f }, SHAKE = { 0f, 3f, 7f };
        private static readonly int[] SPARKS = { 18, 34, 60 }, RAYS = { 0, 6, 10 };
        private const float OK_DELAY = 0.7f, GRAVITY = 900f;

        // colors of the game's items: the cell, its bottom bar, the bar once landed (common / gold / red)
        private static readonly Color VIEW_BG = Hex("292234"), MARKER = Hex("e0d09b");
        private static readonly Color[] CELL_BG = { Hex("2f2b3a"), Hex("413f2d"), Hex("4a2f38") };
        private static readonly Color[] CELL_BAR = { Hex("79746e"), Hex("ba8953"), Hex("9c3738") };
        private static readonly Color[] CELL_LIT = { Hex("c4c4b0"), Hex("e0d09b"), Hex("e8cad0") };

        private RectTransform strip, winCell, rays, root;
        private Image winBg, winBar, marker, flash, glow;
        private Image[] rayImages = new Image[0];
        private int tier;
        private float startX, endX, distance, time, lastTick = -1f, landTime;
        private int lastCell = int.MinValue;
        private readonly float[] cellX = new float[CELLS], cellW = new float[CELLS];   // left edge and width of each cell

        private int CellAt(float v)
        {
            if (v < cellX[0] - GAP / 2f) return -1;
            for (int i = 0; i < CELLS; i++)
                if (v < cellX[i] + cellW[i] + GAP / 2f) return i;
            return CELLS;
        }
        private bool landed, okShown, shaken;
        private Vector2 rootPos;
        private CustomUIElement result, ok;
        private string resultText, landSound;
        private GameObject shade;
        private System.Action place;
        private readonly List<Spark> sparks = new List<Spark>();

        private class Spark
        {
            public RectTransform rect;
            public Image image;
            public Vector2 velocity;
            public float life, age;
        }

        /// <summary>Shows the reel for an opened collector's crate; loot[0] is the weapon it stops on. Failures skip the show.</summary>
        public static void Show(List<GameItem> loot, IList<(string id, int weight)> reel, string odds, System.Action place)
        {
            GameObject shadeMade = null;
            CrateWheel made = null;
            try
            {
                CustomUIManager ui = CustomUIManager.Instance;
                if (ui == null || loot == null || loot.Count == 0 || loot[0] == null) return;
                Sprite won = SpriteOf(loot[0]);
                var sprites = new Dictionary<string, Sprite>();
                var table = new List<(string, int)>();
                foreach ((string id, int weight) in reel)
                {
                    if (!sprites.ContainsKey(id))
                    {
                        GameItem probe = Gsx.Make(id);
                        sprites[id] = SpriteOf(probe);
                        probe?.Destroy();
                    }
                    if (sprites[id] != null) table.Add((id, weight));
                }
                if (won == null || table.Count == 0) return;

                CustomUIBuilder b = ui.CreateWindow(WINDOW, Gsx.L(Crates.COLLECTOR + "_name"), "overlay", null, CustomUIManager.Style.Machinery)
                    .SetSize(VIEW_W + 48f, VIEW_H + 280f)
                    .SetCloseOnEscape();
                b.AddLabel(string.IsNullOrEmpty(odds) ? " " : odds, "odds");
                CustomUIElement oddsLabel = b.Last;
                b.AddImage((Sprite)null, VIEW_W, VIEW_H, "reel");
                CustomUIElement view = b.Last;
                b.AddLabel(" ", "result");
                CustomUIElement result = b.Last;
                b.AddButton(LocHelper.GetLocalizedMainMenu("confirm"), () => ui.CloseWindow(WINDOW), "ok");
                CustomUIElement ok = b.Last;
                b.Center();
                CustomUIWindow w = b.Show();

                shadeMade = new GameObject("GsxCrateWheelShade", typeof(RectTransform));
                shadeMade.transform.SetParent(w.root.transform.parent, false);
                RectTransform sr = (RectTransform)shadeMade.transform;
                sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f);
                sr.sizeDelta = new Vector2(10000f, 10000f);
                Image si = shadeMade.AddComponent<Image>();
                si.color = new Color(0f, 0f, 0f, 0.8f);
                si.raycastTarget = true;
                shadeMade.transform.SetSiblingIndex(w.root.transform.GetSiblingIndex());

                CrateWheel wheel = w.root.AddComponent<CrateWheel>();
                wheel.place = place;
                made = wheel;
                wheel.shade = shadeMade;
                shadeMade = null;
                wheel.root = (RectTransform)w.root.transform;
                wheel.result = result;
                wheel.ok = ok;
                oddsLabel.SetPreferredSize(VIEW_W, 40f);
                if (oddsLabel.text != null)
                {
                    oddsLabel.text.alignment = TextAlignmentOptions.Center;
                    oddsLabel.text.color = MARKER;
                }
                wheel.resultText = ResultText(loot);
                wheel.landSound = loot[0].soundSelect;
                wheel.Build(view, table, sprites, loot[0].identifier, won);
            }
            catch (System.Exception e)
            {
                if (shadeMade != null) Destroy(shadeMade);
                Gsx.Log.Warning("Collector's crate reel skipped: " + e.Message);
                CustomUIManager.Instance?.CloseWindow(WINDOW);
                made?.Place();
            }
            finally
            {
                if (made == null) place?.Invoke();   // no reel: the contents still go to the store (idempotent otherwise)
            }
        }

        private void Place()
        {
            System.Action p = place;
            place = null;
            try { p?.Invoke(); }
            catch (System.Exception e) { Gsx.Log.Warning("Collector's crate: placing the contents failed: " + e.Message); }
        }

        private void Build(CustomUIElement view, List<(string, int)> table, Dictionary<string, Sprite> sprites, string wonId, Sprite won)
        {
            view.image.color = VIEW_BG;
            view.image.raycastTarget = false;
            RectTransform viewRect = view.Rect;
            viewRect.gameObject.AddComponent<RectMask2D>();
            result.SetPreferredSize(VIEW_W, 120f);   // tier, weapon, attachments, next Malorian odds
            if (result.text != null)
            {
                result.text.alignment = TextAlignmentOptions.Center;
                result.text.fontStyle = FontStyles.Bold;
            }
            ok.SetVisible(false);

            // the weapons going by; just past the one inside, sometimes a rare one (missed by a cell)
            var ids = new string[CELLS];
            for (int i = 0; i < CELLS; i++) ids[i] = Gsx.Pick(table);
            ids[WIN] = wonId;
            if (Tier(wonId) < 2 && RNG.Roll(50))
            {
                string rare = RNG.Roll(50) ? Guns.MALORIAN : Crucible.ID;
                if (sprites.TryGetValue(rare, out Sprite rs) && rs != null) ids[WIN + 1] = rare;
            }

            // each cell keeps the art at PIXEL units per pixel: a longer weapon (the Crucible, 224 px) gets a wider cell
            var cellSprite = new Sprite[CELLS];
            for (int i = 0; i < CELLS; i++)
            {
                cellSprite[i] = i == WIN ? won : sprites[ids[i]];
                cellW[i] = Mathf.Max(CELL_W, cellSprite[i].rect.width * PIXEL + 16f);
                cellX[i] = i == 0 ? 0f : cellX[i - 1] + cellW[i - 1] + GAP;
            }

            strip = NewRect("GsxReelStrip", viewRect);
            strip.anchorMin = strip.anchorMax = new Vector2(0.5f, 0.5f);   // x = 0 is the marker, whatever the view's width
            strip.pivot = new Vector2(0f, 0.5f);
            strip.sizeDelta = new Vector2(cellX[CELLS - 1] + cellW[CELLS - 1], CELL_H);
            for (int i = 0; i < CELLS; i++)
            {
                int t = Tier(ids[i]);
                RectTransform cell = NewRect("GsxReelCell", strip);
                cell.anchorMin = cell.anchorMax = new Vector2(0f, 0.5f);
                cell.pivot = new Vector2(0f, 0.5f);
                cell.anchoredPosition = new Vector2(cellX[i], 0f);
                cell.sizeDelta = new Vector2(cellW[i], CELL_H);
                Image bg = cell.gameObject.AddComponent<Image>();
                bg.color = CELL_BG[t];
                bg.raycastTarget = false;
                RectTransform barRect = NewRect("GsxReelBar", cell);
                barRect.anchorMin = new Vector2(0f, 0f);
                barRect.anchorMax = new Vector2(1f, 0f);
                barRect.pivot = new Vector2(0.5f, 0f);
                barRect.sizeDelta = new Vector2(0f, BAR);
                Image bar = barRect.gameObject.AddComponent<Image>();
                bar.color = CELL_BAR[t];
                bar.raycastTarget = false;
                Sprite s = cellSprite[i];
                Image art = NewRect("GsxReelArt", cell).gameObject.AddComponent<Image>();
                art.sprite = s;
                art.raycastTarget = false;
                float scale = Mathf.Min(PIXEL, Mathf.Min(cellW[i] / s.rect.width, (CELL_H - BAR) / s.rect.height));
                art.rectTransform.anchorMin = art.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                art.rectTransform.anchoredPosition = new Vector2(0f, BAR / 2f);
                art.rectTransform.sizeDelta = new Vector2(s.rect.width * scale, s.rect.height * scale);
                if (i == WIN)
                {
                    winCell = cell;
                    winBg = bg;
                    winBar = bar;
                    tier = t;
                }
            }

            glow = NewImage("GsxReelGlow", strip, CELL_LIT[tier]);
            glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            glow.rectTransform.anchoredPosition = new Vector2(cellX[WIN] + cellW[WIN] / 2f, 0f);
            glow.rectTransform.sizeDelta = new Vector2(cellW[WIN] + 24f, CELL_H + 24f);
            glow.transform.SetSiblingIndex(0);
            if (RAYS[tier] > 0)
            {
                rays = NewRect("GsxReelRays", strip);
                rays.anchorMin = rays.anchorMax = new Vector2(0f, 0.5f);
                rays.anchoredPosition = glow.rectTransform.anchoredPosition;
                rays.sizeDelta = Vector2.zero;
                rays.SetSiblingIndex(0);
                for (int r = 0; r < RAYS[tier]; r++)
                {
                    Image ray = NewImage("GsxReelRay", rays, CELL_LIT[tier]);
                    ray.rectTransform.sizeDelta = new Vector2(10f, 2.4f * VIEW_W);
                    ray.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f * r / RAYS[tier]);
                }
                rayImages = rays.GetComponentsInChildren<Image>();
                rays.gameObject.SetActive(false);
            }
            glow.gameObject.SetActive(false);

            flash = NewImage("GsxReelFlash", viewRect, Color.white);
            flash.rectTransform.anchorMin = Vector2.zero;
            flash.rectTransform.anchorMax = Vector2.one;
            flash.rectTransform.sizeDelta = Vector2.zero;
            flash.gameObject.SetActive(false);

            marker = NewImage("GsxReelMarker", viewRect, MARKER);
            marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            marker.rectTransform.sizeDelta = new Vector2(4f, VIEW_H);

            // cell START under the marker at first, the one inside at the end, a little off its center like a real reel
            startX = -(cellX[START] + cellW[START] / 2f);
            // off-center by at most 40% of a normal cell: a wide cell (Crucible) still fits the view when it pops
            endX = -(cellX[WIN] + cellW[WIN] / 2f) + Random.Range(-0.4f, 0.4f) * CELL_W;
            distance = startX - endX;
            strip.anchoredPosition = new Vector2(startX, 0f);
        }

        private void Update()
        {
            if (strip == null) return;
            if (landed)
            {
                Celebrate(Time.unscaledTime - landTime, Time.unscaledDeltaTime);
                return;
            }
            time += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(time / SECONDS);
            float left = distance * Mathf.Pow(1f - p, 4f);                  // fast, then slower and slower
            // stop once less than a game pixel is left: that last pixel alone takes about 0.7 s and the reel looks stopped
            bool stop = p >= 1f || left < STOP_LEFT;
            float x = stop ? endX : endX + left;
            strip.anchoredPosition = new Vector2(x, 0f);
            int cell = CellAt(-x);                                           // the cell under the marker
            if (cell != lastCell)
            {
                if (lastCell != int.MinValue && Time.unscaledTime - lastTick >= TICK_GAP)
                {
                    CrateSounds.Play(Clip(TICK), 1f + 0.06f * Mathf.Clamp(cell - (WIN - TENSE), 0, TENSE), 1f, 0f);
                    lastTick = Time.unscaledTime;
                }
                lastCell = cell;
            }
            if (stop) Land();
        }

        private void Land()
        {
            landed = true;
            landTime = Time.unscaledTime;
            Place();
            AudioClip select = Clip(landSound) ?? Clip(LAND);
            foreach ((float at, string id, float pitch, float volume) in LAND_CUES[tier])
                CrateSounds.Play(id == SELECT ? select : Clip(id), pitch, volume, at);
            if (winBar != null) winBar.color = CELL_LIT[tier];
            if (winBg != null) winBg.color = Color.Lerp(CELL_BG[tier], CELL_BAR[tier], 0.35f);
            if (marker != null) marker.color = CELL_LIT[tier];
            if (rays != null)
            {
                rays.SetAsLastSibling();
                rays.gameObject.SetActive(true);
            }
            if (glow != null)
            {
                glow.transform.SetAsLastSibling();
                glow.gameObject.SetActive(true);
            }
            winCell?.SetAsLastSibling();
            if (flash != null) flash.gameObject.SetActive(true);
            if (root != null) rootPos = root.anchoredPosition;
            Burst(SPARKS[tier]);
            result?.SetText(resultText);
        }

        /// <summary>After the stop: the cell pops, glow and rays play; the rare tiers shake the window and burst sparks.</summary>
        private void Celebrate(float t, float dt)
        {
            float a = POP[tier];
            float s = t < 0.12f ? 1f + a * t / 0.12f
                : 1f + a * (0.5f + 0.5f * Mathf.Exp(-7f * (t - 0.12f)) * Mathf.Cos(16f * (t - 0.12f)));
            if (winCell != null) winCell.localScale = new Vector3(s, s, 1f);
            if (flash != null && flash.gameObject.activeSelf)
            {
                float f = FLASH[tier] * Mathf.Exp(-6f * t);
                flash.color = new Color(1f, 1f, 1f, f);
                if (f < 0.01f) flash.gameObject.SetActive(false);
            }
            if (glow != null)
            {
                float g = tier == 0 ? 0.25f * Mathf.Exp(-2f * t) + 0.1f : 0.3f + 0.15f * Mathf.Sin(4f * t);
                glow.color = Alpha(CELL_LIT[tier], g);
            }
            if (rays != null)
            {
                rays.localRotation = Quaternion.Euler(0f, 0f, -25f * t);
                float r = Mathf.Min(1f, t / 0.3f) * (0.16f + 0.05f * Mathf.Sin(3f * t));
                foreach (Image ray in rayImages) ray.color = Alpha(CELL_LIT[tier], r);
            }
            if (root != null && SHAKE[tier] > 0f && !shaken)   // half a second, then back in place and left alone
            {
                float k = SHAKE[tier] * (1f - t / 0.5f);
                shaken = k <= 0f;
                root.anchoredPosition = shaken ? rootPos : rootPos + new Vector2(Random.Range(-k, k), Random.Range(-k, k));
            }
            if (tier >= 2 && t - dt < 0.35f && t >= 0.35f) Burst(SPARKS[tier] / 2);
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark p = sparks[i];
                p.age += dt;
                if (p.age >= p.life || p.rect == null)
                {
                    if (p.rect != null) Destroy(p.rect.gameObject);
                    sparks.RemoveAt(i);
                    continue;
                }
                p.velocity.y -= GRAVITY * dt;
                p.rect.anchoredPosition += p.velocity * dt;
                float left = 1f - p.age / p.life;
                p.image.color = Alpha(p.image.color, left < 0.4f ? left / 0.4f : 1f);
            }
            if (!okShown && t >= OK_DELAY)
            {
                okShown = true;
                ok?.SetVisible(true);
            }
        }

        private void Burst(int n)
        {
            if (root == null || winCell == null) return;
            Vector3 from = winCell.TransformPoint(winCell.rect.center);
            Color[] tones = { CELL_LIT[tier], CELL_BAR[tier], MARKER, Color.white };
            for (int i = 0; i < n; i++)
            {
                Image img = NewImage("GsxReelSpark", root, tones[i % tones.Length]);
                img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;   // the window lays out its children
                RectTransform r = img.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
                float size = PIXEL * Random.Range(1, 4);
                r.sizeDelta = new Vector2(size, size);
                r.position = from;
                r.anchoredPosition += new Vector2(Random.Range(-cellW[WIN], cellW[WIN]) * 0.3f, Random.Range(-CELL_H, CELL_H) * 0.2f);
                sparks.Add(new Spark
                {
                    rect = r,
                    image = img,
                    velocity = new Vector2(Random.Range(-420f, 420f), Random.Range(180f, 620f)),
                    life = Random.Range(0.9f, 1.6f),
                });
            }
        }

        private void OnDestroy()
        {
            Place();   // closed before the reel stopped: nothing is lost
            if (shade != null) Destroy(shade);
        }

        // ---- helpers -------------------------------------------------------

        /// <summary>0 common, 1 the gilded pistol, 2 the Malorian and the Crucible.</summary>
        private static int Tier(string id) => id == Guns.MALORIAN || id == Crucible.ID ? 2 : id == Guns.GILDED_PISTOL ? 1 : 0;

        private static Sprite SpriteOf(GameItem item) => (item as GameItemElement)?.ResolveSpriteByName(item.spritePath);

        private static readonly string[] BANNER = { "c4c4b0", "e0d09b", "e86a6a" };

        /// <summary>Tier banner, the weapon, the attachments, then the next crate's Malorian odds if it was not this one
        /// (Crates.Open counts the crate before the reel, so MalorianChance is already the next one).</summary>
        private static string ResultText(List<GameItem> loot)
        {
            int t = Tier(loot[0].identifier);
            string text = "<size=130%><color=#" + BANNER[t] + ">" + Gsx.L("crate_wheel_tier" + t) + "</color></size>\n" + loot[0].GetDisplayName();
            var rest = new List<string>();
            for (int i = 1; i < loot.Count; i++)
            {
                if (loot[i] != null) rest.Add(loot[i].GetDisplayName());
            }
            if (rest.Count > 0) text += "\n+ " + string.Join(", ", rest);
            if (loot[0].identifier != Guns.MALORIAN)
            {
                text += "\n<size=80%><color=#" + BANNER[0] + ">" + Gsx.L("crate_wheel_next", Crates.Pct(Crates.MalorianChance)) + "</color></size>";
            }
            return text;
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            Image img = NewRect(name, parent).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        internal static AudioClip Clip(string id)
        {
            if (id == REGISTER)
            {
                NegociationUIManager n = NegociationUIManager.Instance;
                return n != null && n.audioSourceCashRegister != null ? n.audioSourceCashRegister.clip : null;
            }
            if (id == COIN)
            {
                EmporiumAudioPlayer e = EmporiumAudioPlayer.Instance;
                return e != null && e.audioBeatVictory != null ? e.audioBeatVictory.clip : null;
            }
            AudioManager am = AudioManager.Exists ? AudioManager.Instance : null;
            if (string.IsNullOrEmpty(id) || am == null || am.audioDirectory == null || !am.audioDirectory.HasAudioClip(id)) return null;
            return am.audioDirectory.GetAudioClip(id);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }
    }

    /// <summary>The reel's sounds: one source per sound playing (each its own pitch, which PlayOneShot on a shared
    /// source cannot do). On its own object, so closing the window right after the landing lets the fanfare ring out.</summary>
    internal class CrateSounds : MonoBehaviour
    {
        private const int MAX_SOURCES = 16;
        private static CrateSounds instance;
        private readonly List<AudioSource> pool = new List<AudioSource>();
        private readonly List<(float at, AudioClip clip, float pitch, float volume)> queue = new List<(float, AudioClip, float, float)>();
        private int next;

        public static void Play(AudioClip clip, float pitch, float volume, float delay)
        {
            if (clip == null) return;
            if (instance == null) instance = new GameObject("GsxCrateSounds").AddComponent<CrateSounds>();
            if (delay <= 0f) instance.Fire(clip, pitch, volume);
            else instance.queue.Add((Time.unscaledTime + delay, clip, pitch, volume));
        }

        private void Update()
        {
            for (int i = 0; i < queue.Count; i++)
            {
                if (Time.unscaledTime < queue[i].at) continue;
                var (_, clip, pitch, volume) = queue[i];
                queue.RemoveAt(i--);
                Fire(clip, pitch, volume);
            }
        }

        private void Fire(AudioClip clip, float pitch, float volume)
        {
            AudioSource src = pool.Find(s => s != null && !s.isPlaying);
            if (src == null && pool.Count < MAX_SOURCES)
            {
                src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                pool.Add(src);
            }
            if (src == null) src = pool[next++ % pool.Count];   // all busy: taken in turn
            AudioSource template = AudioManager.Exists ? AudioManager.Instance.audioSource2 : null;
            src.outputAudioMixerGroup = template != null ? template.outputAudioMixerGroup : null;
            src.clip = clip;
            src.pitch = pitch;
            src.volume = (template != null ? template.volume : 1f) * volume;
            src.Play();
        }
    }
}
