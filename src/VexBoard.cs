using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GunsmithExpansion
{
    /// <summary>
    /// Vex's board in pages, so no item is left out. The board is the store's front counter (14 x 21 at night); the game
    /// reads that grid everywhere and it cannot scroll, so extra pages live in hidden grid windows of the same size
    /// (DirectoryUtils.CreateGridWindow). The wheel, the page tab or the scroll bar swaps their items with the board's.
    /// </summary>
    internal static class VexBoard
    {
        private sealed class Page
        {
            public PixelWindow window;
            public GameGridInventory grid;
        }

        private static readonly List<Page> pages = new List<Page>();
        private static int current;
        private static int hung;   // items hung by the last Hang

        internal static int PageCount => pages.Count;

        /// <summary>True while a page other than the one on the board still holds an item of hers (not the player's).</summary>
        internal static bool HasHiddenStock()
        {
            for (int i = 0; i < pages.Count; i++)
            {
                if (i == current || pages[i].grid?.childItems == null) continue;
                foreach (GameItem item in pages[i].grid.childItems)
                {
                    if (item != null && !GeneralHelper.IsItemOwned(item)) return true;
                }
            }
            return false;
        }

        /// <summary>Hangs the sections in order, each from a new page; within a section, first fit, so big items find room. Shows page 1.</summary>
        internal static void Hang(List<List<(GameItem item, int basePrice)>> sections, Action<GameItem, int> price)
        {
            Reset();
            hung = 0;
            int offers = 0;
            foreach (var section in sections) offers += section.Count;
            EmporiumEntry shop = EmporiumEntry.Instance;
            GameGridInventory board = shop.frontInvinvElement;
            Narrow(board);
            pages.Add(NewPage(board));
            current = 0;
            bool used = false;   // the board holds an offer of this hanging
            foreach (var section in sections)
            {
                var queue = section;
                while (queue.Count > 0)
                {
                    if (used)   // a new page
                    {
                        MoveAll(board, pages[current].grid);
                        pages.Add(NewPage(board));
                        current = pages.Count - 1;
                        used = false;
                    }
                    queue = HangPage(board, queue, price, out used);
                }
            }
            if (pages.Count > 1)
            {
                Show(0);
                EnsureWheel();
            }
            UpdateLabel();
            // Always logged, so the game log tells whether her board was filled.
            if (hung > 0) Gsx.Log.Log("Vex's board: " + hung + " items on " + pages.Count + " page(s).");
            else Gsx.Log.Error("Vex's board is empty (" + offers + " offers, counter " + board.inventoryShape.width + "x" + board.inventoryShape.height + ").");
        }

        /// <summary>Hangs every queued item that fits and returns the rest; items that fit nowhere on an empty page are destroyed.</summary>
        private static List<(GameItem item, int basePrice)> HangPage(GameGridInventory board,
            List<(GameItem item, int basePrice)> queue, Action<GameItem, int> price, out bool used)
        {
            var next = new List<(GameItem item, int basePrice)>();
            int placed = 0;
            foreach (var e in queue)
            {
                // One item that fails is left out, not the rest of the board.
                try
                {
                    if (!GraphUtils.CanAccept(board, e.item))
                    {
                        next.Add(e);
                        continue;
                    }
                    if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(e.item, isOwend: false, isStolen: false, ignorePerk: true))
                    {
                        Gsx.Log.Warning("Vex's board refused " + e.item.identifier + ".");
                        continue;
                    }
                    price(e.item, e.basePrice);
                    placed++;
                    hung++;
                }
                catch (Exception ex)
                {
                    Gsx.Log.Error("Vex's board: " + e.item?.identifier + " left out: " + ex);
                    e.item?.Destroy();   // never on sale without her price
                }
            }
            used = placed > 0;
            if (placed == 0 && next.Count > 0)   // bigger than an empty page (cannot happen with her stock)
            {
                foreach (var e in next)
                {
                    Gsx.Log.Warning("Too big for Vex's board: " + e.item.identifier + ".");
                    e.item.Destroy();
                }
                next.Clear();
            }
            return next;
        }

        /// <summary>
        /// The painted board is 14 columns wide, so the scroll bar takes the last one. SetShape does not move items: what the player
        /// left in that column is moved first. NightShop.Leave restores the store's 18 x 4 counter (ResetFrontCounterGrid).
        /// </summary>
        private static void Narrow(GameGridInventory board)
        {
            int cols = board.inventoryShape.width - 1, rows = board.inventoryShape.height;
            if (cols < 1) return;
            var moved = new List<GameItem>();
            foreach (GameItem item in board.childItems.ToList())
            {
                if (item.modifiedShape == null || item.modifiedShape.maxX < cols) continue;
                item.CloseContentWindow(includeChildren: true);
                board.Expel(item);
                moved.Add(item);
            }
            board.SetShape(cols, rows);
            foreach (GameItem item in moved)
            {
                if (GraphUtils.TryAcceptAll(board, item) != 0 || item.parentInventory == null) GraphUtils.EmporiumTryAdd(item);
            }
        }

        /// <summary>Turns to a page: the board's items go to the current page's hidden grid, the page's come out.</summary>
        internal static void Show(int to)
        {
            if (to < 0 || to >= pages.Count || to == current) return;
            if (ItemMouseDragHandler.current != null && ItemMouseDragHandler.current.IsDraggingItem) return;
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (shop == null) return;
            GameGridInventory board = shop.frontInvinvElement;
            MoveAll(board, pages[current].grid);
            current = to;
            MoveAll(pages[to].grid, board);   // OnAddedToClientArea puts her price back
            UpdateLabel();
        }

        internal static void Next() => Show(current + 1 < pages.Count ? current + 1 : 0);

        internal static void OnWheel(Vector2 delta, Vector2 mouse)
        {
            if (pages.Count < 2 || delta.y == 0f) return;
            EmporiumEntry shop = EmporiumEntry.Instance;
            if (shop == null || RenderHandler.RaycastFindParentElement<PixelWindow>(mouse) != shop.frontInvWindow) return;
            Show(delta.y < 0f ? current + 1 : current - 1);
        }

        /// <summary>On leaving: hidden pages are emptied; Vex's unsold stock is destroyed (ClearFrontInv), the player's items are returned.</summary>
        internal static List<GameItem> Close()
        {
            var owned = new List<GameItem>();
            for (int i = 0; i < pages.Count; i++)
            {
                Page page = pages[i];
                try
                {
                    foreach (GameItem item in page.grid.childItems.ToList())
                    {
                        item.CloseContentWindow(includeChildren: true);
                        page.grid.Expel(item);
                        if (GeneralHelper.IsItemOwned(item)) owned.Add(item);
                        else item.Destroy();
                    }
                    page.window.Destroy();
                }
                catch (Exception e)
                {
                    Gsx.Log.Warning("Vex's board page " + (i + 1) + " could not be emptied: " + e.Message);
                }
            }
            pages.Clear();
            current = 0;
            DestroyChrome();
            return owned;
        }

        /// <summary>A visit that ended without Leave (scene reloaded): its windows went with the scene.</summary>
        private static void Reset()
        {
            if (pages.Count > 0) Close();
        }

        private static Page NewPage(GameGridInventory like)
        {
            var (window, grid) = DirectoryUtils.CreateGridWindow(like.inventoryShape.width, like.inventoryShape.height);
            window.Hide();
            return new Page { window = window, grid = grid };
        }

        private static void MoveAll(GameInventory from, GameInventory to)
        {
            foreach (GameItem item in from.childItems.ToList()) Move(item, from, to);
        }

        /// <summary>Same cells, rotation and flip in the other grid (both have the board's size). Never loses an item.</summary>
        private static void Move(GameItem item, GameInventory from, GameInventory to)
        {
            GridShape shape = item.modifiedShape?.Clone();
            item.CloseContentWindow(includeChildren: true);
            from.Expel(item);
            if (shape != null && PlaceAt(item, to, shape)) return;
            if (GraphUtils.TryAcceptAll(to, item) == 0 && item.parentInventory == to) return;
            if (shape != null && PlaceAt(item, from, shape)) return;   // stays where it was
            GraphUtils.TryAcceptAll(from, item);
            if (item.parentInventory == null) GraphUtils.EmporiumTryAdd(item);
        }

        /// <summary>Copy of the private GraphUtils.PlaceAtShape.</summary>
        private static bool PlaceAt(GameItem item, GameInventory inv, GridShape shape)
        {
            int n = item.unitCount;
            var marker = new SlotMarker { item = item, inventory = inv, itemGridShape = shape, numTransfer = n };
            return marker.TryAcceptOnce() >= n;
        }

        // ---- page tab above the board, scroll bar beside it, and the wheel ------------------------------
        // Built from the game's own window pieces (PixelWindow, GameGridScrollableInventory), in the board grid's pixel space.

        private static TreeNodeRender tabFrame, tab, tabText, bar, thumb;
        private static bool reported;
        private const int PAD = 3, BAR_W = 8, MIN_THUMB = 6, TAB_H = 14, FRAME = 2;

        // Keep the board on its painted frame when it fits; in a smaller window keep the last column and the tab on screen.
        internal static Vector2 Position(int width, int height)
        {
            int cell = UISettings.current.gridSize;
            int boardWidth = Mathf.Max(14 * cell, 13 * cell + PAD + BAR_W + 2);
            int tabTop = TAB_H + PAD + FRAME;
            float left = Mathf.Clamp(width / 100 * 78.5f, PAD, Mathf.Max(PAD, width - boardWidth - PAD));
            float top = Mathf.Clamp(height / 100 * 10, tabTop, Mathf.Max(tabTop, height - 21 * cell - PAD));
            return new Vector2(left, -top);
        }

        private static void UpdateLabel()
        {
            bool show = pages.Count > 1;
            try
            {
                if (show && tab == null) MakeChrome();
                foreach (TreeNodeRender n in new[] { tabFrame, tab, tabText, bar, thumb })
                    if (n != null) n.gameObject.SetActive(show);
                if (!show || tab == null) return;
                GameGridInventory board = EmporiumEntry.Instance.frontInvinvElement;
                int cell = UISettings.current.gridSize;
                int w = board.inventoryShape.width * cell, h = board.inventoryShape.height * cell;

                // Tab: centered above the board like a window header (PixelWindow's topDragBorder, topTitleBackground, titleText).
                tabText.text.text = Gsx.L("shop_board_page", current + 1, pages.Count);
                tabText.text.ForceMeshUpdate();
                float textW = Mathf.Clamp(tabText.text.preferredWidth, 8f, w - 2 * FRAME - 12);
                int tabW = Mathf.CeilToInt(textW) + 12;
                int tabX = (w - tabW) / 2;
                int top = TAB_H + PAD + FRAME;
                tabFrame.rectTransform.sizeDelta = new Vector2(tabW + 2 * FRAME, TAB_H + 2 * FRAME);
                tabFrame.rectTransform.anchoredPosition = new Vector2(tabX - FRAME, top);
                tab.rectTransform.sizeDelta = new Vector2(tabW, TAB_H);
                tab.rectTransform.anchoredPosition = new Vector2(tabX, top - FRAME);
                tabText.rectTransform.sizeDelta = new Vector2(tabW, 20f);   // the game's window title height
                tabText.rectTransform.anchoredPosition = new Vector2(tabX, top - FRAME + (20 - TAB_H) / 2);

                int barX = w + PAD;
                bar.rectTransform.sizeDelta = new Vector2(BAR_W + 2, h);
                bar.rectTransform.anchoredPosition = new Vector2(barX, 0f);
                int inner = h - 2;
                int thumbH = Mathf.Max(MIN_THUMB, inner / pages.Count);
                int thumbY = pages.Count > 1 ? Mathf.RoundToInt((float)current / (pages.Count - 1) * (inner - thumbH)) : 0;
                thumb.rectTransform.sizeDelta = new Vector2(BAR_W, thumbH);
                thumb.rectTransform.anchoredPosition = new Vector2(barX + 1, -1 - thumbY);
                if (!reported)
                {
                    reported = true;
                    Gsx.Log.Log("Vex's board tab: \"" + tabText.text.text + "\" " + tabW + "x" + TAB_H + " at (" + tabX + ", " + top
                        + "), text " + tabText.text.fontSize + "pt enabled=" + tabText.text.enabled + " font=" + (tabText.text.font != null ? tabText.text.font.name : "-")
                        + "; board " + w + "x" + h + ", bar x " + barX + ".");
                }
            }
            catch (Exception e)
            {
                Gsx.Log.Warning("Vex's board page tab unavailable: " + e.Message);
            }
        }

        private static void MakeChrome()
        {
            TreeNodeRender parent = EmporiumEntry.Instance.frontInvinvElement.handler;
            tabFrame = TreeNodeRender.Instantiate().SetParent(parent);
            tabFrame.image.sprite = RenderHandler.current.borderOutsideTopRounded;
            tabFrame.image.type = Image.Type.Sliced;
            tabFrame.image.enabled = true;
            tabFrame.image.raycastTarget = false;
            tab = TreeNodeRender.Instantiate().SetParent(parent);
            tab.image.sprite = RenderHandler.LoadFromAtlas("Window/elements_outer", "text_background");
            tab.image.type = Image.Type.Sliced;
            tab.image.enabled = true;
            tabText = TreeNodeRender.InstantiateText().SetParent(parent);
            tabText.text.alignment = TextAlignmentOptions.Center;
            tabText.text.verticalAlignment = VerticalAlignmentOptions.Middle;
            tabText.text.enableWordWrapping = false;
            tabText.text.richText = false;
            tabText.text.raycastTarget = false;
            tabText.text.enabled = true;
            tabText.text.color = RenderHandler.current.textColorRed;   // the game's window title color (cream)
            tabText.text.fontStyle = FontStyles.Bold;
            bar = TreeNodeRender.Instantiate().SetParent(parent);
            bar.image.sprite = RenderHandler.LoadFromAtlas("Window/elements_outer", "border_right_scrollbar");
            bar.image.type = Image.Type.Sliced;
            bar.image.enabled = true;
            thumb = TreeNodeRender.Instantiate().SetParent(parent);
            thumb.image.sprite = RenderHandler.LoadFromAtlas("Window/elements_outer", "border_right_scrollbar_button");
            thumb.image.type = Image.Type.Sliced;
            thumb.image.enabled = true;
            thumb.image.raycastTarget = false;
            // Click on the tab: next page; on the bar: the page at that height (like the game's bar).
            tab.InitEventHandler();
            tab.eventHandler.mouseDownFunc.Add(delegate (UnityEngine.EventSystems.PointerEventData _) { Next(); return true; });
            bar.InitEventHandler();
            bar.eventHandler.mouseDownFunc.Add(delegate (UnityEngine.EventSystems.PointerEventData r)
            {
                float y = -bar.rectTransform.InverseTransformPoint(r.position).y;   // 0 at the top of the bar
                float h = bar.rectTransform.sizeDelta.y;
                Show(Mathf.Clamp((int)(y / h * pages.Count), 0, pages.Count - 1));
                return true;
            });
        }

        internal static void DestroyChrome()
        {
            foreach (TreeNodeRender n in new[] { tabFrame, tab, tabText, bar, thumb })
                if (n != null) UnityEngine.Object.Destroy(n.gameObject);
            tabFrame = tab = tabText = bar = thumb = null;
        }

        /// <summary>The game's InputActionManager hands the wheel to its handlers; ours lives on its object so it never outlives it.</summary>
        private static void EnsureWheel()
        {
            InputActionManager manager = InputActionManager.current;
            if (manager == null || manager.GetComponent<VexBoardWheel>() != null) return;
            manager.gameObject.AddComponent<VexBoardWheel>();
        }
    }

    internal sealed class VexBoardWheel : EmptyActionHandler
    {
        private Vector2 mouse;

        protected override void OnEventMouseMove(Vector3 mousePosition, Vector3 mouseDelta) => mouse = mousePosition;

        protected override void OnEventMouseScroll(Vector2 scrollDelta) => VexBoard.OnWheel(scrollDelta, mouse);
    }
}
