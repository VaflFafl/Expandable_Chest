using System;
using System.Collections.Generic;
using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace ExpandChest.UI
{
    public class ChestUIState : UIState
    {
        public const float Scale = 0.85f;
        public const int Slot = 44;          // 52 * 0.85, размер слота в пикселях

        private const int Columns = 10, Pad = 4, VisibleRows = 5;
        private const float CloseDistance = 10 * 16f;

        public readonly UpgradeChestTE Chest;

        private UIPanel panel;
        private readonly List<ChestButton> sideButtons = new();
        private float panelW, panelH, titleH;
        private int lastScreenW, lastScreenH;
        private UIGrid grid;
        private UIScrollbar scrollbar;
        private UIText capacityText;
        private ChestButton sortButton, renameButton;
        private UIText titleText;
        private SearchBoxElement nameBox;
        private bool renaming;
        private string shownTitle;
        private SearchBoxElement search;
        private string shownCapText;

        // какие типы сейчас показаны в сетке (с учётом поиска)
        private readonly List<int> visibleTypes = new();
        private readonly List<int> newVisible = new();
        private readonly Dictionary<int, string> nameCache = new();
        private string lastFilter = "";

        private string shownSortLabel;

        private StackStripPopup popup;
        private UpgradePopup upPopup;
        private bool upShown, upHover;
        private Rectangle upHoverRect, upAnchor;
        private bool popupShown;
        private int hoverType = -1;
        private Rectangle hoverRect, anchorRect;

        public ChestUIState(UpgradeChestTE chest) => Chest = chest;

        public bool MouseOverPopup =>
            (popupShown && popup.GetDimensions().ToRectangle().Contains(Main.MouseScreen.ToPoint()))
            || (upShown && upPopup.GetDimensions().ToRectangle().Contains(Main.MouseScreen.ToPoint()));

        /// Вызывается ячейкой улучшений, когда курсор над ней.
        public void RequestUpgradePopup(Rectangle slotRect) { upHover = true; upHoverRect = slotRect; }

        private void UpdateUpgradePopup()
        {
            Point mouse = Main.MouseScreen.ToPoint();

            if (upHover)
            {
                upAnchor = upHoverRect;
                if (!upShown) { Append(upPopup); upShown = true; }
            }
            else if (upShown)
            {
                bool keep = upAnchor.Contains(mouse)
                    || upPopup.GetDimensions().ToRectangle().Contains(mouse);
                if (!keep) { RemoveChild(upPopup); upShown = false; }
            }

            if (upShown)
            {
                if (!upPopup.UpdateSize()) { RemoveChild(upPopup); upShown = false; }
                else
                {
                    float w = upPopup.Width.Pixels, h = upPopup.Height.Pixels;
                    float x = MathHelper.Clamp(upAnchor.X - 8, 0, Math.Max(0, Main.screenWidth - w));
                    float y = upAnchor.Top - h + 2;            // над ячейкой
                    if (y < 0) y = upAnchor.Bottom - 2;
                    upPopup.Left.Set(x, 0);
                    upPopup.Top.Set(y, 0);
                    upPopup.Recalculate();
                }
            }
            upHover = false;
        }

        /// Вызывается слотом группы, когда курсор над ним.
        public void RequestPopup(int type, Rectangle slotRect) { hoverType = type; hoverRect = slotRect; }

        private static string SortLabel(int mode) => mode switch
        {
            0 => L.Get("SortType"),
            1 => L.Get("SortName"),
            2 => L.Get("SortCount"),
            3 => L.Get("SortId"),
            _ => L.Get("SortOff")
        };

        public override void OnInitialize()
        {
            Chest.Normalize();

            float gridW = Columns * (Slot + Pad);
            float gridH = VisibleRows * (Slot + Pad);
            titleH = 34;                 // строка с названием сундука
            float topRow = Slot + 8;           // слот улучшения, ёмкость, поиск
            float gridTop = titleH + topRow;

            panelW = gridW + 26 + 24;
            panelH = 24 + gridTop + gridH;

            panel = new UIPanel();
            panel.Width.Set(panelW, 0);
            panel.Height.Set(panelH, 0);
            Append(panel);

            // --- название (или поле переименования) ---
            titleText = new UIText("", 0.95f);
            titleText.Top.Set(6, 0);
            panel.Append(titleText);

            nameBox = new SearchBoxElement(260, L.Get("ChestNamePlaceholder")) { MaxLength = UpgradeChestTE.MaxNameLength };
            nameBox.OnSubmit = text => FinishRename(text);
            nameBox.OnCancel = () => StopRename();
            nameBox.OnBlur = () => StopRename();

            // --- поиск справа в строке названия ---
            search = new SearchBoxElement(210);
            search.Left.Set(gridW + 26 - 210, 0);
            search.Top.Set(1, 0);
            panel.Append(search);

            // --- одна ячейка улучшений (разные сундуки внутри) и ёмкость ---
            var upSlot = new UpgradeGroupSlot(Chest, this);
            upSlot.Top.Set(titleH, 0);
            panel.Append(upSlot);

            capacityText = new UIText("", 0.85f);
            capacityText.Left.Set(Slot + 10, 0);
            capacityText.Top.Set(titleH + 12, 0);
            panel.Append(capacityText);

            var drop = new DropZoneElement(Chest, this);
            drop.Top.Set(gridTop, 0);
            drop.Width.Set(gridW, 0);
            drop.Height.Set(gridH, 0);
            panel.Append(drop);   // добавляется до сетки: слоты сверху

            grid = new UIGrid();
            grid.Top.Set(gridTop, 0);
            grid.Width.Set(gridW, 0);
            grid.Height.Set(gridH, 0);
            grid.ListPadding = Pad;
            grid.OverflowHidden = true;
            panel.Append(grid);

            scrollbar = new UIScrollbar();
            scrollbar.Left.Set(gridW + 6, 0);
            scrollbar.Top.Set(gridTop, 0);
            scrollbar.Height.Set(gridH, 0);
            panel.Append(scrollbar);
            grid.SetScrollbar(scrollbar);

            // --- кнопки справа от окна, без фона (как у ванильного сундука) ---
            AddButton(new ChestButton(L.Get("LootAll"), () => ChestNet.Request(Chest, ChestOp.LootAll)));
            AddButton(new ChestButton(L.Get("QuickStack"), QuickStack));

            // ЛКМ: следующий режим (тип -> имя -> кол-во -> ID -> выкл) и сразу сортировка.
            // Режим запоминается, поэтому положенные позже предметы тоже встают по порядку.
            sortButton = new ChestButton("",
                () =>
                {
                    if (ChestNet.Pending) return;
                    int cur = Chest.AutoSortMode;
                    int next = cur >= (int)SortMode.Id ? -1 : cur + 1;
                    ChestNet.Request(Chest, ChestOp.Sort, a: next);
                },
                null,
                L.Get("SortHint"));
            AddButton(sortButton);

            renameButton = new ChestButton(L.Get("Rename"), () =>
            {
                if (renaming) FinishRename(nameBox.Text);
                else StartRename();
            });
            AddButton(renameButton);

            UpdateLayout();

            popup = new StackStripPopup(Chest);
            upPopup = new UpgradePopup(Chest);
        }

        private void AddButton(ChestButton b)
        {
            sideButtons.Add(b);
            Append(b);
        }

        private void UpdateLayout()
        {
            lastScreenW = Main.screenWidth;
            lastScreenH = Main.screenHeight;

            const float desiredLeft = 73f, desiredTop = 300f, sideButtonsW = 160f, step = 28f;
            float left = MathHelper.Clamp(desiredLeft, 8f, Math.Max(8f, Main.screenWidth - panelW - sideButtonsW - 12f));
            float top = MathHelper.Clamp(desiredTop, 8f, Math.Max(8f, Main.screenHeight - panelH - 8f));

            panel.Left.Set(left, 0);
            panel.Top.Set(top, 0);

            float bx = left + panelW + 12f;
            float by = top + titleH + 12f;
            for (int i = 0; i < sideButtons.Count; i++)
            {
                sideButtons[i].Left.Set(bx, 0);
                sideButtons[i].Top.Set(by + step * i, 0);
            }
            Recalculate();
        }

        // Добавлять/удалять дочерние элементы во время Draw нельзя ("Collection was modified"),
        // поэтому кнопки и поле ввода лишь ставят команду, а применяем её в Update.
        private enum RenameCmd { None, Start, Stop }
        private RenameCmd renameCmd;

        private void StartRename() => renameCmd = RenameCmd.Start;
        private void StopRename() => renameCmd = RenameCmd.Stop;

        private void FinishRename(string text)
        {
            ChestNet.Rename(Chest, text);
            renameCmd = RenameCmd.Stop;
        }

        private void ApplyRenameCmd()
        {
            if (renameCmd == RenameCmd.Start && !renaming)
            {
                renaming = true;
                panel.RemoveChild(titleText);
                nameBox.Text = Chest.ChestName ?? "";
                panel.Append(nameBox);
                nameBox.Focus();
                renameButton.SetText(L.Get("SaveName"));
            }
            else if (renameCmd == RenameCmd.Stop && renaming)
            {
                renaming = false;
                panel.RemoveChild(nameBox);
                panel.Append(titleText);
                renameButton.SetText(L.Get("Rename"));
                shownTitle = null; // перерисовать заголовок
            }
            renameCmd = RenameCmd.None;
        }

        /// Переносит из инвентаря предметы, типы которых уже есть в сундуке (хотбар и избранное не трогаем).
        private void QuickStack()
        {
            Player p = Main.LocalPlayer;
            var slots = new List<int>();
            for (int i = 49; i >= 10; i--)
            {
                Item it = p.inventory[i];
                if (!it.IsAir && !it.favorited && Chest.HasType(it.type)) slots.Add(i);
            }
            if (slots.Count > 0) ChestNet.Request(Chest, ChestOp.Deposit, invSlots: slots);
        }

        private string NameOf(int type)
        {
            if (!nameCache.TryGetValue(type, out string n))
                nameCache[type] = n = Lang.GetItemNameValue(type).ToLowerInvariant();
            return n;
        }

        /// Пересобирает сетку, если изменился набор показанных типов или их порядок.
        private void RefreshGrid()
        {
            string filter = search.Text.Trim().ToLowerInvariant();

            newVisible.Clear();
            foreach (var g in Chest.Groups)
                if (filter.Length == 0 || NameOf(g.Type).Contains(filter))
                    newVisible.Add(g.Type);

            bool same = newVisible.Count == visibleTypes.Count;
            for (int i = 0; same && i < newVisible.Count; i++)
                if (newVisible[i] != visibleTypes[i]) same = false;

            if (same) return;

            visibleTypes.Clear();
            visibleTypes.AddRange(newVisible);

            // при смене фильтра прокрутку сбрасываем, иначе сохраняем
            float oldPos = filter != lastFilter ? 0 : scrollbar.ViewPosition;
            lastFilter = filter;

            grid.Clear();
            foreach (int t in visibleTypes)
                grid.Add(new GroupSlotElement(Chest, this, grid, t));
            grid.Recalculate();
            scrollbar.ViewPosition = oldPos;
        }

        private void UpdatePopup()
        {
            Point mouse = Main.MouseScreen.ToPoint();

            if (hoverType != -1)
            {
                popup.Type = hoverType;
                anchorRect = hoverRect;
                if (!popupShown) { Append(popup); popupShown = true; }
            }
            else if (popupShown)
            {
                bool keep = anchorRect.Contains(mouse) || MouseOverPopup;
                if (!keep || !Chest.HasType(popup.Type)) { RemoveChild(popup); popupShown = false; }
            }

            if (popupShown)
            {
                if (!popup.UpdateSize()) { RemoveChild(popup); popupShown = false; }
                else
                {
                    float w = popup.Width.Pixels, h = popup.Height.Pixels;
                    float x = MathHelper.Clamp(anchorRect.X - 8, 0, Math.Max(0, Main.screenWidth - w));
                    float y = anchorRect.Top - h + 2;          // подменю выпадает НАД ячейкой
                    if (y < 0) y = anchorRect.Bottom - 2;      // сверху нет места -> под ячейкой
                    popup.Left.Set(x, 0);
                    popup.Top.Set(y, 0);
                    popup.Recalculate();
                }
            }
            hoverType = -1;
        }

        public override void Update(GameTime gameTime)
        {
            if (Main.screenWidth != lastScreenW || Main.screenHeight != lastScreenH)
                UpdateLayout();

            ApplyRenameCmd();
            base.Update(gameTime);

            if (panel.ContainsPoint(Main.MouseScreen)) Main.LocalPlayer.mouseInterface = true;

            string sortLabel = L.Get("SortLabel", SortLabel(Chest.AutoSortMode));
            if (sortLabel != shownSortLabel) { shownSortLabel = sortLabel; sortButton.SetText(sortLabel); }

            RefreshGrid();

            if (!renaming)
            {
                string title = string.IsNullOrEmpty(Chest.ChestName) ? L.Get("DefaultTitle") : Chest.ChestName;
                if (title != shownTitle) { shownTitle = title; titleText.SetText(title); }
            }

            string cap = L.Get("Capacity", Chest.UsedCells, Chest.Capacity, Chest.Groups.Count);
            if (cap != shownCapText) { shownCapText = cap; capacityText.SetText(cap); }

            UpdatePopup();
            UpdateUpgradePopup();

            Player p = Main.LocalPlayer;
            Vector2 center = new Vector2(Chest.Position.X + 1, Chest.Position.Y + 1) * 16f;
            bool tooFar = Vector2.Distance(p.Center, center) > CloseDistance;
            bool destroyed = !TileEntity.ByPosition.ContainsKey(Chest.Position);
            bool otherOpen = p.chest != -1 || p.talkNPC != -1;   // открылся ванильный сундук/банк или разговор с NPC
            if (!Main.playerInventory || p.dead || tooFar || destroyed || otherOpen)
                ModContent.GetInstance<ChestUISystem>().Close();
        }
    }
}
