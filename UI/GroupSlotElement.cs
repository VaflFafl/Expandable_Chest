using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader.UI.Elements;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Один слот на тип предмета в главной сетке; число = сумма по всем стакам.
    public class GroupSlotElement : UIElement
    {
        private readonly UpgradeChestTE te;
        private readonly ChestUIState state;
        private readonly UIGrid grid;
        private readonly int type;
        private readonly Item[] disp = new Item[1];
        private int cachedType = -1, cachedPrefix = -1, cachedTotal = -1;

        public GroupSlotElement(UpgradeChestTE te, ChestUIState state, UIGrid grid, int itemType)
        {
            this.te = te; this.state = state; this.grid = grid; type = itemType;
            Width.Set(ChestUIState.Slot, 0);
            Height.Set(ChestUIState.Slot, 0);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            int gi = te.IndexOfGroup(type);
            if (gi < 0) return;

            Rectangle view = grid.GetDimensions().ToRectangle();
            Rectangle me = GetDimensions().ToRectangle();
            if (!view.Intersects(me)) return; // вне видимой области

            float oldScale = Main.inventoryScale;
            Main.inventoryScale = ChestUIState.Scale;

            StackGroup g = te.Groups[gi];
            Item src = te.items[g.Start];
            if (disp[0] == null || cachedType != src.type || cachedPrefix != src.prefix || cachedTotal != g.Total)
            {
                disp[0] = src.Clone();
                disp[0].stack = g.Total;
                cachedType = src.type;
                cachedPrefix = src.prefix;
                cachedTotal = g.Total;
            }

            Point mouse = Main.MouseScreen.ToPoint();
            if (UiGuard.Free && me.Contains(mouse) && view.Contains(mouse) && !state.MouseOverPopup)
            {
                Main.LocalPlayer.mouseInterface = true;
                state.RequestPopup(g.Type, me);
                ItemSlot.MouseHover(disp, ItemSlot.Context.ChestItem, 0);
                HandleClicks();
            }

            ItemSlot.Draw(sb, disp, ItemSlot.Context.ChestItem, 0, GetDimensions().Position());
            Main.inventoryScale = oldScale;
        }

        private void HandleClicks()
        {
            if (ChestNet.Pending) return;

            if (Main.mouseLeft && Main.mouseLeftRelease)
            {
                Main.mouseLeftRelease = false;
                if (!Main.mouseItem.IsAir)
                    ChestNet.Request(te, ChestOp.Deposit, useHand: true);
                else if (ItemSlot.ShiftInUse)
                    ChestNet.Request(te, ChestOp.TakeGroup, a: type);
                else
                    ChestNet.Request(te, ChestOp.TakeStack, a: type, useHand: true);
            }
            else if (HoldRepeat.Right(type))
            {
                if (!Main.mouseItem.IsAir && Main.mouseItem.type != type)
                    ChestNet.Request(te, ChestOp.Deposit, useHand: true, handAmount: 1);   // положить 1 шт.
                else
                    ChestNet.Request(te, ChestOp.TakeOne, a: type, useHand: true);
            }
        }
    }
}
