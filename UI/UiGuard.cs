using Terraria;

namespace ExpandChest.UI
{
    /// Наш слой рисуется ДО ванильного инвентаря (чтобы окно крафта было поверх сундука), поэтому на момент
    /// наших кликов неизвестно, наведён ли курсор на элемент ванильного интерфейса. Узнаём это по флагу
    /// mouseInterface, который ванильный инвентарь выставляет при отрисовке, и используем его в следующем кадре.
    public static class UiGuard
    {
        /// Курсор (в прошлом кадре) был над элементом ванильного интерфейса, например над окном крафта.
        public static bool VanillaHover { get; private set; }

        /// Можно ли нашим элементам реагировать на мышь.
        public static bool Free => !VanillaHover;

        private static bool ours;
        private static bool active;

        /// Вызывается в конце отрисовки нашего окна, перед ванильным инвентарём.
        public static void BeforeVanilla()
        {
            ours = Main.LocalPlayer.mouseInterface;
            Main.LocalPlayer.mouseInterface = false;   // дальше его выставит только ванильный интерфейс
            active = true;
        }

        /// Вызывается сразу после слоя ванильного инвентаря.
        public static void AfterVanilla()
        {
            if (!active) { VanillaHover = false; return; }
            active = false;

            bool vanilla = Main.LocalPlayer.mouseInterface;
            VanillaHover = vanilla;
            Main.LocalPlayer.mouseInterface = ours || vanilla;
        }

        public static void Reset() { VanillaHover = false; active = false; }
    }
}
