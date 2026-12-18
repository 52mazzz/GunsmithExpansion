using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    internal static class AppraisalGuide
    {
        private const string REVOLVER = "gsx_antique_revolver";
        private const string SNUB = "gsx_antique_snub";
        private const string CANNON = "gsx_antique_cannon";
        private const float INTRO_TOP = 224f; // Below the seal on BookHand's page art.
        private static readonly Rect RevolverCrop = new Rect(112, 118, 255, 160);
        private static readonly Rect SnubCrop = new Rect(116, 144, 220, 116);
        private static readonly Rect CannonCrop = new Rect(56, 128, 340, 145);
        private static readonly Rect RevolverStamp = new Rect(232, 128, 54, 34);
        private static readonly Rect SnubStamp = new Rect(228, 153, 54, 34);
        private static readonly Rect CannonStamp = new Rect(220, 172, 46, 30);
        private static readonly List<(TextMeshProUGUI label, Func<string> value)> texts =
            new List<(TextMeshProUGUI, Func<string>)>();
        private static GameObject book;

        public static void Open()
        {
            try
            {
                MultiPageUIManager ui = MultiPageUIManager.Instance;
                if (ui?.books == null) return;
                int index = book != null ? ui.books.IndexOf(book) : -1;
                if (index < 0) index = Build(ui);
                if (index < 0) return;
                foreach (var (label, value) in texts)
                {
                    Guide.ApplyFont(label);
                    label.text = value();
                }
                ui.OpenUI(index);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Antique revolver guide: " + e);
            }
        }

        private static int Build(MultiPageUIManager ui)
        {
            GameObject hand = ui.books.Find(entry => entry != null && entry.name == "BookHand");
            Transform first = hand != null ? hand.transform.Find("Page1") : null;
            if (first == null)
            {
                Gsx.Log.Warning("Antique revolver guide: hand guide template missing");
                return -1;
            }

            GameObject copy = UnityEngine.Object.Instantiate(hand, hand.transform.parent, false);
            copy.name = "GsxAntiqueRevolverGuide";
            copy.SetActive(false);
            try
            {
                Transform root = copy.transform;
                for (int i = root.childCount - 1; i > 0; i--)
                {
                    Transform extra = root.GetChild(i);
                    extra.SetParent(null, false);
                    UnityEngine.Object.Destroy(extra.gameObject);
                }

                texts.Clear();
                BasePage(PreparePage(root.GetChild(0), "appraisal_guide_base"));
                MakePage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_make"));
                ConditionPage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_condition"));
                SeriesPage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_series"));
                PartsPage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_parts"));
                AddonPage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_addons"));
                SetPage(PreparePage(UnityEngine.Object.Instantiate(first, root, false), "appraisal_guide_sets"));
                copy.AddComponent<AppraisalPageNumber>().Target = ui.pageNumberText;
                ui.books.Add(copy);
                book = copy;
                return ui.books.Count - 1;
            }
            catch
            {
                UnityEngine.Object.Destroy(copy);
                texts.Clear();
                throw;
            }
        }

        private static Transform PreparePage(Transform page, string heading)
        {
            TextMeshProUGUI title = page.Find("Title (1)").GetComponent<TextMeshProUGUI>();
            Place(title.rectTransform, 0, 54, 490, 39);
            Bind(title, () => Gsx.L("appraisal_guide_title"));
            page.Find("Text (TMP) (2)").gameObject.SetActive(false);
            page.Find("Section1").gameObject.SetActive(false);
            page.Find("Section1 (1)").gameObject.SetActive(false);
            Transform section = page.Find("Section0");
            section.Find("Text (TMP) (3)").gameObject.SetActive(false);
            Heading(page, heading, 125);
            return page;
        }

        private static void BasePage(Transform page)
        {
            Intro(page, "appraisal_guide_base_body", 60);
            ModelRow(page, 292, REVOLVER, RevolverCrop, 178,
                () => new object[] { LocHelper.GetLocalizedItem("item_revolver_name"), Appraisal.ReferenceValue("revolver") });
            ModelRow(page, 411, SNUB, SnubCrop, 212,
                () => new object[] { Gsx.L(Guns.SNUB_REVOLVER + "_name"), Appraisal.ReferenceValue(Guns.SNUB_REVOLVER) });
            ModelRow(page, 530, CANNON, CannonCrop, 254,
                () => new object[] { Gsx.L(Guns.HAND_CANNON + "_name"), Appraisal.ReferenceValue(Guns.HAND_CANNON) });
        }

        private static void ModelRow(Transform page, float y, string art, Rect crop, float width, Func<object[]> args)
        {
            Label(page, "appraisal_guide_model", -153, y + 33, 186, 47, true, args);
            float h = width * crop.height / crop.width;
            Draw(page, art, crop, 110, y + (110f - h) * 0.5f, width, "", "_series3");
        }

        private static void MakePage(Transform page)
        {
            Intro(page, "appraisal_guide_make_body", 60);
            string[] names = { "appraisal_make_original", "appraisal_make_alloy", "appraisal_make_copy" };
            for (int make = 0; make < 3; make++)
            {
                int m = make;
                Row(page, 292 + 119 * m, CANNON, CannonCrop, 254,
                    () => new object[] { Gsx.L(names[m]), Appraisal.SignedAdjustment(Appraisal.MAKE_ADJUSTMENT[m]) },
                    AntiqueInspect.MAKES[m], "_series3");
            }
        }

        private static void AddonPage(Transform page)
        {
            Intro(page, "appraisal_guide_addons_body", 60);
            Row(page, 292, REVOLVER, RevolverCrop, 178,
                () => new object[] { Gsx.L("appraisal_addon_trigger"), Appraisal.SignedAdjustment(Appraisal.TRIGGER_ADJUSTMENT) },
                "", "_trigger", "_series3");
            Row(page, 411, SNUB, SnubCrop, 212,
                () => new object[] { Gsx.L("appraisal_addon_ported"), Appraisal.SignedAdjustment(Appraisal.PORTED_ADJUSTMENT) },
                "", "_ported", "_series3");
        }

        private static void SetPage(Transform page)
        {
            Intro(page, "appraisal_guide_sets_body", 60);
            Label(page, "appraisal_guide_factor", 0, 290, 506, 32, true,
                () => new object[] { Gsx.L("appraisal_set_match"), Appraisal.SignedAdjustment(Appraisal.MATCH_SET_ADJUSTMENT) });
            Label(page, "appraisal_set_match_body", 0, 322, 506, 56);
            Label(page, "appraisal_guide_factor", 0, 388, 506, 32, true,
                () => new object[] { Gsx.L("appraisal_set_museum"), Appraisal.SignedAdjustment(Appraisal.MUSEUM_SET_ADJUSTMENT) });
            Label(page, "appraisal_set_museum_body", 0, 420, 506, 56);
            Heading(page, "appraisal_guide_minimum", 490);
            Label(page, "appraisal_guide_minimum_body", 0, 535, 506, 80);
        }

        /// <summary>A labelled drawing, as on the condition page: the value on the left, the gun on the right.</summary>
        private static void Row(Transform page, float y, string art, Rect crop, float width, Func<object[]> args,
            string bottom, params string[] layers)
        {
            Label(page, "appraisal_guide_factor", -153, y + 33, 186, 47, true, args);
            float h = width * crop.height / crop.width;
            Draw(page, art, crop, 110, y + (110f - h) * 0.5f, width, bottom, layers);
        }

        private static void ConditionPage(Transform page)
        {
            Intro(page, "appraisal_guide_condition_body", 60);
            string[] arts = { REVOLVER, SNUB, CANNON };
            Rect[] crops = { RevolverCrop, SnubCrop, CannonCrop };
            var rows = new (string id, Cond cond, string bottom, string[] layers)[]
            {
                ("poor", Cond.Poor, "_damage", new[] { "_series3" }),
                ("fair", Cond.Fair, "", new[] { "_wear", "_series3" }),
                ("good", Cond.Good, "", new[] { "_light", "_series3" }),
                ("excellent", Cond.Excellent, "", new[] { "_series3" }),
            };
            for (int r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                float y = 292 + 87 * r;
                Label(page, "appraisal_guide_factor", -192, y + 20, 140, 47, true,
                    () => new object[] { Condition(row.id), Appraisal.SignedAdjustment(Appraisal.ConditionAdjustment(row.cond)) });
                for (int g = 0; g < 3; g++)
                {
                    float h = 110f * crops[g].height / crops[g].width;
                    Draw(page, arts[g], crops[g], -60 + 117 * g, y + (87f - h) * 0.5f, 110, row.bottom, row.layers);
                }
            }
        }

        private static void SeriesPage(Transform page)
        {
            Intro(page, "appraisal_guide_series_body", 58);
            string[] arts = { REVOLVER, SNUB, CANNON };
            Rect[] stamps = { RevolverStamp, SnubStamp, CannonStamp };
            Heading(page, "appraisal_guide_numeral", 284);
            Heading(page, "appraisal_guide_symbol", 427);
            for (int series = 1; series <= 3; series++)
            {
                int number = series;
                float x = (series - 2) * 163;
                Draw(page, arts[series - 1], stamps[series - 1], x, 320, 115, "", "_series" + number);
                Label(page, "appraisal_guide_factor", x, 395, 146, 30, true,
                    () => new object[] { Gsx.Roman(number), Appraisal.SignedAdjustment(Appraisal.SERIES_ADJUSTMENT[number - 1]) });
                Draw(page, arts[series - 1], stamps[series - 1], x, 463, 115, "", "_symbol" + number);
            }
            Draw(page, CANNON, CannonStamp, -163, 546, 115, "", "_scrubbed");
            Label(page, "appraisal_guide_scrubbed", 82, 561, 320, 44, true,
                () => new object[] { Appraisal.SignedAdjustment(Appraisal.SCRUBBED_ADJUSTMENT) });
        }

        private static void PartsPage(Transform page)
        {
            Intro(page, "appraisal_guide_parts_body", 62);
            Draw(page, REVOLVER, RevolverCrop, -127, 294, 182, "", "_series2");
            Draw(page, REVOLVER, RevolverCrop, 127, 294, 182, "", "_parts", "_series2");
            Label(page, "appraisal_guide_original", -127, 411, 232, 44, true);
            Label(page, "appraisal_guide_replaced", 127, 411, 232, 44, true,
                () => new object[] { Appraisal.SignedAdjustment(Appraisal.REPLACED_ADJUSTMENT) });
            Heading(page, "appraisal_guide_example", 470);
            Label(page, "appraisal_guide_example_body", 0, 515, 506, 110, false, () =>
            {
                int baseValue = Appraisal.ReferenceValue(Guns.HAND_CANNON);
                return new object[] { Gsx.L(Guns.HAND_CANNON + "_name"), Condition("fair"), baseValue,
                    Appraisal.SignedAdjustment(Appraisal.ConditionAdjustment(Cond.Fair)),
                    Appraisal.SignedAdjustment(Appraisal.SERIES_ADJUSTMENT[1]),
                    Appraisal.SignedAdjustment(Appraisal.REPLACED_ADJUSTMENT),
                    Appraisal.Estimate(baseValue, new Appraisal.Antique(Cond.Fair, 2, replaced: true)) };
            });
        }

        private static string Condition(string id) => LocHelper.GetLocalizedMechanic("mech_condition_equip_" + id);

        private static void Intro(Transform page, string key, float height) => Label(page, key, 0, INTRO_TOP, 506, height);

        private static void Heading(Transform page, string key, float y)
        {
            TextMeshProUGUI style = page.Find("Section0/Section1Title").GetComponent<TextMeshProUGUI>();
            TextMeshProUGUI heading = UnityEngine.Object.Instantiate(style, page, false);
            style.transform.parent.gameObject.SetActive(false);
            Place(heading.rectTransform, 0, y, 530, 36);
            Bind(heading, () => Gsx.L(key));
        }

        private static void Label(Transform page, string key, float x, float y, float width, float height,
            bool centered = false, Func<object[]> args = null)
        {
            TextMeshProUGUI style = page.Find("Text (TMP) (2)").GetComponent<TextMeshProUGUI>();
            TextMeshProUGUI label = UnityEngine.Object.Instantiate(style, page, false);
            label.gameObject.SetActive(true);
            Place(label.rectTransform, x, y, width, height);
            label.alignment = centered ? TextAlignmentOptions.Center : TextAlignmentOptions.TopLeft;
            label.margin = Vector4.zero;
            label.enableWordWrapping = true;
            label.enableAutoSizing = true;
            label.fontSizeMin = 15;
            label.fontSizeMax = 20;
            Bind(label, () => args == null ? Gsx.L(key) : Gsx.L(key, args()));
        }

        private static void Bind(TextMeshProUGUI label, Func<string> value)
        {
            Gsx.DisableLocalizers(label.gameObject);
            label.raycastTarget = false;
            texts.Add((label, value));
        }

        /// <summary>bottom: the whole drawing ("", a make, or "_damage" which replaces the base), then the layers on top.</summary>
        private static void Draw(Transform page, string art, Rect crop, float x, float y, float width, string bottom, params string[] layers)
        {
            DrawLayer(page, art + bottom, crop, x, y, width);
            foreach (string layer in layers) DrawLayer(page, art + layer, crop, x, y, width);
        }

        private static void DrawLayer(Transform page, string key, Rect crop, float x, float y, float width)
        {
            Sprite sprite = AntiqueInspect.Load(key);
            if (sprite == null) return;
            Texture2D texture = sprite.texture;
            var image = new GameObject(key, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(page, false);
            Place(image.rectTransform, x, y, width, width * crop.height / crop.width);
            image.texture = texture;
            image.uvRect = new Rect(crop.x / texture.width, 1 - crop.yMax / texture.height,
                crop.width / texture.width, crop.height / texture.height);
            image.raycastTarget = false;
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }

    internal sealed class AppraisalPageNumber : MonoBehaviour
    {
        public TMP_Text Target;
        private bool wraps, autoSizes;
        private float size, min, max;

        private void OnEnable()
        {
            if (Target == null) return;
            wraps = Target.enableWordWrapping;
            autoSizes = Target.enableAutoSizing;
            size = Target.fontSize;
            min = Target.fontSizeMin;
            max = Target.fontSizeMax;
            Target.enableWordWrapping = false;
            Target.fontSizeMin = Mathf.Min(9f, size);
            Target.fontSizeMax = size;
            Target.enableAutoSizing = true;
        }

        private void OnDisable()
        {
            if (Target == null) return;
            Target.enableWordWrapping = wraps;
            Target.enableAutoSizing = autoSizes;
            Target.fontSizeMin = min;
            Target.fontSizeMax = max;
            Target.fontSize = size;
        }
    }
}
