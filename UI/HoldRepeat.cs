using Terraria;

namespace ExpandChest.UI
{
    /// Быстрый подбор правой кнопкой: первое нажатие срабатывает сразу, при удержании действие
    /// повторяется всё чаще (как у ванильного сундука).
    public static class HoldRepeat
    {
        private static long owner = long.MinValue;
        private static uint nextAt;
        private static int count;

        /// key: что под курсором (например, тип предмета). Возвращает true, когда нужно выполнить действие.
        public static bool Right(long key)
        {
            if (!Main.mouseRight)
            {
                if (owner == key) owner = long.MinValue;
                return false;
            }

            if (Main.mouseRightRelease)               // новое нажатие
            {
                Main.mouseRightRelease = false;
                owner = key;
                count = 0;
                nextAt = Main.GameUpdateCount + 14;   // пауза перед началом повтора
                return true;
            }

            if (owner != key || Main.GameUpdateCount < nextAt) return false;

            count++;
            int interval = count < 4 ? 6 : count < 10 ? 4 : count < 20 ? 2 : 1;
            nextAt = Main.GameUpdateCount + (uint)interval;
            return true;
        }
    }
}
