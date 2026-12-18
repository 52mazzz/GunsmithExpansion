using System;
using UnityEngine;
using UnityEngine.UI;
using Cond = ItemFeatureList.EquipmentCondition;

namespace GunsmithExpansion
{
    /// <summary>
    /// The inspection window draws each game appraisal item from full-canvas layers (AppHandUI, RibwichUI) and has no
    /// entry for mod items (no hook either). This watcher shows an antique gun the same way while one is inspected:
    /// a copy of the hand view (same place, same magnifier counter-move), its own layers inside. The game's views are
    /// never touched.
    /// </summary>
    internal class AntiqueInspect : MonoBehaviour
    {
        private const int LAYERS = 6;   // gun, wear, replaced parts, match hammer, ported barrel, stamp
        private static readonly Vector3 GLASS_START = new Vector3(-20f, 0f, 0f);   // InspectionUIManager.OpenUI

        private static AntiqueInspect instance;

        private GameObject small, large;
        private Image[] smallLayers, largeLayers;
        private GameItem shown;

        public static void Begin()
        {
            if (instance != null) return;
            var go = new GameObject("gsx_antique_inspect");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AntiqueInspect>();
        }

        public static void End()
        {
            if (instance == null) return;
            if (instance.small != null) Destroy(instance.small);
            if (instance.large != null) Destroy(instance.large);
            Destroy(instance.gameObject);
            instance = null;
        }

        private void Update()
        {
            try
            {
                InspectionUIManager ui = InspectionUIManager.Instance;
                GameItem item = ui != null && ui.panel != null && ui.panel.activeSelf ? ui.currentInspectingItem : null;
                if (!Appraisal.IsAntique(item)) item = null;
                if (item != shown)
                {
                    shown = item;
                    if (item == null) Hide();
                    else Show(ui, item);
                }
                // OpenUI puts the magnifier back without telling us: follow it like the game's own large views.
                if (shown != null && large != null && ui.magnifyingGlass != null
                    && ui.magnifyingGlass.transform.localPosition == GLASS_START)
                    large.transform.localPosition = ui.appHandUILarge.transform.localPosition;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Antique inspection: " + e);
                Hide();
                enabled = false;
            }
        }

        private void Hide()
        {
            if (small != null) small.SetActive(false);
            if (large != null) large.SetActive(false);
        }

        private void Show(InspectionUIManager ui, GameItem gun)
        {
            if (small == null || large == null)
            {
                small = Copy(ui.appHandUISmall, out smallLayers);
                large = Copy(ui.appHandUILarge, out largeLayers);
            }
            string[] keys = Keys(gun);
            Sprite[] sprites = new Sprite[LAYERS];
            for (int i = 0; i < LAYERS; i++) sprites[i] = keys[i] == null ? null : Load(keys[i]);
            if (sprites[0] == null)   // drawing missing: the window stays as the game leaves it
            {
                Gsx.Log.Warning("Antique inspection: no drawing '" + keys[0] + "' (Textures/Paper not installed?)");
                Hide();
                return;
            }
            Fill(smallLayers, sprites);
            Fill(largeLayers, sprites);
            large.transform.localPosition = ui.appHandUILarge.transform.localPosition;
            small.SetActive(true);
            large.SetActive(true);
        }

        /// <summary>Our own copy of a game view: its transform and counter-move, our layers, nothing of the hand.</summary>
        private static GameObject Copy(AppHandUI view, out Image[] layers)
        {
            GameObject copy = Instantiate(view.gameObject, view.transform.parent);
            copy.name = "gsx_antique_" + view.gameObject.name;
            copy.transform.SetSiblingIndex(view.transform.GetSiblingIndex() + 1);   // same depth as the view, under the lens rim
            AppHandUI hand = copy.GetComponent<AppHandUI>();
            GameObject template = hand.steelHands[0];
            foreach (var list in new[] { hand.steelHands, hand.steelAddons, hand.steelFullInterfaces, hand.steelSymbolInterfaces,
                hand.carbonHands, hand.carbonAddons, hand.carbonFullInterfaces, hand.carbonSymbolInterfaces,
                hand.goldHands, hand.goldAddons, hand.goldFullInterfaces, hand.goldSymbolInterfaces })
                if (list != null) foreach (GameObject g in list) if (g != null) g.SetActive(false);   // as AppHandUI.DisableAll
            layers = new Image[LAYERS];
            for (int i = 0; i < LAYERS; i++)
            {
                GameObject layer = Instantiate(template, template.transform.parent);
                layer.name = "gsx_layer_" + i;
                layer.transform.SetAsLastSibling();
                layers[i] = layer.GetComponent<Image>();
            }
            Destroy(hand);
            copy.SetActive(false);
            return copy;
        }

        private static void Fill(Image[] layers, Sprite[] sprites)
        {
            for (int i = 0; i < LAYERS; i++)
            {
                layers[i].sprite = sprites[i];
                layers[i].gameObject.SetActive(sprites[i] != null);
            }
        }

        internal static Sprite Load(string key)
        {
            Sprite s = CustomUIManager.Instance?.GetModSprite(Gsx.MOD_ID, key, quiet: true);
            if (s != null && s.texture != null) s.texture.filterMode = FilterMode.Point;   // paper sprites load bilinear
            return s;
        }

        internal static readonly string[] MAKES = { "", "_alloy", "_copy" };

        /// <summary>Layer sprite names, bottom to top (null: no layer).</summary>
        internal static string[] Keys(GameItem gun)
        {
            string model = gun.identifier == Guns.SNUB_REVOLVER ? "snub" : gun.identifier == Guns.HAND_CANNON ? "cannon" : "revolver";
            string root = "gsx_antique_" + model;
            Appraisal.Antique a = Appraisal.Read(gun);
            return new[]
            {
                root + MAKES[a.Make] + (a.Condition == Cond.Poor ? "_damage" : ""),   // whole drawing, like the game's damaged hands
                a.Condition == Cond.Fair ? root + "_wear" : a.Condition == Cond.Good ? root + "_light" : null,
                a.Replaced ? root + "_parts" : null,
                a.Trigger ? root + "_trigger" : null,
                a.Ported ? root + "_ported" : null,
                root + (a.Scrubbed ? "_scrubbed" : (a.Symbol ? "_symbol" : "_series") + a.Series),
            };
        }
    }
}
