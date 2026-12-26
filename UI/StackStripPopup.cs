using System;
using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Линейка со всеми реальными стаками предмета (с префиксами),
    /// горизонтальный скролл: колесо мыши или ползунок.
    public class StackStripPopup : UIElement
    {
        public const int Cell = 48, MaxVisible = 6, Pad = 6, BarH = 8;

        private readonly UpgradeChestTE te;
        private int firstCell;
        private bool dragging;
        private readonly Item[] tmp = new Item[1]; // слот 0 всегда есть среди точек геймпада
        private int type = -1;

        public int Type
        {
            get => type;
            set { if (type != value) { type = value; firstCell = 0; } }
        }

        public StackStripPopup(UpgradeChestTE te) => this.te = te;

        public bool UpdateSize()
        {
            if (!te.FindGroup(Type, out var g)) return false;
            int vis = Math.Min(g.Count, MaxVisible);
            bool bar = g.Count > MaxVisible;
            Width.Set(vis * Cell - 4 + Pad * 2, 0);
            Height.Set(ChestUIState.Slot + Pad * 2 + (bar ? BarH + 6 : 0), 0);
            Recalculate();
            return true;
        }

        public override void ScrollWheel(UIScrollWheelEvent evt)
        {
            firstCell -= Math.Sign(evt.ScrollWheelValue); // clamp в DrawSelf
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            if (!te.FindGroup(Type, out var g)) return;

            int count = g.Count;
            int vis = Math.Min(count, MaxVisible);
            firstCell = Math.Clamp(firstCell, 0, count - vis);

            Rectangle r = GetDimensions().ToRectangle();
            Utils.DrawInvBG(sb, r, new Color(30, 30, 60, 230));

            Point mouse = Main.MouseScreen.ToPoint();
            if (UiGuard.Free && r.Contains(mouse))
            {
                Main.LocalPlayer.mouseInterface = true;
                PlayerInput.LockVanillaMouseScroll("ExpandChest/Popup");
            }

            float oldScale = Main.inventoryScale;
            Main.inventoryScale = ChestUIState.Scale;

            int clicked = -1;
            bool right = false;

            for (int k = 0; k < vis; k++)
            {
                int idx = g.Start + firstCell + k;
                Vector2 pos = new Vector2(r.X + Pad + k * Cell, r.Y + Pad);
                var slotRect = new Rectangle((int)pos.X, (int)pos.Y, ChestUIState.Slot, ChestUIState.Slot);

                // в ячейки группы можно класть только предметы того же типа
                tmp[0] = te.items[idx];

                if (clicked < 0 && UiGuard.Free && slotRect.Contains(mouse))
                {
                    ItemSlot.MouseHover(tmp, ItemSlot.Context.ChestItem, 0);
                    if (!ChestNet.Pending && (Main.mouseItem.IsAir || Main.mouseItem.type == Type))
                    {
                        long holdKey = ((long)Type << 32) | (uint)idx;
                        if (Main.mouseLeft && Main.mouseLeftRelease) { clicked = idx; right = false; }
                        else if (HoldRepeat.Right(holdKey)) { clicked = idx; right = true; }
                    }
                }
                ItemSlot.Draw(sb, tmp, ItemSlot.Context.ChestItem, 0, pos);
            }

            Main.inventoryScale = oldScale;

            if (count > vis) DrawScrollbar(sb, r, count, vis);

            // запрос отправляем после цикла: индексы меняются после Normalize() на сервере
            if (clicked >= 0)
            {
                if (right) Main.mouseRightRelease = false; else Main.mouseLeftRelease = false;
                bool useHand = !Main.mouseItem.IsAir || !ItemSlot.ShiftInUse || right;
                ChestNet.Request(te, ChestOp.ClickCell, a: clicked, b: Type,
                                 right: right, shift: ItemSlot.ShiftInUse, useHand: useHand);
            }
        }

        private void DrawScrollbar(SpriteBatch sb, Rectangle r, int count, int vis)
        {
            var track = new Rectangle(r.X + Pad, r.Bottom - Pad - BarH + 2, vis * Cell - 4, BarH);
            int thumbW = Math.Max(16, track.Width * vis / count);
            int range = count - vis;
            int thumbX = track.X + (track.Width - thumbW) * firstCell / range;
            var thumb = new Rectangle(thumbX, track.Y, thumbW, track.Height);

            Point mouse = Main.MouseScreen.ToPoint();
            if (UiGuard.Free && Main.mouseLeft && Main.mouseLeftRelease && track.Contains(mouse)) dragging = true;
            if (!Main.mouseLeft) dragging = false;
            if (dragging)
            {
                Main.LocalPlayer.mouseInterface = true;
                float t = (mouse.X - track.X - thumbW / 2f) / (track.Width - thumbW);
                firstCell = Math.Clamp((int)Math.Round(t * range), 0, range);
            }

            var px = TextureAssets.MagicPixel.Value;
            sb.Draw(px, track, new Color(0, 0, 0, 140));
            sb.Draw(px, thumb, dragging ? Color.White : new Color(200, 200, 220));
        }
    }
}
