using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>"The Gunsmith's Manual", built like the game's own manuals (MultiPageUIManager.books, opened with OpenUI(index)).
    /// The mod clones the ingot guide (index 5), keeps each page's title and first header, hides the rest and lays out its own
    /// blocks in the first text's box: icon + text rows, table rows, note boxes. Look: a charcoal page with paper grain (swapped
    /// in for the window's cream page while the book is open, see GuideTheme), the cover's red title band and rules, Vex's
    /// stamp on the last page. Icons come from the running game's sprites; nothing from the game is shipped.
    /// Texts are the guide_* keys of Localization/*.csv, rewritten and laid out again each time the book opens.</summary>
    internal static class Guide
    {
        public const string ITEM_ID = "gsx_gunsmith_guide";
        public const long VALUE = 30;
        private const int TEMPLATE_BOOK = 5;    // ingot guide (MiscItemDirectory.IngotGuide)

        // ---- content ---------------------------------------------------------------------
        private enum Kind { Text, Icon, Row, Box }

        private sealed class Block
        {
            public Kind kind;
            public string key, key2;        // text key(s); key2 = right cell of a table row
            public string atlas, sprite;    // icon: vanilla atlas + name, or atlas null = mod sprite
            public string mod = Gsx.MOD_ID; // whose sprite, when atlas is null
            public Color color;
        }

        private static Block Text(string key) => new Block { kind = Kind.Text, key = key };
        private static Block Icon(string atlas, string sprite, string key) => new Block { kind = Kind.Icon, atlas = atlas, sprite = sprite, key = key };
        private static Block OtherModIcon(string mod, string sprite, string key) => new Block { kind = Kind.Icon, mod = mod, sprite = sprite, key = key };
        private static Block Row(Color c, string left, string right) => new Block { kind = Kind.Row, color = c, key = left, key2 = right };
        private static Block Note(Color c, string key) => new Block { kind = Kind.Box, color = c, key = key };

        private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out Color c); return c; }

        internal static readonly Color CHARCOAL = Hex("#2f2b3a"), RED = Hex("#803237"), DARK_RED = Hex("#582a35"), CREAM = Hex("#d6d2b7");
        internal static readonly Color DIM = Hex("#aaa69c");     // the window's page number on the dark page
        private static readonly Color GREEN = Hex("#7ab053"), ORANGE = Hex("#ba8953");
        private static readonly Color TIER1 = Hex("#a8aea5"), TIER2 = Hex("#d5d2b8"), TIER3 = Hex("#b98fc2");
        // Notes: the cover's red for rules and warnings, a dark green for good news.
        private static readonly Color NOTE_GREEN = Hex("#4f7d4c"), NOTE_RED = RED;

        /// <summary>One section per page: header key, then blocks from top to bottom. Each chapter: one line per thing,
        /// one worked example in the green box last.</summary>
        private static readonly (string header, Block[] blocks)[] Pages =
        {
            // first days: how to make money at the start
            ("guide_h5", new[]
            {
                Icon(null, Guns.POCKET_PISTOL, "guide_5_viper"),
                Icon(null, VexPhone.CARD_ID, "guide_5_buyers"),      // her card carries the line it quotes
                Icon("Items/items_misc", "slip", "guide_5_orders"),   // made-to-order guns
                Icon("Items/items_material", "gun_part", "guide_5_resell"),   // the game's gun sellers
                Note(NOTE_GREEN, "guide_5_example"),
            }),
            ("guide_h1", new[]
            {
                Text("guide_1_intro"),
                Icon(null, "gsx_net_contract_1", "guide_1_c1"),
                Icon(null, "gsx_net_contract_2", "guide_1_c2"),
                Icon(null, "gsx_net_contract_3", "guide_1_c3"),
                Note(NOTE_GREEN, "guide_1_example"),
            }),
            ("guide_h2", new[]
            {
                Row(GREEN, "guide_2_permit", "guide_2_permit_v"),
                Row(ORANGE, "guide_2_bm", "guide_2_bm_v"),
                Icon("Items/items_misc", "permit_gun_1", "guide_2_showcase"),
                Note(NOTE_RED, "guide_2_note_risk"),
                Note(NOTE_GREEN, "guide_2_example"),
            }),
            ("guide_h4", new[]
            {
                Row(TIER1, "guide_4_r1", "guide_4_r1_v"),
                Row(TIER2, "guide_4_r2", "guide_4_r2_v"),
                Row(TIER3, "guide_4_r3", "guide_4_r3_v"),
                Text("guide_4_rule"),
                Note(NOTE_GREEN, "guide_4_example"),
            }),
            ("guide_h3", new[]
            {
                Icon("Items/items_tool2", "printer_off", "guide_3_printer"),
                Icon(null, Guns.POCKET_PISTOL, "guide_3_plastic"),
                Icon(null, Printing.FrameId(Guns.SERVICE_10), "guide_3_frame"),
                Icon("Items/items_material", "metal_ingot", "guide_3_ingot"),
                Note(NOTE_GREEN, "guide_3_example"),
            }),
            ("guide_h9", new[]
            {
                Icon(null, Workshop.PRESS_CHIP_SPRITE, "guide_9_press"),
                Icon(null, "gsx_module_ammo_batch", "guide_9_batch"),
                Icon(null, ChipPouch.ID, "guide_9_pouch"),
                Icon(null, Autoloader.KIT_ID, "guide_9_kit"),
                Note(NOTE_GREEN, "guide_9_example"),
            }),
            ("guide_h8", new[]
            {
                Icon(null, Bench.ID, "guide_8_bench"),
                Icon(null, GunRack.ID, "guide_8_locker"),
                Icon(null, AmmoCase.ID, "guide_8_ammo"),
                Icon(null, Guns.LL_PISTOL, "guide_8_lethal"),
                Note(NOTE_GREEN, "guide_8_example"),
            }),
            ("guide_h7", new[]
            {
                Icon(null, VexPhone.CARD_ID, "guide_7_card_supply"),
                Icon(null, VexCats.CatId(2), "guide_7_buyer"),
                Icon("Items/items_material", "metal_ingot", "guide_7_courier_supply"),
                Note(NOTE_RED, "guide_7_events"),
                Note(NOTE_GREEN, "guide_7_example"),
            }),
            // special-round presses (AmmoChips.cs)
            ("guide_ammochips_h", new[]
            {
                Icon(null, Workshop.PRESS_CHIP_SPRITE, "guide_ammochips_presses"),
                Note(NOTE_RED, "guide_ammochips_rounds"),
                Note(NOTE_GREEN, "guide_ammochips_example"),
            }),
            // charge mold, raw charges and the two explosive chips (Explosives.cs)
            ("guide_explo_h", new[]
            {
                Icon(null, Explosives.MOLD, "guide_explo_mold"),
                Icon(null, Explosives.CHARGE, "guide_explo_charge"),
                Icon("Items/itematlas", Explosives.C4, "guide_explo_c4"),
                Note(NOTE_RED, "guide_explo_orders"),
                Note(NOTE_GREEN, "guide_explo_example"),
            }),
            // underbarrel shotgun (GunMods.cs), impulse weapons and underbarrel taser (Impulse.cs)
            ("guide_gear_h", new[]
            {
                Icon(null, GunMods.MASTERKEY, "guide_gear_masterkey"),
                Icon(null, Impulse.PROD, "guide_gear_impulse"),
                Icon(null, GunMods.TASER_MODULE, "guide_gear_taser"),
                Note(NOTE_GREEN, "guide_gear_melee"),
            }),
            ("guide_rare_h", new[]
            {
                Icon("Items/items_material", "metal_ingot", "guide_rare_ore"),
                Icon("Items/items_material", "electronic1", "guide_rare_elec"),
                Row(TIER3, "guide_rare_guns", "guide_rare_guns_v"),
                Text("guide_rare_sources"),
                Note(NOTE_GREEN, "guide_rare_example"),
            }),
            // chemical rounds (ChemAmmo.cs); game sprite until the capsule has its own
            ("guide_chem_h", new[]
            {
                Icon("Items/items_medical", "med_bottle_red", "guide_chem_capsule"),
                Text("guide_chem_mixes"),
                Note(NOTE_RED, "guide_chem_rules"),
                Note(NOTE_GREEN, "guide_chem_example"),
            }),
            // starch filament (ChemFilament.cs)
            ("guide_fil_h", new[]
            {
                Icon("Items/items_hydroponic_plant", "nutrifruit", "guide_fil_blend"),
                Icon("Items/items_tool2", "evaporator", "guide_fil_dry"),
                Icon(null, ChemFilament.DIE, "guide_fil_die"),
                Note(NOTE_GREEN, "guide_fil_note"),
            }),
            // chips for the game's attachments and guns (VanillaChips.cs)
            ("guide_vchips_h", new[]
            {
                Icon("Items/items_tool", "printer_chip4", "guide_vchips_mods"),
                Icon("Items/items_tool", "printer_chip_pistol", "guide_vchips_guns"),
                Note(NOTE_GREEN, "guide_vchips_note"),
            }),
            // cheap worn-out copies of early chips (LimitedChip.cs)
            ("guide_limited_h", new[]
            {
                Icon(null, LimitedChip.BAG_SPRITE, "guide_limited_copies"),
                Icon(null, LimitedChip.CHIP_SPRITE, "guide_limited_bag"),
                Note(NOTE_GREEN, "guide_limited_note"),
            }),
            // Vex's shooting range (Range.cs, RangeGame.cs)
            ("guide_range_h", new[]
            {
                Icon(null, Guns.CARBINE, "guide_range_test"),
                Icon("Items/items_sec", "heavy_pistol_ammo", "guide_range_game"),
                Note(NOTE_GREEN, "guide_range_mark"),
            }),
            // faction gun lots (FactionArms.cs)
            ("guide_arms_h", new[]
            {
                Icon(null, Guns.SERVICE_10, "guide_arms_lots"),
                Icon("Items/itematlas", "energy_credit", "guide_arms_pay"),
                Icon("Items/items_misc", "slip", "guide_arms_end"),
                Note(NOTE_RED, "guide_arms_note"),
                Note(NOTE_GREEN, "guide_arms_example"),
            }),
            // FR1-ES (Fries.cs, FriesTrouble.cs): what it does in the store, not its story
            ("guide_fries_h", new[]
            {
                Icon(null, Guns.FRIES, "guide_fries_case"),
                Note(NOTE_RED, "guide_fries_screw"),
                Note(NOTE_GREEN, "guide_fries_muffle"),
            }),
            // Samm's weapons (SammWeapons.cs)
            ("guide_samm_h", new[]
            {
                Icon(null, SammWeapons.PIPE, "guide_samm_pipe"),
                Icon(null, SammWeapons.EDGE, "guide_samm_edge"),
                Note(NOTE_GREEN, "guide_samm_request"),
            }),
            // cosmetic finishes and their challenges (Finish.cs)
            ("guide_finish_h", new[]
            {
                Icon(null, Guns.MALORIAN, "guide_finish_menu"),
                Icon(null, Guns.STAMPEDE, "guide_finish_camos"),
                Note(NOTE_GREEN, "guide_finish_mastery"),
                Note(NOTE_RED, "guide_finish_refused"),
            }),
            // the Patron (Patron.cs), his gallery and auction house (PatronAuction.cs)
            ("guide_patron_h", new[]
            {
                Icon("Items/items_misc", "slip", "guide_patron_list"),
                Text("guide_patron_circles"),
                Note(NOTE_GREEN, "guide_patron_gallery"),
            }),
        };

        /// <summary>Last gameplay page while ProbablyNuclear is enabled: its gear and what this mod does with it.</summary>
        private static readonly (string header, Block[] blocks) SyndicatePage =
            ("guide_h6", new[]
            {
                OtherModIcon(ProbablyNuclear.MOD_ID, ProbablyNuclear.C20R, "guide_6_c20r"),
                OtherModIcon(ProbablyNuclear.MOD_ID, ProbablyNuclear.CYBERSUN_PEN, "guide_6_pen"),
                Icon(null, Workshop.PRESS_CHIP_SPRITE, "guide_6_press"),
                Icon(null, VexPhone.CARD_ID, "guide_6_vex"),
                Note(NOTE_GREEN, "guide_6_example"),
            });

        /// <summary>Glossary: the words the chapters use without explaining them.</summary>
        private static readonly (string header, Block[] blocks)[] GlossaryPages =
        {
            ("guide_gloss_h", new[]
            {
                Text("guide_gloss_rank"),
                Text("guide_gloss_contraband"),
                Text("guide_gloss_evidence"),
                Text("guide_gloss_permit"),
                Text("guide_gloss_condition"),
            }),
            ("guide_gloss_h", new[]
            {
                Text("guide_gloss_purity"),
                Text("guide_gloss_durability"),
                Text("guide_gloss_proof"),
                Text("guide_gloss_book"),
                Text("guide_gloss_heat"),
            }),
        };

        /// <summary>Final page of the manual: community supporters and credits.</summary>
        private static readonly (string header, Block[] blocks) CreditsPage =
            ("guide_credits_h", new[]
            {
                Text("guide_credits_intro"),
                Row(ORANGE, "guide_credits_supporters", "guide_credits_supporters_v"),
                Note(NOTE_GREEN, "guide_credits_note"),
            });

        /// <summary>The pages of this game's book (mods do not change once the game runs).</summary>
        private static (string header, Block[] blocks)[] BookPages()
        {
            var pages = new List<(string header, Block[] blocks)>(Pages);
            if (ProbablyNuclear.Enabled) pages.Add(SyndicatePage);
            pages.AddRange(GlossaryPages);
            pages.Add(CreditsPage);
            return pages.ToArray();
        }

        private static int pageCount;

        // Layout, in the text box's units (426 wide). The page runs past the template's 422-unit box down to the page number
        // (about 642); blocks are spread from the header to BOTTOM, the cover's two rules sit under them.
        private const float PIXEL = 2f;      // UI units per game pixel on the manual's page
        private const float BODY = 18f, BOLD = 18f, SMALL = 16f;
        private const float ICON = 72f, ROW = 44f, ROW_GAP = 6f, BOX = 64f, TAB = 10f;
        private const float TOP = 6f, BOTTOM = 556f, GAP_MIN = 8f, GAP_MAX = 56f;
        private const float RULES_Y = 586f;
        private const float TITLE_DROP = 8f, TITLE_BAND = 32f;

        private static GameObject book;
        private static int bookIndex = -1;
        internal static int BookIndex => book != null ? bookIndex : -1;
        private static readonly List<(TextMeshProUGUI text, Func<string> value)> bindings = new List<(TextMeshProUGUI, Func<string>)>();

        /// <summary>A block of a page: its root, the height its texts give it, and how to size its parts to that.</summary>
        private sealed class Laid
        {
            public RectTransform root;
            public bool row;
            public Func<float> measure;
            public Action<float> apply;
            public readonly List<(TextMeshProUGUI text, float size)> texts = new List<(TextMeshProUGUI, float)>();
        }

        private const float SHRINK_MIN = 15f;   // smallest text a full page may fall back to
        private static readonly HashSet<string> overflowLogged = new HashSet<string>();

        private static readonly List<List<Laid>> laid = new List<List<Laid>>();

        /// <summary>Each page's flat fill (480 x 580, under the texts): hidden while the window wears our dark page, charcoal
        /// when it could not (GuideTheme), so the cream texts never sit on the game's cream page.</summary>
        private static readonly List<Image> fills = new List<Image>();
        private static bool reported;

        internal static void UseOwnPage(bool on)
        {
            foreach (Image f in fills)
                if (f != null) f.enabled = on;
        }

        // ---- item ----------------------------------------------------------------------------
        public static void RegisterItems(ModItemDirectory dir) => dir.Add(ITEM_ID, Item);

        /// <summary>Built like the vanilla ChemistryGuide item.</summary>
        private static GameItem Item()
        {
            GameItem item = ItemDirectory.CreateEmptyItem(ITEM_ID).SetSpriteAndShapeFromMod(Gsx.MOD_ID, ITEM_ID);
            item.name = Gsx.L("guide_name");
            item.shortDescription = Gsx.L("guide_desc");
            item.EnableTag("DOCUMENT");
            item.SetGameItemType("DOCUMENT");
            item.EnableTag("IMPORTANT_TAG");
            item.EnableTag("GUIDE_PAPER_TAG");
            BookHelper.InitGuide(item);
            // 30, under Vex's 40 (a higher price resold at a profit). Saves from earlier versions are repriced by Rebalance.
            item.unitValue = VALUE;
            item.canActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            item.mayActivateSlotItemFunc = (GameItem _, GameInventory _, SlotMarker _) => HealthData.CanRead();
            item.onActivateSlotItemFunc = delegate { Open(); };
            return item;
        }

        public static void Open()
        {
            try
            {
                MultiPageUIManager ui = MultiPageUIManager.Instance;
                if (ui == null || !EnsureBook(ui)) return;
                if (ponder != null) ponder.SetActive(false);
                foreach (var (text, value) in bindings)
                {
                    if (text == null) continue;
                    ApplyFont(text);
                    text.text = value();
                }
                Relayout();
                ui.OpenUI(bookIndex);       // GuideThemePatch dresses the window for it
                Report();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Gunsmith's Manual: " + e);
            }
        }

        /// <summary>Applies the selected language's font, as TMPLocalizer.OnLocaleChanged does. The template's localizers are
        /// disabled (they would restore the ingot texts) and take the font swap with them; without this CJK texts show no glyphs.</summary>
        internal static void ApplyFont(TextMeshProUGUI text)
        {
            TMPLocalizer localizer = text.GetComponentInParent<TMPLocalizer>(true);
            var locale = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
            if (FontLoader.Instance == null || locale == null) return;
            // no localizer found (a changed template): the game's default body role
            TMP_FontAsset font = FontLoader.Instance.GetFontByRole(localizer != null ? localizer.fontRole : FontLoader.FontRole.Noto_Sans, locale);
            if (font != null) text.font = font;
        }

        /// <summary>Logs the language, fonts and page once (diagnostics).</summary>
        private static void Report()
        {
            if (reported) return;
            reported = true;
            var locale = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
            var fonts = new HashSet<string>();
            int empty = 0;
            foreach (var (text, _) in bindings)
            {
                if (text == null) continue;
                if (text.font != null) fonts.Add(text.font.name);
                if (string.IsNullOrEmpty(text.text)) empty++;
            }
            Gsx.Log.Log("Gunsmith's Manual opened: language " + (locale != null ? locale.Identifier.Code : "-")
                + ", " + bindings.Count + " texts (" + empty + " empty), fonts " + string.Join(", ", fonts)
                + ", page " + (GuideTheme.Dressed ? "dark (window)" : "charcoal fill (window page not found)"));
        }

        /// <summary>Sizes each page's blocks for the current texts and spreads them to BOTTOM; table rows stay
        /// together (ROW_GAP). A page too full at GAP_MIN gets smaller text (down to SHRINK_MIN) instead of running
        /// into the rules and the page number; one still too full is logged.</summary>
        private static void Relayout()
        {
            for (int p = 0; p < laid.Count; p++)
            {
                List<Laid> blocks = laid[p];
                var heights = new float[blocks.Count];
                float total = 0f;
                int gaps = 0;
                for (float shrink = 0f; ; shrink += 1f)
                {
                    foreach (Laid b in blocks)
                        foreach (var (text, size) in b.texts)
                            if (text != null) text.fontSize = size - shrink;
                    total = 0f;
                    gaps = 0;
                    for (int i = 0; i < blocks.Count; i++)
                    {
                        heights[i] = blocks[i].measure();
                        total += heights[i];
                        if (i == 0) continue;
                        if (blocks[i].row && blocks[i - 1].row) total += ROW_GAP;
                        else gaps++;
                    }
                    float over = total + gaps * GAP_MIN - (BOTTOM - TOP);
                    if (over <= 0f) break;
                    if (BODY - shrink <= SHRINK_MIN)
                    {
                        var locale = UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale;
                        string key = (locale != null ? locale.Identifier.Code : "-") + "/" + (p + 1);
                        if (overflowLogged.Add(key))
                            Gsx.Log.Warning("Gunsmith's Manual: page " + (p + 1) + " overflows by " + Mathf.CeilToInt(over) + " in " + key.Split('/')[0] + ".");
                        break;
                    }
                }
                for (int i = 0; i < blocks.Count; i++) blocks[i].apply(heights[i]);
                float gap = gaps > 0 ? Mathf.Clamp((BOTTOM - TOP - total) / gaps, GAP_MIN, GAP_MAX) : 0f;
                float y = TOP;
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (i > 0) y += blocks[i].row && blocks[i - 1].row ? ROW_GAP : gap;
                    blocks[i].root.anchoredPosition = new Vector2(0f, -y);
                    y += heights[i];
                }
            }
        }

        // ---- building --------------------------------------------------------------------------
        /// <summary>Clones the template once per scene (the UI is rebuilt with the scene).</summary>
        private static bool EnsureBook(MultiPageUIManager ui)
        {
            if (book != null && bookIndex >= 0 && bookIndex < ui.books.Count && ui.books[bookIndex] == book) return true;
            if (ui.books == null || ui.books.Count == 0) return false;
            GameObject template = TEMPLATE_BOOK < ui.books.Count && ui.books[TEMPLATE_BOOK] != null ? ui.books[TEMPLATE_BOOK] : ui.books.Find(b => b != null);
            if (template == null || template.transform.childCount == 0) return false;

            bindings.Clear();
            laid.Clear();
            fills.Clear();
            book = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
            book.name = "GsxGunsmithManual";
            book.SetActive(false);
            Transform root = book.transform;
            while (root.childCount > 1)
            {
                Transform extra = root.GetChild(root.childCount - 1);
                extra.SetParent(null, false);
                UnityEngine.Object.Destroy(extra.gameObject);
            }
            Transform first = root.GetChild(0);
            var pages = BookPages();
            pageCount = pages.Length;
            while (root.childCount < pages.Length)
            {
                UnityEngine.Object.Instantiate(first.gameObject, root, false);
            }
            for (int i = 0; i < pages.Length; i++) BuildPage(root.GetChild(i), pages[i], i + 1);

            ui.books.Add(book);
            bookIndex = ui.books.Count - 1;
            return true;
        }

        private static void BuildPage(Transform page, (string header, Block[] blocks) content, int number)
        {
            Gsx.DisableLocalizers(page.gameObject);   // they would put the ingot texts back

            TextMeshProUGUI[] texts = page.GetComponentsInChildren<TextMeshProUGUI>(true);
            float max = float.MinValue, min = float.MaxValue;
            foreach (TextMeshProUGUI t in texts) { max = Mathf.Max(max, t.fontSize); min = Mathf.Min(min, t.fontSize); }
            TextMeshProUGUI title = null;
            var headers = new List<TextMeshProUGUI>();
            var bodies = new List<TextMeshProUGUI>();
            foreach (TextMeshProUGUI t in texts)
            {
                if (t.fontSize >= max && max > min && title == null) title = t;
                else if (t.fontSize <= min) bodies.Add(t);
                else headers.Add(t);
            }
            if (headers.Count == 0 || bodies.Count == 0) return;

            Bind(headers[0], () => number + ". " + Gsx.L(content.header));
            headers[0].color = CREAM;
            Image bar = headers[0].transform.parent != null ? headers[0].transform.parent.GetComponent<Image>() : null;

            // Hide the second section and the template's pictures; the first text box is our canvas.
            for (int i = 1; i < headers.Count; i++) Group(headers[i], page).SetActive(false);
            for (int i = 1; i < bodies.Count; i++) bodies[i].gameObject.SetActive(false);
            foreach (Image img in page.GetComponentsInChildren<Image>(true))
            {
                if (img == bar) continue;
                if (img.GetComponentInChildren<TextMeshProUGUI>(true) == null) img.gameObject.SetActive(false);
                // the page's own cream fill (a flat image holding the texts): only its picture goes; kept, charcoal,
                // for a window that could not take our page (UseOwnPage).
                else
                {
                    img.enabled = false;
                    img.sprite = null;
                    img.color = CHARCOAL;
                    fills.Add(img);
                }
            }
            // the section header: the cover's darker red, corners cut like the table rows
            if (bar != null)
            {
                bar.sprite = Chamfer();
                bar.type = Image.Type.Sliced;
                bar.pixelsPerUnitMultiplier = 1f;
                bar.color = DARK_RED;
            }

            TextMeshProUGUI style = bodies[0];
            RectTransform box = NewRect("GsxContent", style.transform.parent);
            CopyRect(style.rectTransform, box);
            style.gameObject.SetActive(false);
            float width = style.rectTransform.rect.width;

            if (title != null)
            {
                Bind(title, () => Gsx.L("guide_title"));
                title.color = CREAM;
                TitleBand(title, box, width);
            }

            var blocks = new List<Laid>();
            foreach (Block block in content.blocks) blocks.Add(BuildBlock(box, style, block, width));
            laid.Add(blocks);

            Panel(box, CREAM, width / 2f - 60f, RULES_Y, 120f, PIXEL * 2f);
            Panel(box, CREAM, width / 2f - 40f, RULES_Y + 10f, 80f, PIXEL * 2f);
            if (number == pageCount) Stamp(box, width);
        }

        private static Laid BuildBlock(RectTransform box, TextMeshProUGUI style, Block block, float width)
        {
            RectTransform root = NewRect("GsxBlock", box);
            Place(root, 0f, 0f, width, 10f);
            var l = new Laid { root = root };
            switch (block.kind)
            {
                case Kind.Text:
                {
                    TextMeshProUGUI t = Label(root, style, block.key, 0f, 0f, width, 10f, BODY, CREAM, TextAlignmentOptions.TopLeft);
                    l.texts.Add((t, BODY));
                    l.measure = () => Preferred(t, width);
                    l.apply = h => t.rectTransform.sizeDelta = new Vector2(width, h);
                    break;
                }
                case Kind.Icon:
                {
                    RectTransform icon = IconImage(root, block);
                    if (block.sprite == Bench.ID && icon != null) PonderButton(icon, () => ShowPonder(box, style, width));
                    float tx = ICON + 14f, tw = width - tx;
                    TextMeshProUGUI t = Label(root, style, block.key, tx, 0f, tw, ICON, BODY, CREAM, TextAlignmentOptions.MidlineLeft);
                    l.texts.Add((t, BODY));
                    l.measure = () => Mathf.Max(ICON, Preferred(t, tw));
                    l.apply = h =>
                    {
                        t.rectTransform.sizeDelta = new Vector2(tw, h);
                        if (icon != null) icon.anchoredPosition = new Vector2(0f, -(h - ICON) / 2f);
                    };
                    break;
                }
                case Kind.Row:
                {
                    // like the water guide's table: one color, an opaque tab on the left, two see-through cells (35% on this dark page),
                    // corners cut by one game pixel, a two-pixel gap between the cells
                    float split = width * 0.36f;
                    Color cell = new Color(block.color.r, block.color.g, block.color.b, 0.35f);
                    Panel(root, cell, 0f, 0f, split - PIXEL, ROW, chamfer: true);
                    Panel(root, cell, split + PIXEL, 0f, width - split - PIXEL, ROW, chamfer: true);
                    Panel(root, block.color, 0f, 0f, TAB, ROW, chamfer: true);
                    Label(root, style, block.key, TAB + 8f, 0f, split - TAB - 12f, ROW, BOLD, CREAM, TextAlignmentOptions.MidlineLeft, bold: true);
                    Label(root, style, block.key2, split + 10f, 0f, width - split - 16f, ROW, SMALL, CREAM, TextAlignmentOptions.MidlineLeft);
                    l.row = true;
                    l.measure = () => ROW;
                    l.apply = h => { };
                    break;
                }
                default:
                {
                    Image panel = Panel(root, block.color, 0f, 0f, width, BOX, chamfer: true);
                    TextMeshProUGUI t = Label(root, style, block.key, 14f, 0f, width - 28f, BOX, BOLD, CREAM, TextAlignmentOptions.Center, bold: true);
                    l.texts.Add((t, BOLD));
                    l.measure = () => Mathf.Max(BOX, Preferred(t, width - 28f) + 22f);
                    l.apply = h =>
                    {
                        panel.rectTransform.sizeDelta = new Vector2(width, h);
                        t.rectTransform.sizeDelta = new Vector2(width - 28f, h);
                    };
                    break;
                }
            }
            return l;
        }

        private static float Preferred(TextMeshProUGUI t, float width) =>
            Mathf.Ceil(t.GetPreferredValues(t.text, width, 0f).y);

        /// <summary>The cover's red band behind the title, across the page, with the framed pistol at its left.</summary>
        private static void TitleBand(TextMeshProUGUI title, RectTransform box, float width)
        {
            // the window's detach and close buttons sit just above the title: title and band drop by TITLE_DROP and the band
            // stays thin, clear of the buttons and of the section header
            title.rectTransform.anchoredPosition += new Vector2(0f, -TITLE_DROP);
            // centered on the title, under it (same parent, just before it)
            float h = TITLE_BAND;
            RectTransform band = NewRect("GsxTitleBand", title.transform.parent);
            band.SetSiblingIndex(title.transform.GetSiblingIndex());
            band.anchorMin = band.anchorMax = band.pivot = new Vector2(0.5f, 0.5f);
            band.sizeDelta = new Vector2(width + 88f, h);
            band.localScale = Vector3.one;
            band.position = title.rectTransform.TransformPoint(title.rectTransform.rect.center);
            Image fill = band.gameObject.AddComponent<Image>();
            fill.color = RED;
            fill.raycastTarget = false;
            Panel(band, DARK_RED, 0f, h - PIXEL * 2f, width + 88f, PIXEL * 2f);
            Sprite emblem = Emblem();
            if (emblem != null)
            {
                Image e = NewRect("GsxEmblem", band).gameObject.AddComponent<Image>();
                e.sprite = emblem;
                e.raycastTarget = false;
                Place(e.rectTransform, 40f, (h - emblem.rect.height * PIXEL) / 2f, emblem.rect.width * PIXEL, emblem.rect.height * PIXEL);
            }
        }

        private static Sprite emblem;

        /// <summary>The framed pistol of the cover (15 x 9 game pixels), its charcoal removed.</summary>
        private static Sprite Emblem()
        {
            if (emblem != null) return emblem;
            Sprite cover = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, ITEM_ID, quiet: true);
            if (cover == null || cover.texture == null || !cover.texture.isReadable) return null;
            Rect r = cover.textureRect;
            // rows 19-27, columns 9-23 from the top of the 32 x 48 cover; Unity rows go up
            int x0 = (int)r.x + 9, y0 = (int)r.y + (int)r.height - 28, w = 15, h = 9;
            Color32[] px = cover.texture.GetPixels32();
            var outPx = new Color32[w * h];
            Color32 bg = CHARCOAL;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[(y0 + y) * cover.texture.width + x0 + x];
                    bool charcoal = Math.Abs(c.r - bg.r) + Math.Abs(c.g - bg.g) + Math.Abs(c.b - bg.b) < 4;
                    outPx[y * w + x] = charcoal ? new Color32(0, 0, 0, 0) : c;
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(outPx);
            tex.Apply(false, true);
            emblem = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            emblem.name = "GsxGuideEmblem";
            return emblem;
        }

        /// <summary>Vex's ink stamp (Textures/Paper/gsx_guide_stamp.png), bottom right of the last page.</summary>
        private static void Stamp(RectTransform box, float width)
        {
            Sprite s = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, "gsx_guide_stamp", quiet: true);
            if (s == null) return;
            if (s.texture != null) s.texture.filterMode = FilterMode.Point;
            Image img = NewRect("GsxStamp", box).gameObject.AddComponent<Image>();
            img.sprite = s;
            img.color = new Color(1f, 1f, 1f, 0.9f);
            img.raycastTarget = false;
            float w = s.rect.width * PIXEL, h = s.rect.height * PIXEL;
            Place(img.rectTransform, width - w + 30f, RULES_Y - 44f, w, h);
        }

        /// <summary>The header text's bar (its parent with the orange Image), or the text itself.</summary>
        private static GameObject Group(TextMeshProUGUI header, Transform page)
        {
            Transform p = header.transform.parent;
            return p != null && p != page && p.GetComponent<Image>() != null ? p.gameObject : header.gameObject;
        }

        private static void Bind(TextMeshProUGUI text, Func<string> value) => bindings.Add((text, value));

        // ---- ponder: the bench's use played in a loop over its page -------------------------------
        private const float PONDER_STEP = 2f;   // seconds per step
        private static GameObject ponder;
        private static Action benchPonder;

        /// <summary>Opens the manual on the bench's page and plays its steps.</summary>
        internal static void OpenBenchPonder()
        {
            Open();
            try
            {
                MultiPageUIManager ui = MultiPageUIManager.Instance;
                if (ui == null || benchPonder == null) return;
                int page = Array.FindIndex(BookPages(), p => p.header == "guide_h8");
                for (int i = 0; i < page; i++) ui.FlipRightClicked();
                benchPonder();
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Gunsmith's Manual: " + e);
            }
        }

        /// <summary>The bench's icon becomes a button: orange cell, play mark in its corner.</summary>
        private static void PonderButton(RectTransform cell, Action show)
        {
            benchPonder = show;
            Image bg = Panel(cell, new Color(ORANGE.r, ORANGE.g, ORANGE.b, 0.35f), 0f, 0f, ICON, ICON, chamfer: true);
            bg.transform.SetAsFirstSibling();
            bg.raycastTarget = true;
            bg.gameObject.AddComponent<Button>().onClick.AddListener(() => show());
            Image mark = NewRect("GsxPlay", cell).gameObject.AddComponent<Image>();
            mark.sprite = PlayMark();
            mark.color = CREAM;
            mark.raycastTarget = false;
            Place(mark.rectTransform, ICON - 4f * PIXEL - 4f, ICON - 7f * PIXEL - 4f, 4f * PIXEL, 7f * PIXEL);
        }

        private static Sprite playMark;

        /// <summary>A 4 x 7 game-pixel triangle pointing right.</summary>
        private static Sprite PlayMark()
        {
            if (playMark != null) return playMark;
            var tex = new Texture2D(4, 7, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[4 * 7];
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(255, 255, 255, (byte)(x <= 3 - Math.Abs(y - 3) ? 255 : 0));
            tex.SetPixels32(px);
            tex.Apply(false, true);
            playMark = Sprite.Create(tex, new Rect(0, 0, 4, 7), new Vector2(0.5f, 0.5f), 100f);
            playMark.name = "GsxPlayMark";
            return playMark;
        }

        /// <summary>Covers the bench's page with its four steps in a loop. A click closes it, so does closing the book.</summary>
        private static void ShowPonder(RectTransform box, TextMeshProUGUI style, float width)
        {
            try
            {
                if (box == null) return;
                if (ponder != null && ponder.transform.parent == box)
                {
                    ponder.SetActive(false);   // OnEnable restarts it
                    ponder.SetActive(true);
                    return;
                }
                RectTransform root = NewRect("GsxPonder", box);
                Place(root, 0f, 0f, width, BOTTOM);
                ponder = root.gameObject;
                Image bg = Panel(root, CHARCOAL, 0f, 0f, width, BOTTOM, chamfer: true);
                bg.raycastTarget = true;
                bg.gameObject.AddComponent<Button>().onClick.AddListener(() => ponder.SetActive(false));

                float mid = width / 2f;
                RectTransform bench = PonderIcon(root, null, Bench.ID, mid - ICON, 24f);
                if (bench != null) bench.localScale = new Vector3(2f, 2f, 1f);
                RectTransform[] moving =
                {
                    PonderIcon(root, null, Guns.SERVICE_10, 0f, 40f),
                    PonderIcon(root, "Items/items_tool", "battery100", width - ICON, 40f),
                    PonderIcon(root, "Items/items_material", "gun_part", mid - 70f, 0f),
                    PonderIcon(root, "Items/items_material", "metal_ingot", mid - 10f, 0f),
                };
                Vector2[] to = { new Vector2(mid - ICON / 2f, -40f), new Vector2(mid + 20f, -90f), new Vector2(mid - 50f, -96f), new Vector2(mid - 20f, -96f) };
                var from = new Vector2[moving.Length];
                for (int i = 0; i < moving.Length; i++) from[i] = moving[i] != null ? moving[i].anchoredPosition : Vector2.zero;

                var dots = new Image[4];
                for (int i = 0; i < dots.Length; i++) dots[i] = Panel(root, CREAM, mid - 33f + i * 18f, 214f, 12f, 12f, chamfer: true);
                TextMeshProUGUI condition = Label(root, style, "bench_cond_fair", 0f, 176f, width, 30f, BOLD, GREEN, TextAlignmentOptions.Center, bold: true);
                condition.fontStyle |= FontStyles.UpperCase;
                TextMeshProUGUI caption = Label(root, style, "ponder_bench_1", 10f, 240f, width - 20f, 200f, BODY, CREAM, TextAlignmentOptions.Top);
                TextMeshProUGUI hint = Label(root, style, "ponder_bench_close", 0f, BOTTOM - 28f, width, 24f, SMALL, new Color(CREAM.r, CREAM.g, CREAM.b, 0.6f), TextAlignmentOptions.Center);
                foreach (TextMeshProUGUI t in new[] { condition, caption, hint }) { ApplyFont(t); t.raycastTarget = false; }
                hint.text = Gsx.L("ponder_bench_close");

                PonderPlayer player = root.gameObject.AddComponent<PonderPlayer>();
                player.moving = moving;
                player.from = from;
                player.to = to;
                player.bench = bench != null ? bench.GetComponentInChildren<Image>() : null;
                player.dots = dots;
                player.caption = caption;
                player.condition = condition;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Gunsmith's Manual ponder: " + e);
            }
        }

        private static RectTransform PonderIcon(RectTransform root, string atlas, string sprite, float x, float y)
        {
            RectTransform cell = IconImage(root, new Block { kind = Kind.Icon, atlas = atlas, sprite = sprite });
            if (cell != null) cell.anchoredPosition = new Vector2(x, -y);
            return cell;
        }

        private static string Caption(int step)
        {
            if (step < 3) return Gsx.L("ponder_bench_" + (step + 1));
            return Gsx.L("ponder_bench_4", Bench.PARTS_PER_STEP, Bench.VALUE_PER_INGOT, Bench.PARTS_EXTRA_NEW, Bench.PARTS_PER_INGOT);
        }

        /// <summary>Plays the steps: gun and battery slide in, parts drop in, the condition climbs night after night, the cost.</summary>
        private sealed class PonderPlayer : MonoBehaviour
        {
            private static readonly string[] CONDITIONS = { "bench_cond_fair", "bench_cond_good", "bench_cond_excellent", "bench_cond_new" };
            private static readonly Color NIGHT = new Color(0.55f, 0.6f, 0.9f);
            internal RectTransform[] moving;   // gun, battery, part, ingot
            internal Vector2[] from, to;
            internal Image bench;
            internal Image[] dots;
            internal TextMeshProUGUI caption, condition;
            private float t;
            private int step, shown;

            private void OnEnable()
            {
                t = 0f;
                step = shown = -1;
            }

            private void Update()
            {
                try
                {
                    t += Time.unscaledDeltaTime;
                    int s = (int)(t / PONDER_STEP) % 4;
                    float u = t % PONDER_STEP / PONDER_STEP;
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, u * 1.6f));
                    if (s != step)
                    {
                        step = s;
                        caption.text = Caption(s);
                        for (int i = 0; i < dots.Length; i++) dots[i].color = i == s ? ORANGE : new Color(CREAM.r, CREAM.g, CREAM.b, 0.4f);
                        condition.gameObject.SetActive(s >= 2);
                        for (int i = 2; i < moving.Length; i++)
                            if (moving[i] != null) moving[i].gameObject.SetActive(s == 1);
                    }
                    for (int i = 0; i < moving.Length; i++)
                        if (moving[i] != null) moving[i].anchoredPosition = Vector2.Lerp(from[i], to[i], i < 2 && s > 0 ? 1f : k);
                    if (s >= 2)
                    {
                        int c = s == 3 ? 3 : Mathf.Min(3, (int)(u * 4f));
                        if (c != shown) { shown = c; condition.text = Gsx.L(CONDITIONS[c]); }
                    }
                    if (bench != null) bench.color = s == 2 ? Color.Lerp(Color.white, NIGHT, Mathf.Sin(u * Mathf.PI)) : Color.white;
                }
                catch (Exception e)
                {
                    enabled = false;
                    Gsx.Log.Error("Gunsmith's Manual ponder: " + e);
                }
            }
        }

        // ---- UI pieces (top-left anchored inside their parent) ----------------------------------
        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static void CopyRect(RectTransform from, RectTransform to)
        {
            to.anchorMin = from.anchorMin;
            to.anchorMax = from.anchorMax;
            to.pivot = from.pivot;
            to.anchoredPosition = from.anchoredPosition;
            to.sizeDelta = from.sizeDelta;
            to.localScale = Vector3.one;
            to.SetSiblingIndex(from.GetSiblingIndex());
        }

        private static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            rt.localScale = Vector3.one;
            return rt;
        }

        private static TextMeshProUGUI Label(RectTransform parent, TextMeshProUGUI style, string key, float x, float y, float w, float h,
            float size, Color color, TextAlignmentOptions align, bool bold = false)
        {
            GameObject go = UnityEngine.Object.Instantiate(style.gameObject, parent, false);
            go.name = key;
            go.SetActive(true);
            TextMeshProUGUI t = go.GetComponent<TextMeshProUGUI>();
            Place(t.rectTransform, x, y, w, h);
            t.enableAutoSizing = false;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            Bind(t, () => Gsx.L(key));
            return t;
        }

        private static Image Panel(RectTransform parent, Color color, float x, float y, float w, float h, bool chamfer = false)
        {
            Image img = NewRect("GsxPanel", parent).gameObject.AddComponent<Image>();
            if (chamfer)
            {
                img.sprite = Chamfer();
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1f;
            }
            img.color = color;
            img.raycastTarget = false;
            Place(img.rectTransform, x, y, w, h);
            return img;
        }

        private static Sprite chamfer;

        /// <summary>White, 9-sliced, corners cut by one game pixel, like the water guide's table rows.</summary>
        private static Sprite Chamfer()
        {
            if (chamfer != null) return chamfer;
            int c = (int)PIXEL, n = 3 * c;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    bool corner = (x < c || x >= n - c) && (y < c || y >= n - c);
                    px[y * n + x] = corner ? new Color32(255, 255, 255, 0) : new Color32(255, 255, 255, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            chamfer = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(c, c, c, c));
            chamfer.name = "GsxChamfer";
            return chamfer;
        }

        /// <summary>An icon of a row: whole-number scale up to ICON (hard pixels), centered in an ICON square; mod icons drawn
        /// on a square background lose that square.</summary>
        private static RectTransform IconImage(RectTransform parent, Block block)
        {
            Sprite sprite = block.atlas != null
                ? RenderHandler.TryLoadFromAtlas(block.atlas, block.sprite)
                : StripBackground(CustomUIManager.Instance?.GetModSprite(block.mod, block.sprite, quiet: true));
            if (sprite == null) return null;
            RectTransform cell = NewRect("GsxIcon", parent);
            Place(cell, 0f, 0f, ICON, ICON);
            Image img = NewRect("GsxIconSprite", cell).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            float big = Mathf.Max(sprite.rect.width, sprite.rect.height);
            float scale = Mathf.Max(1f, Mathf.Floor(ICON / big));
            if (big * scale > ICON) scale = ICON / big;
            float w = sprite.rect.width * scale, h = sprite.rect.height * scale;
            Place(img.rectTransform, (ICON - w) / 2f, (ICON - h) / 2f, w, h);
            return cell;
        }

        private static readonly Dictionary<Sprite, Sprite> stripped = new Dictionary<Sprite, Sprite>();

        /// <summary>For a readable sprite with opaque corners (drawn on a square): removes the corner color except a one-pixel
        /// ring kept as outline, like the game's item sprites. Others are returned as is.</summary>
        private static Sprite StripBackground(Sprite s)
        {
            if (s == null || s.texture == null || !s.texture.isReadable) return s;
            if (stripped.TryGetValue(s, out Sprite done) && done != null) return done;
            Rect r = s.textureRect;
            int x0 = (int)r.x, y0 = (int)r.y, w = (int)r.width, h = (int)r.height, tw = s.texture.width;
            Color32[] all = s.texture.GetPixels32();
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = all[(y0 + y) * tw + x0 + x];
            Color32 bg = px[0];
            if (bg.a < 255) return s;
            bool Same(Color32 c) => c.a > 0 && Math.Abs(c.r - bg.r) + Math.Abs(c.g - bg.g) + Math.Abs(c.b - bg.b) < 4;
            var outside = new bool[w * h];
            var stack = new Stack<int>();
            for (int x = 0; x < w; x++) { stack.Push(x); stack.Push((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { stack.Push(y * w); stack.Push(y * w + w - 1); }
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (outside[i] || !Same(px[i])) continue;
                outside[i] = true;
                int x = i % w, y = i / w;
                if (x > 0) stack.Push(i - 1);
                if (x < w - 1) stack.Push(i + 1);
                if (y > 0) stack.Push(i - w);
                if (y < h - 1) stack.Push(i + w);
            }
            var result = new Color32[w * h];
            for (int i = 0; i < px.Length; i++)
            {
                if (!outside[i]) { result[i] = px[i]; continue; }
                int x = i % w, y = i / w;
                bool ring = (x > 0 && !outside[i - 1]) || (x < w - 1 && !outside[i + 1])
                    || (y > 0 && !outside[i - w]) || (y < h - 1 && !outside[i + w]);
                result[i] = ring ? px[i] : new Color32(0, 0, 0, 0);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(result);
            tex.Apply(false, true);
            Sprite t = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), s.pixelsPerUnit);
            t.name = s.name + "_nobg";
            stripped[s] = t;
            return t;
        }
    }

    /// <summary>The book window (MultiPageUIManager) is shared by every manual. While the Gunsmith's Manual is open its page,
    /// page number and buttons take the cover's look; any other manual gets the game's back. Every change is recorded
    /// and undone, the game's objects are never replaced.</summary>
    internal static class GuideTheme
    {
        private static MultiPageUIManager dressed; // the window the state below belongs to
        private static Image page;                 // the window's page image
        private static Sprite pageSprite;          // its own sprite
        private static Color numberColor;
        private static bool themed, logged;
        private static readonly List<(Image img, Sprite sprite, Sprite light)> buttons = new List<(Image, Sprite, Sprite)>();
        private static readonly Dictionary<Sprite, Sprite> light = new Dictionary<Sprite, Sprite>();

        public static void Apply(MultiPageUIManager ui, bool gunsmith)
        {
            try
            {
                // a scene load builds a new window: what was recorded belongs to the old one
                if (dressed != ui)
                {
                    dressed = ui;
                    themed = false;
                    page = null;
                    buttons.Clear();
                }
                if (gunsmith) Dress(ui);
                else Undress(ui);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Gunsmith's Manual: window look not changed (" + e.Message + ")");
            }
        }

        private static bool InBooks(MultiPageUIManager ui, Transform t)
        {
            foreach (GameObject b in ui.books)
                if (b != null && t.IsChildOf(b.transform)) return true;
            return false;
        }

        public static bool Dressed => themed && page != null;

        private static void Dress(MultiPageUIManager ui)
        {
            if (themed) return;
            if (ui.panel == null) { Guide.UseOwnPage(true); return; }
            if (!logged) { Describe(ui); logged = true; }

            // the page: the window's picture on the notebook page (notebook_manual); nothing else is swapped
            page = null;
            foreach (Image img in ui.panel.GetComponentsInChildren<Image>(true))
            {
                if (img.sprite == null || InBooks(ui, img.transform)) continue;
                Rect r = img.sprite.rect;
                if (img.sprite.name.IndexOf("notebook_manual", StringComparison.OrdinalIgnoreCase) >= 0
                    || (Mathf.Abs(r.width - 314f) < 1f && Mathf.Abs(r.height - 402f) < 1f)) { page = img; break; }
            }
            Sprite ours = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, "gsx_guide_page", quiet: true);
            if (page != null && ours != null)
            {
                if (ours.texture != null) ours.texture.filterMode = FilterMode.Point;
                pageSprite = page.sprite;
                page.sprite = ours;
            }
            else
            {
                Gsx.Log.Warning("Gunsmith's Manual: " + (page == null ? "the window's page was not found" : "gsx_guide_page is missing")
                    + "; the pages get their own charcoal fill.");
                page = null;
            }
            Guide.UseOwnPage(page == null);

            if (ui.pageNumberText != null)
            {
                numberColor = ui.pageNumberText.color;
                ui.pageNumberText.color = Guide.DIM;
            }

            buttons.Clear();
            foreach (Selectable sel in ui.panel.GetComponentsInChildren<Selectable>(true))
            {
                if (InBooks(ui, sel.transform)) continue;
                foreach (Image img in sel.GetComponentsInChildren<Image>(true))
                {
                    if (img == page || img.sprite == null || InBooks(ui, img.transform)) continue;
                    Sprite l = Lighter(img.sprite);
                    if (l == null) continue;
                    buttons.Add((img, img.sprite, l));
                    img.sprite = l;
                }
            }
            themed = true;
        }

        private static void Undress(MultiPageUIManager ui)
        {
            if (!themed) return;
            // put back only what still shows our look: another mod may have dressed the window since
            Sprite ours = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, "gsx_guide_page", quiet: true);
            if (page != null && (ours == null || page.sprite == ours)) page.sprite = pageSprite;
            if (ui.pageNumberText != null && ui.pageNumberText.color == Guide.DIM) ui.pageNumberText.color = numberColor;
            foreach (var (img, sprite, l) in buttons)
                if (img != null && img.sprite == l) img.sprite = sprite;
            buttons.Clear();
            page = null;
            themed = false;
        }

        /// <summary>A copy of a sprite with every color 55% of the way to the cover's cream (gray button pictures would hardly
        /// show on the charcoal page). The game's textures are not readable, so the copy is read back from the GPU.</summary>
        private static Sprite Lighter(Sprite s)
        {
            if (light.TryGetValue(s, out Sprite done)) return done;
            Sprite result = null;
            try
            {
                Texture2D src = s.texture;
                Rect r = s.textureRect;
                int w = (int)r.width, h = (int)r.height;
                RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(src, rt);
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = src.filterMode, wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Color32[] px = tex.GetPixels32();
                Color32 cream = Guide.CREAM;
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a == 0) continue;
                    px[i] = new Color32((byte)(px[i].r + (cream.r - px[i].r) * 0.55f), (byte)(px[i].g + (cream.g - px[i].g) * 0.55f),
                        (byte)(px[i].b + (cream.b - px[i].b) * 0.55f), px[i].a);
                }
                tex.SetPixels32(px);
                tex.Apply(false, false); // kept readable: the game's buttons use alphaHitTestMinimumThreshold
                Vector2 pivot = new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height);
                result = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, s.pixelsPerUnit, 0, SpriteMeshType.FullRect, s.border);
                result.name = s.name + "_light";
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Gunsmith's Manual: button " + s.name + " kept as is (" + e.Message + ")");
            }
            light[s] = result;
            return result;
        }

        /// <summary>Logs the window's pictures and buttons outside the books once (diagnostics).</summary>
        private static void Describe(MultiPageUIManager ui)
        {
            var sb = new System.Text.StringBuilder("Gunsmith's Manual: book window parts:");
            foreach (Image img in ui.panel.GetComponentsInChildren<Image>(true))
            {
                if (InBooks(ui, img.transform)) continue;
                Rect r = img.rectTransform.rect;
                sb.Append("\n  ").Append(img.name).Append(" sprite=").Append(img.sprite != null ? img.sprite.name : "-")
                  .Append(" ").Append((int)r.width).Append("x").Append((int)r.height)
                  .Append(img.GetComponentInParent<Selectable>() != null ? " (button)" : "");
            }
            Gsx.Log.Log(sb.ToString());
        }
    }

    /// <summary>Whenever a manual opens: ours dresses the window, any other restores the game's look.</summary>
    [HarmonyPatch(typeof(MultiPageUIManager), "OpenUI", new[] { typeof(int) })]
    internal static class GuideThemePatch
    {
        private static Exception Cleanup(Exception error) => PatchGuard.Skip(error, nameof(GuideThemePatch));

        private static void Postfix(MultiPageUIManager __instance, int bookIndex) =>
            GuideTheme.Apply(__instance, bookIndex == Guide.BookIndex);
    }
}
