using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Вся область сетки принимает предмет из руки (ЛКМ), даже когда сундук пуст
    /// или курсор между слотами.
    public class DropZoneElement : UIElement
    {
        private readonly UpgradeChestTE te;
        private readonly ChestUIState state;

        public DropZoneElement(UpgradeChestTE te, ChestUIState state)
        {
            this.te = te;
            this.state = state;
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r = GetDimensions().ToRectangle();

            if (te.Groups.Count == 0)
                Utils.DrawBorderString(sb, L.Get("DropHint"),
                                       new Vector2(r.Center.X, r.Center.Y), new Color(170, 170, 190), 0.85f, 0.5f, 0.5f);

            if (!UiGuard.Free || !r.Contains(Main.MouseScreen.ToPoint()) || state.MouseOverPopup) return;
            Main.LocalPlayer.mouseInterface = true;

            if (ChestNet.Pending || Main.mouseItem.IsAir) return;

            if (Main.mouseLeft && Main.mouseLeftRelease)
            {
                Main.mouseLeftRelease = false;
                ChestNet.Request(te, ChestOp.Deposit, useHand: true);
            }
        }
    }
}
