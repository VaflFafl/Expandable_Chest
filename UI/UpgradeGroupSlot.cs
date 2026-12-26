using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Одна ячейка для всех сундуков-улучшений (как ячейка группы предметов): показывает общее число,
    /// при наведении появляется линейка со всеми стаками (разные виды сундуков).
    public class UpgradeGroupSlot : UIElement
    {
        private readonly UpgradeChestTE te;
        private readonly ChestUIState state;
        private readonly Item[] disp = new Item[1];
        private int cachedType = -1, cachedPrefix = -1, cachedCount = -1;

        public UpgradeGroupSlot(UpgradeChestTE te, ChestUIState state)
        {
            this.te = te;
            this.state = state;
            Width.Set(ChestUIState.Slot, 0);
            Height.Set(ChestUIState.Slot, 0);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            float oldScale = Main.inventoryScale;
            Main.inventoryScale = ChestUIState.Scale;

            // отображаем первый вид сундуков с суммарным количеством по всем видам
            Item first = null;
            foreach (var u in te.upgradeSlots)
                if (!u.IsAir) { first = u; break; }

            int total = te.UpgradeCount;
            if (first == null)
            {
                if (disp[0] == null || !disp[0].IsAir) disp[0] = new Item();
                cachedType = 0; cachedPrefix = 0; cachedCount = 0;
            }
            else if (disp[0] == null || cachedType != first.type || cachedPrefix != first.prefix || cachedCount != total)
            {
                disp[0] = first.Clone();
                disp[0].stack = total;
                cachedType = first.type;
                cachedPrefix = first.prefix;
                cachedCount = total;
            }

            Rectangle r = GetDimensions().ToRectangle();
            if (UiGuard.Free && r.Contains(Main.MouseScreen.ToPoint()) && !state.MouseOverPopup)
            {
                Main.LocalPlayer.mouseInterface = true;

                if (disp[0].IsAir)
                    Main.hoverItemName = L.Get("UpgradeHint", UpgradeChestTE.SlotsPerChest, UpgradeChestTE.MaxUpgrades);
                else
                {
                    ItemSlot.MouseHover(disp, ItemSlot.Context.ChestItem, 0);
                    state.RequestUpgradePopup(r);
                }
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
                if (!Main.mouseItem.IsAir) ChestNet.Request(te, ChestOp.UpgradeAdd, useHand: true);
                else ChestNet.Request(te, ChestOp.UpgradeTake, useHand: true);
            }
            else if (HoldRepeat.Right(-1))
            {
                Item hand = Main.mouseItem;
                // в руке сундук вида, которого ещё нет в ячейке: кладём один; иначе берём один
                if (!hand.IsAir && !te.HasUpgradeType(hand.type, hand.prefix))
                    ChestNet.Request(te, ChestOp.UpgradeAdd, useHand: true, handAmount: 1);
                else
                    ChestNet.Request(te, ChestOp.UpgradeTakeOne, useHand: true);
            }
        }
    }
}
