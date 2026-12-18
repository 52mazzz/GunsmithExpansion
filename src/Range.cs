using System;
using System.Collections.Generic;
using UnityEngine;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's shooting range, a network upgrade after contract II. The day after it is bought Vex comes by the store to say
    /// so; at her armory the player clicks her, picks a gun in the game's choice window, then whose rounds to use in a
    /// dialogue. A turn on the lane costs FEE credits and one round of the gun's caliber (Vex's at 1.3 x value); the score of the
    /// mini-game (RangeGame) earns a proof mark: an innate item feature worth +5/+10/+15% of the gun's value.
    /// </summary>
    internal static class Range
    {
        public const string UPGRADE_ID = "GSX_VEX_RANGE";
        public const int UPGRADE_COST = 400;
        public const int FEE = 15;
        public const string MARK = "gsxProofMark";   // feature identifier and category
        public static readonly int[] MARK_PERCENT = { 0, 5, 10, 15 };

        private const string KEY_UNLOCK_DAY = "range_unlock_day";   // -1: not bought (or bought before this key existed)
        private const string KEY_VISIT_DAY = "range_visit_day";     // once-a-day guard of her store visit
        private const string KEY_TOLD = "range_told";               // she has told the player: no store visit any more
        private const string KEY_OFFERED = "range_offered";         // her first offer at the armory is done
        private const int VISIT_LINES = 4;

        public static bool Unlocked => ModHelper.IsNetworkUpgradeUnlocked(UPGRADE_ID);

        private static bool upgradeRegistered;

        public static void Register()
        {
            ModHook.OnGameLoadedInit += RegisterUpgrade;
            ModHook.OnNewGameStarted += OnNewGame;
            ModHook.OnGenerateCustomerNormal += OnGenerateCustomers;
            ModHook.OnGameLoadedLate += RefreshMarkTexts;
        }

        public static void Unregister()
        {
            // Progression.Unregister removes every network upgrade of the mod.
            upgradeRegistered = false;
            ModHook.OnGameLoadedInit -= RegisterUpgrade;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHook.OnGenerateCustomerNormal -= OnGenerateCustomers;
            ModHook.OnGameLoadedLate -= RefreshMarkTexts;
            OnLeave();
        }

        private static void OnNewGame(string scenarioId) => RegisterUpgrade();

        /// <summary>F9: the upgrade bought yesterday; her store visit and first offer come again.</summary>
        internal static string DevUnlock()
        {
            RegisterUpgrade();
            Progression.GrantContracts(2);
            NetworkUpgrade upgrade = ModHelper.GetNetworkUpgrade(UPGRADE_ID);
            if (upgrade == null) return "The range upgrade is not registered.";
            upgrade.state = 2;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_UNLOCK_DAY, StoreStation.GetDayCounter() - 1);
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_VISIT_DAY, -1);
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_TOLD, false);
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_OFFERED, false);
            return "Vex's range unlocked: she comes by tomorrow morning, or makes her offer at her armory tonight.";
        }

        /// <summary>Same timing as the contracts (Progression.RegisterContracts): AddNetworkUpgrade needs a game.</summary>
        private static void RegisterUpgrade()
        {
            EnsureIcon();
            if (upgradeRegistered) return;
            upgradeRegistered = true;
            ModHelper.AddNetworkUpgrade(Gsx.MOD_ID, UPGRADE_ID, UPGRADE_COST, "Gunsmith",
                title: Gsx.Localized("range_title"),
                description: () => Gsx.L("range_desc", FEE),
                onUnlock: () => ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_UNLOCK_DAY, StoreStation.GetDayCounter()),
                iconKey: Gsx.Sprite(ICON),
                prerequisites: new[] { Progression.ContractId(2) },
                alreadyBought: Gsx.Localized("range_bought"));
        }

        // ---- her store visit, the day after ------------------------------------------

        private static void OnGenerateCustomers(StoreClientManager manager)
        {
            if (!Unlocked || ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_TOLD, false)) return;
            int day = StoreStation.GetDayCounter();
            if (day <= ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_UNLOCK_DAY, -1)) return;   // the day after
            if (ModHelper.GetModDataInt(Gsx.MOD_ID, KEY_VISIT_DAY, -1) == day) return;
            ModHelper.SetModDataInt(Gsx.MOD_ID, KEY_VISIT_DAY, day);
            manager.AddClient(CreateVisit());
            Gsx.Log.Log("Vex comes by about her range today (day " + day + ").");
        }

        private static StoreClient CreateVisit()
        {
            ArmoryRecipes.Prepare();   // her portrait
            StoreClient client = new StoreClient();
            client.identifier = Gsx.MOD_ID + ".vex_range";
            client.displayName = Gsx.L("shop_vex_name");
            client.spriteName = VexIntro.SPRITE_KEY;
            client.clientFaction = "FACTION_BLACK_MARKET";
            client.nonShootable = true;
            client.isBargainAvailable = false;
            client.dismissable = false;
            client.clientIntent = StoreClient.ClientIntent.DIALOGUE;
            Dialogue d = client.mainDialogue.SetText(client.displayName, Gsx.L("range_visit_1"));
            for (int i = 2; i <= VISIT_LINES; i++) d = d.NextDialogue().SetText(client.displayName, Gsx.L("range_visit_" + i, FEE));
            d.SetEndAction(delegate
            {
                ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_TOLD, true);
                client.dismissable = true;
                DialogUIManager.Instance.CurrentClientLeave();
            });
            return client;
        }

        // ---- at the armory -------------------------------------------------------------

        private static GameObject clickTarget;
        private static bool talking;
        private static List<(GameItem, Action)> shownChoices;   // our list while the game's choice window shows it

        /// <summary>Called on arrival at the armory. True when Vex makes her first offer instead of her usual lines.</summary>
        internal static bool Arrive()
        {
            leaving = false;
            try
            {
                if (!Unlocked) return false;
                EnsureClickTarget();
                if (ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_OFFERED, false)) return false;
                bool told = ModHelper.GetModDataBool(Gsx.MOD_ID, KEY_TOLD, false);
                var lines = new List<string>();
                if (!VexPhone.CardGiven)
                {
                    VexPhone.GiveCard(atStore: false);
                    lines.Add(Gsx.L("shop_vex_card", VexPhone.NUMBER));
                }
                if (!told)   // she explains here what she would have said at the store
                {
                    lines.Add(Gsx.L("range_visit_2"));
                    lines.Add(Gsx.L("range_visit_3"));
                    lines.Add(Gsx.L("range_explain_fee", FEE));
                }
                lines.Add(Gsx.L("range_explain_sign"));   // later nights: a click on her
                // offered once her last line shows: cut off or left before, she explains again next time
                Offer(lines, "range_offer", afterLines: true, onLast: Offered);
                return true;
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Range: first offer failed: " + e);
                return false;
            }
        }

        internal static void OnLeave()
        {
            leaving = true;   // a lane closed now still marks the gun, but Vex says nothing
            try
            {
                if (CustomUIManager.Instance != null) CustomUIManager.Instance.CloseWindow(RangeGame.WINDOW);
                CloseChoices();
                EndTalk();
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range: closing failed: " + e.Message);
            }
            if (clickTarget != null)
            {
                UnityEngine.Object.Destroy(clickTarget);
                clickTarget = null;
            }
        }

        /// <summary>Vex is painted in the scene behind her grille: an invisible click area on her, like the price sheet
        /// (NightShop.EnsurePriceSheet). The scene is 960x540 at 100 px per unit, centered on 0,0; she spans 404-532 x
        /// 80-230 px.</summary>
        private static void EnsureClickTarget()
        {
            if (clickTarget != null) return;
            clickTarget = new GameObject("GsxVexRange");
            clickTarget.transform.position = new Vector3(-0.12f, 1.15f, 0f);
            clickTarget.AddComponent<BoxCollider2D>().size = new Vector2(1.28f, 1.5f);
            Interactable interactable = clickTarget.AddComponent<Interactable>();
            interactable.isControlable = false;
            interactable.doNotOutline = true;
            VexRangeClick click = clickTarget.AddComponent<VexRangeClick>();
            clickTarget.AddComponent<TooltipContainer>();
            try
            {
                click.AddHoverOutline(interactable);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range: Vex's hover outline could not be added: " + e.Message);
            }
        }

        /// <summary>A click on Vex stops her lines and opens the range.</summary>
        internal static void OnVexClicked()
        {
            try
            {
                if (!Unlocked || PlayerStore.Instance?.currentClientInstance == null) return;
                if (CustomUIManager.Instance != null && CustomUIManager.Instance.GetWindow(RangeGame.WINDOW) != null) return;
                Offered();
                Offer(new List<string>(), "range_pick");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Range: opening failed: " + e);
            }
        }

        /// <summary>Offer made (her store visit too, when the armory came first).</summary>
        private static void Offered()
        {
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_OFFERED, true);
            ModHelper.SetModDataBool(Gsx.MOD_ID, KEY_TOLD, true);
        }

        /// <summary>Her line, then the guns the player has on them in the game's choice window (24x12: the dialogue's
        /// three choice bubbles could not list them). afterLines: the window opens with her last line, not at once; onLast
        /// as her last line shows.</summary>
        private static void Offer(List<string> lines, string askKey, bool afterLines = false, Action onLast = null)
        {
            NightShop.StopTalking();
            EndTalk();
            List<GameItem> guns = Guns(out int gold);
            if (guns.Count == 0)
            {
                lines.Add(Gsx.L(gold > 0 ? "range_all_gold" : "range_no_gun"));
                NightShop.SayInTurn(lines, onLast);
                return;
            }
            lines.Add(Gsx.L(askKey));
            if (afterLines)
            {
                NightShop.SayInTurn(lines, () => { onLast?.Invoke(); ShowGuns(guns); });
                return;
            }
            NightShop.SayInTurn(lines);
            ShowGuns(guns);
        }

        private static void ShowGuns(List<GameItem> guns)
        {
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (shop == null) return;
            var response = new StoreResponse
            {
                identifier = Gsx.MOD_ID + ".range",
                title = Gsx.L("range_window_title", FEE),
                closable = true,
                choices = new List<(GameItem, Action)>(),
            };
            foreach (GameItem gun in guns)
            {
                GameItem g = gun;
                GameItem proxy = Proxy(g);
                if (proxy == null) continue;
                int[] need = RangeGame.Needed(g);
                string desc = Gsx.L("range_choice_desc", need[0], need[1], need[2]);
                int grade = MarkOf(g);
                if (grade > 0) desc += "\n" + Gsx.L("range_choice_mark", Gsx.L("range_grade_" + grade));
                response.choices.Add(EmporiumEntry.PrepChoice(proxy, g.GetDisplayName(), isRealItem: true, desc, null, null, () => PickGun(g)));
            }
            shop.ShowResponseWindow(response);
            shownChoices = response.choices;
        }

        /// <summary>A stand-in with the gun's picture (the game's backpack choice does the same): the real gun is not moved.</summary>
        private static GameItem Proxy(GameItem gun)
        {
            try
            {
                GameItem proxy = DirectoryMaster.Item("");
                if (gun.useSpriteFromMod) proxy.SetSpriteAndShapeFromMod(gun.spriteAtlasPath, gun.spritePath);
                else proxy.SetSpriteAndShape(gun.spriteAtlasPath, gun.spritePath);
                proxy.SetValue(gun.GetCurrentValue(useRetailMarkup: false, withChild: true, includeEvents: true, forceMarkup: false, 0L));
                return proxy;
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range: no picture for " + gun.identifier + ": " + e.Message);
                return null;
            }
        }

        private static void CloseChoices()
        {
            // closed with its X, the window may since show another choice (the game's, another mod's): leave that one
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (shownChoices != null && shop != null && ReferenceEquals(shop.choices, shownChoices)) shop.HideResponseWindow();
            shownChoices = null;
        }

        private static void EndTalk()
        {
            if (!talking) return;
            talking = false;
            DialogUIManager.Instance?.InterruptDialog();
            DialogUIManager.Instance?.HideChoiceBubble();
        }

        /// <summary>Whose rounds: three choices, the game's dialogue bubbles.</summary>
        private static void PickGun(GameItem gun)
        {
            try
            {
                CloseChoices();
                NightShop.StopTalking();
                if (!Reachable(gun)) return;
                int caliber = Caliber(gun);
                List<GameItem> own = Rounds(caliber);
                int vexPrice = VexRoundPrice(caliber);
                string name = Gsx.L("shop_vex_name");

                Dialogue ask = new Dialogue();
                ask.SetText(name, Gsx.L("range_ammo", gun.GetDisplayName(), FEE, GunHelper.GetCaliberName(caliber)));
                Dialogue useOwn = new Dialogue().SetText("PLAYER", Gsx.L("range_own_ammo", own.Count, FEE));
                Dialogue useVex = new Dialogue().SetText("PLAYER", vexPrice > 0 ? Gsx.L("range_vex_ammo", FEE + vexPrice) : Gsx.L("range_vex_none"));
                Dialogue no = new Dialogue().SetText("PLAYER", Gsx.L("range_not_tonight"));
                foreach (Dialogue line in new[] { useOwn, useVex, no }) line.SetEndAction(Gsx.EndConversation);
                ask.AddChoice(DirectoryMaster.Item("$"), "", "", useOwn, () => Start(gun, vexRounds: false),
                        () => own.Count > 0 && Gsx.Cash >= FEE)
                    .AddChoice(DirectoryMaster.Item("$"), "", "", useVex, () => Start(gun, vexRounds: true),
                        () => vexPrice > 0 && Gsx.Cash >= FEE + vexPrice)
                    .AddChoice(DirectoryMaster.Item("$"), "", "", no, () => talking = false);
                DialogUIManager ui = DialogUIManager.Instance;
                if (ui == null) return;
                talking = true;
                ui.StartDialogue(ask, forcedStart: true);
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Range: rounds choice failed: " + e);
            }
        }

        /// <summary>Checks again (the bubbles can wait), opens the lane, then pays and takes the round: no lane, no payment.</summary>
        private static void Start(GameItem gun, bool vexRounds)
        {
            talking = false;
            try
            {
                if (!Reachable(gun)) return;
                int caliber = Caliber(gun);
                int cost = FEE;
                bool reloaded = false;
                GameItem round = null;
                if (vexRounds)
                {
                    int price = VexRoundPrice(caliber);
                    if (price <= 0 || Gsx.Cash < FEE + price) return;
                    cost += price;
                    reloaded = VexRoundId(caliber).EndsWith("_reload", StringComparison.Ordinal);   // her .22 and 10 mm are reloads
                }
                else
                {
                    List<GameItem> own = Rounds(caliber);
                    if (own.Count == 0 || Gsx.Cash < FEE) return;
                    round = own[0];   // the cheapest
                    reloaded = round.identifier != null && round.identifier.EndsWith("_reload", StringComparison.Ordinal);
                }
                pendingLine = null;
                if (!RangeGame.Show(gun, reloaded, score => Finish(gun, score), OnLaneClosed)) return;
                round?.Destroy();
                PlayerStore.Instance.ModCash(-cost);
                Gsx.Log.Log("Range run: " + gun.identifier + ", " + cost + " credits, " + (vexRounds ? "Vex's" : "own") + " round.");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Range: run failed: " + e);
            }
        }

        private static string pendingLine;
        private static bool leaving;

        /// <summary>The mark goes on as soon as the score is known; Vex says it once the lane is closed (her bubble is
        /// under the lane's shade).</summary>
        private static void Finish(GameItem gun, int score)
        {
            try
            {
                int earned = RangeGame.Grade(gun, score);
                int had = MarkOf(gun);
                if (earned == 0) pendingLine = Gsx.L("range_result_0", score);
                else if (earned <= had) pendingLine = Gsx.L("range_result_keep", score, Gsx.L("range_grade_" + had));
                else
                {
                    SetMark(gun, earned);
                    pendingLine = Gsx.L("range_result_" + earned, score);
                }
                Gsx.Log.Log("Range result: " + gun.identifier + " scored " + score + ", grade " + earned + " (had " + had + ").");
            }
            catch (Exception e)
            {
                Gsx.Log.Error("Range: result failed: " + e);
            }
        }

        private static void OnLaneClosed()
        {
            string line = pendingLine;
            pendingLine = null;
            if (line == null || leaving || PlayerStore.Instance?.currentClientInstance == null) return;
            // the choice's pending ContinueConversation would end the conversation and hide her line: cancel it first
            DialogUIManager.Instance?.InterruptDialog();
            NightShop.SayInTurn(new List<string> { line });
        }

        // ---- guns and rounds on the player ------------------------------------------------

        /// <summary>Everything the player has at the armory: their inventory, the counters, the afterhour bag.</summary>
        private static List<GameItem> Carried()
        {
            var items = new List<GameItem>();
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (shop == null) return items;
            foreach (GameGridInventory inv in new[] { shop.invElement, shop.backInvinvElementCounter, shop.backInvinvElement, shop.frontInvinvElement })
            {
                if (inv == null) continue;
                foreach (GameItem item in GraphUtils.FindAllChildrenType<GameItem>(inv))
                    if (item != null && GeneralHelper.IsItemOwned(item)) items.Add(item);
            }
            items.AddRange(shop.GetAllAfterhourOwnedItems());
            return items;
        }

        public static bool IsGun(GameItem item) =>
            item != null && item.IsTag("GUN_CURRENT_ACCURACY_TAG") && item.IsTag("GUN_CALIBER_TAG") && !item.IsTag("AMMUNITION");

        /// <summary>Guns to test, by name then most valuable first; gold-marked ones are counted apart (nothing left to earn).</summary>
        private static List<GameItem> Guns(out int gold)
        {
            gold = 0;
            var guns = new List<GameItem>();
            foreach (GameItem item in Carried())
            {
                if (!IsGun(item) || guns.Contains(item)) continue;
                if (MarkOf(item) >= 3) gold++;
                else guns.Add(item);
            }
            guns.Sort((a, b) =>
            {
                int byName = string.Compare(a.GetDisplayName(), b.GetDisplayName(), StringComparison.CurrentCulture);
                return byName != 0 ? byName : b.unitValue.CompareTo(a.unitValue);
            });
            return guns;
        }

        private static bool Reachable(GameItem gun) => gun != null && Carried().Contains(gun);

        private static int Caliber(GameItem gun) => gun.GetTagReadonly("GUN_CALIBER_TAG").GetInt();

        /// <summary>The player's loose rounds of a caliber, cheapest first (packed ammo boxes and their rounds are left whole).</summary>
        private static List<GameItem> Rounds(int caliber)
        {
            var rounds = new List<GameItem>();
            foreach (GameItem item in Carried())
            {
                GameItem holder = GraphUtils.FindParentType<GameItem>(item);
                if (item.IsTag("AMMUNITION") && item.IsTag("GUN_CALIBER_TAG") && !AmmoBoxHelper.IsAmmoBox(item)
                    && (holder == null || !AmmoBoxHelper.IsAmmoBox(holder))
                    && item.GetTagReadonly("GUN_CALIBER_TAG").GetInt() == caliber && !rounds.Contains(item))
                    rounds.Add(item);
            }
            rounds.Sort((a, b) => a.unitValue.CompareTo(b.unitValue));
            return rounds;
        }

        /// <summary>Her cheapest round of a caliber on her board; null for another mod's caliber.</summary>
        private static string VexRoundId(int caliber)
        {
            switch (caliber)
            {
                case 22: return Ammo.AMMO_22_RELOAD;
                case 10: return Ammo.AMMO_10_RELOAD;
                case 45: return Ammo.AMMO_45;
                case 12: return Ammo.AMMO_12;
                default: return null;
            }
        }

        /// <summary>Vex's round of a caliber: her cheapest of it at her board price (NightShop.ApplyPrice); 0 when
        /// she has none (another mod's caliber).</summary>
        private static int VexRoundPrice(int caliber)
        {
            string id = VexRoundId(caliber);
            if (id == null) return 0;
            int basePrice = NightShop.BasePrice(id);
            if (basePrice <= 0) return 0;
            GameItem probe = Gsx.Make(id);
            if (probe == null) return 0;
            // priced like her board item: her lines, then the game's market events (the tooltip's Est. Value)
            NightShop.ApplyPrice(probe, basePrice);
            int price = (int)probe.GetCurrentValue(useRetailMarkup: false, withChild: true, includeEvents: true, forceMarkup: false, 0L);
            probe.Destroy();
            return price;
        }

        // ---- the proof mark --------------------------------------------------------------

        /// <summary>0 none, 1 bronze, 2 silver, 3 gold.</summary>
        public static int MarkOf(GameItem gun)
        {
            ItemFeature f = gun?.FindItemFeatureByCategory(MARK);
            return f == null ? 0 : Mathf.Clamp(f.customIntValue1, 0, 3);
        }

        /// <summary>An innate feature like the gun's condition: it adds its percent to the value, shows in the tooltip and
        /// the negotiation screen, and is saved with the gun. A better grade replaces it.</summary>
        private static void SetMark(GameItem gun, int grade)
        {
            gun.RemoveFeatureByCategory(MARK);
            ItemFeature mark = new ItemFeature(ItemFeature.FeatureType.Normale);
            mark.identifier = MARK;
            mark.category = MARK;
            mark.valueStage = ItemFeature.ValueStage.Innate;
            mark.isFeatureMatch = true;
            mark.isExposable = false;
            mark.customIntValue1 = grade;
            mark.SetValueModifier(MARK_PERCENT[grade]);
            mark.SetPreExposedValueMod(MARK_PERCENT[grade]);
            SetMarkText(mark, grade);
            gun.AddItemFeature(mark);
        }

        private static void SetMarkText(ItemFeature mark, int grade)
        {
            string label = Gsx.L("proof_mark", Gsx.L("range_grade_" + grade));
            mark.SetPublicDisplay(label);
            mark.SetActualDisplay(label);
        }

        /// <summary>The save keeps the mark's label in the language it was made in: put the current one back on load.</summary>
        private const string ICON = "gsx_net_range";

        /// <summary>Until the range has its own icon: the game's gun shop sign, copied from the player's game (nothing
        /// shipped). Without it the network shows its default icon.</summary>
        private static void EnsureIcon()
        {
            try
            {
                LoadedMod mod = Gsx.Mod;
                if (mod == null || mod.Sprites.ContainsKey(ICON)) return;
                Sprite sign = PixelUtil.FindLoaded("gun_sign", 32, 32, s => !Gsx.IsModSprite(s));
                if (sign == null) return;
                Color32[] px = PixelUtil.ReadMatching(sign, 32, 32, 0u, out bool _);
                if (px != null) mod.Sprites[ICON] = PixelUtil.MakeSprite(ICON, px, 32, 32);
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Range icon not made: " + e.Message);
            }
        }

        private static void RefreshMarkTexts()
        {
            EnsureIcon();
            if (EmporiumEntry.Instance == null) return;
            foreach (GameItem item in EmporiumEntry.Instance.GetAllItems())
            {
                ItemFeature mark = item?.FindItemFeatureByCategory(MARK);
                if (mark != null) SetMarkText(mark, Mathf.Clamp(mark.customIntValue1, 1, 3));
            }
        }
    }

    /// <summary>Click on Vex at her armory (Interactable calls IClickable.OnClick).</summary>
    internal class VexRangeClick : TooltipInterface, IClickable
    {
        private Interactable interactable;
        private SpriteRenderer hoverOutline;

        internal void AddHoverOutline(Interactable target)
        {
            Sprite sprite = ArmoryRecipes.GetVexHoverOutline(out Vector3 position);
            if (sprite == null) return;

            interactable = target;
            var overlay = new GameObject("GsxVexHoverOutline");
            overlay.transform.SetParent(transform);
            overlay.transform.position = position;
            hoverOutline = overlay.AddComponent<SpriteRenderer>();
            hoverOutline.enabled = false;
            hoverOutline.sprite = sprite;
            hoverOutline.sortingOrder = 22;   // above the armory and its neon overlay
        }

        private void LateUpdate()
        {
            if (hoverOutline == null) return;
            hoverOutline.enabled = !Interactable.isPaused && Interactable.currentHoveringInteractable == interactable
                && PlayerStore.IsInstanceExist() && !PlayerStore.Instance.cinematicMode
                && PlayerStore.Instance.currentClientInstance != null;
        }

        public override string GetTooltip() => Gsx.L("range_vex_hover");

        public override bool IsTooltipEnabled() => true;

        public void OnClick() => Range.OnVexClicked();
    }
}
