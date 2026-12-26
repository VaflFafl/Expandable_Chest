using ExpandChest.Common;
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.UI;

namespace ExpandChest.UI
{
    /// Простое поле ввода: ЛКМ фокус, Enter/Esc/клик мимо снимают фокус, ПКМ очищает.
    public class SearchBoxElement : UIElement
    {
        public string Text = "";
        public string Placeholder;
        public int MaxLength = 32;
        public Action<string> OnSubmit;   // Enter
        public Action OnCancel;           // Esc
        public Action OnBlur;             // клик мимо поля
        private bool focused;

        public SearchBoxElement(float width, string placeholder = null)
        {
            Width.Set(width, 0);
            Height.Set(32, 0);
            Placeholder = placeholder ?? L.Get("SearchPlaceholder");
        }

        private bool prevEnter, prevEsc;

        public void Focus()
        {
            focused = true;
            // клавиши, нажатые в момент фокуса, не считаем
            prevEnter = Main.keyState.IsKeyDown(Keys.Enter);
            prevEsc = Main.keyState.IsKeyDown(Keys.Escape);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (focused)
            {
                PlayerInput.WritingText = true;
                Main.blockInput = true;
                Main.chatRelease = false;
            }
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            Rectangle r = GetDimensions().ToRectangle();
            bool over = UiGuard.Free && r.Contains(Main.MouseScreen.ToPoint());
            if (over) Main.LocalPlayer.mouseInterface = true;

            if (Main.mouseLeft && Main.mouseLeftRelease)
            {
                bool wasFocused = focused;
                focused = over;
                if (wasFocused && !focused) OnBlur?.Invoke();
            }
            if (over && Main.mouseRight && Main.mouseRightRelease)
            {
                Main.mouseRightRelease = false;
                Text = "";
            }

            if (focused)
            {
                // Пока поле активно, чат открываться не должен: блокируем его открытие по Enter
                // (chatRelease сбрасываем каждый кадр, чтобы Update не успел открыть чат на этом нажатии)
                Main.chatRelease = false;
                if (Main.drawingPlayerChat) { Main.drawingPlayerChat = false; Main.chatText = ""; }

                PlayerInput.WritingText = true;
                Main.blockInput = true;
                Main.instance.HandleIME();
                Text = Main.GetInputText(Text);
                // фронт нажатия: Enter (в т.ч. на цифровой клавиатуре) и Esc
                bool enterDown = Main.keyState.IsKeyDown(Keys.Enter);
                bool escDown = Main.keyState.IsKeyDown(Keys.Escape);
                bool enter = (enterDown && !prevEnter) || Main.inputTextEnter;
                bool esc = (escDown && !prevEsc) || Main.inputTextEscape;
                prevEnter = enterDown;
                prevEsc = escDown;

                if (enter || esc)
                {
                    focused = false;
                    Main.inputTextEnter = false;
                    Main.inputTextEscape = false;
                    if (enter) OnSubmit?.Invoke(Text); else OnCancel?.Invoke();
                }
                if (Text.Length > MaxLength) Text = Text.Substring(0, MaxLength);
            }

            Utils.DrawInvBG(sb, r, focused ? new Color(60, 60, 110, 230) : new Color(30, 30, 60, 200));

            var font = FontAssets.MouseText.Value;
            const float scale = 0.85f;
            string shown = Text;
            bool blink = focused && (int)(Main.GlobalTimeWrappedHourly * 2) % 2 == 0;
            string measure = blink ? shown + "|" : shown;
            while (shown.Length > 0 && font.MeasureString(measure).X * scale > r.Width - 16)
            {
                shown = shown.Substring(1);
                measure = blink ? shown + "|" : shown;
            }

            if (Text.Length == 0 && !focused)
                Utils.DrawBorderString(sb, Placeholder, new Vector2(r.X + 8, r.Y + 6), new Color(150, 150, 170), scale);
            else
                Utils.DrawBorderString(sb, measure, new Vector2(r.X + 8, r.Y + 6), Color.White, scale);
        }
    }
}
