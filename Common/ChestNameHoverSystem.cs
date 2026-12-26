using System.Collections.Generic;
using ExpandChest.Content.Tiles;
using Terraria;
using Terraria.DataStructures;
using Microsoft.Xna.Framework;
using Terraria.ModLoader;
using Terraria.UI;

namespace ExpandChest.Common
{
    /// Показывает имя переименованного сундука рядом с курсором как обычную подсказку,
    /// без иконки (ванильный cursorItemIcon при пустом ID рисует предмет из руки).
    public class ChestNameHoverSystem : ModSystem
    {
        private static string name;
        private static uint stamp;

        /// Вызывается из ModTile.MouseOver (фаза обновления).
        public static void Set(string chestName)
        {
            name = chestName;
            stamp = Main.GameUpdateCount;
        }

        /// ModTile.MouseOver вызывается только в зоне досягаемости, поэтому сами смотрим, что под курсором.
        public override void PostUpdateEverything()
        {
            if (Main.dedServ || Main.gameMenu) return;

            Point tp = Main.MouseWorld.ToTileCoordinates();
            if (!WorldGen.InWorld(tp.X, tp.Y, 5)) return;

            Tile t = Main.tile[tp.X, tp.Y];
            if (!t.HasTile || t.TileType != ModContent.TileType<UpgradeChestTile>()) return;

            if (TileEntity.ByPosition.TryGetValue(TileUtils.GetTopLeft(tp.X, tp.Y), out TileEntity te)
                && te is UpgradeChestTE chest && !string.IsNullOrEmpty(chest.ChestName))
                Set(chest.ChestName);
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int i = layers.FindIndex(l => l.Name == "Vanilla: Mouse Text");
            if (i == -1) return;

            layers.Insert(i, new LegacyGameInterfaceLayer("ExpandChest: ChestName", () =>
            {
                // актуально только пока курсор над сундуком (MouseOver вызывался в этом или прошлом тике)
                if (!string.IsNullOrEmpty(name) && Main.GameUpdateCount - stamp <= 1
                    && !Main.LocalPlayer.mouseInterface && string.IsNullOrEmpty(Main.hoverItemName))
                    Main.hoverItemName = name;
                return true;
            }, InterfaceScaleType.UI));
        }
    }
}
