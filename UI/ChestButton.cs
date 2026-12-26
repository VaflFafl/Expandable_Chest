using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Кнопка-текст без фона (как кнопки ванильного сундука): белая, при наведении жёлтая.
    public class ChestButton : UIElement
    {
        private const float TextScale = 0.9f;
        private string text;
        private readonly Action onClick, onRightClick;
        public string Hint;   // всплывающая подсказка у курсора

        public ChestButton(string text, Action onClick, Action onRightClick = null, string hint = null)
        {
            this.onClick = onClick;
            this.onRightClick = onRightClick;
            Hint = hint;
            Height.Set(24, 0);
            SetText(text);
        }

        public void SetText(string t)
        {
            text = t;
            Width.Set(FontAssets.MouseText.Value.MeasureString(t).X * TextScale + 4, 0);
            Recalculate();
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r = GetDimensions().ToRectangle();
            bool hover = UiGuard.Free && r.Contains(Main.MouseScreen.ToPoint());

            if (hover)
            {
                Main.LocalPlayer.mouseInterface = true;
                if (Main.mouseLeft && Main.mouseLeftRelease)
                {
                    Main.mouseLeftRelease = false;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    onClick();
                }
                else if (onRightClick != null && Main.mouseRight && Main.mouseRightRelease)
                {
                    Main.mouseRightRelease = false;
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    onRightClick();
                }
                if (!string.IsNullOrEmpty(Hint)) Main.hoverItemName = Hint;
            }

            Utils.DrawBorderString(sb, text, new Vector2(r.X + 2, r.Y + 2), hover ? Color.Yellow : Color.White, TextScale);
        }
    }
}
