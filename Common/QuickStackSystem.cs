using Terraria;
using Terraria.ModLoader;

namespace ExpandChest.Common
{
    /// Кнопка/клавиша "Сложить по стопкам в ближайшие сундуки" учитывает и наши сундуки.
    public class QuickStackSystem : ModSystem
    {
        public override void Load() => On_Player.QuickStackAllChests += Hook;
        public override void Unload() => On_Player.QuickStackAllChests -= Hook;

        private static void Hook(On_Player.orig_QuickStackAllChests orig, Player self)
        {
            orig(self);
            if (self.whoAmI == Main.myPlayer)
                ChestNet.QuickStackNearby(self);
        }
    }
}
