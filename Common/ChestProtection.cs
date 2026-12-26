using ExpandChest.Content.Tiles;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ExpandChest.Common
{
    /// Как у обычного сундука: блоки под сундуком нельзя ломать, взрывать, заменять и отключать актуатором,
    /// а сам сундук нельзя отключить актуатором.
    public static class ChestSupport
    {
        public static bool IsChest(int i, int j)
        {
            if (!WorldGen.InWorld(i, j, 1)) return false;
            Tile t = Main.tile[i, j];
            return t.HasTile && t.TileType == ModContent.TileType<UpgradeChestTile>();
        }

        /// Над блоком (i, j) стоит наш сундук.
        public static bool HasChestAbove(int i, int j) => IsChest(i, j - 1);

        /// Наш сундук, в котором что-то лежит (его нельзя сломать даже киркой).
        public static bool IsLockedChest(int i, int j)
        {
            if (!IsChest(i, j)) return false;
            if (!TileEntity.ByPosition.TryGetValue(TileUtils.GetTopLeft(i, j), out TileEntity te) || te is not UpgradeChestTE c)
                return false;
            if (c.HasUpgrades) return true;
            foreach (var it in c.items) if (!it.IsAir) return true;
            return false;
        }
    }

    public class ChestSupportTile : GlobalTile
    {
        public override bool CanKillTile(int i, int j, int type, ref bool blockDamaged)
        {
            if (type == ModContent.TileType<UpgradeChestTile>()) return true; // сам сундук решает ModTile
            return !ChestSupport.HasChestAbove(i, j);
        }

        public override bool CanExplode(int i, int j, int type)
        {
            if (type == ModContent.TileType<UpgradeChestTile>()) return true;
            return !ChestSupport.HasChestAbove(i, j);
        }

        public override bool CanReplace(int i, int j, int type, int tileTypeBeingPlaced)
        {
            if (type == ModContent.TileType<UpgradeChestTile>()) return true;
            return !ChestSupport.HasChestAbove(i, j);
        }
    }

    public class ChestProtectionSystem : ModSystem
    {
        public override void Load() => On_Player.PickTile += PickTileHook;
        public override void Unload() => On_Player.PickTile -= PickTileHook;

        /// Как у ванильного сундука: для кирки блоки под сундуком "невидимы" (нет ударов, звука и частиц),
        /// а непустой сундук тоже не реагирует на кирку (без эффектов).
        private static void PickTileHook(On_Player.orig_PickTile orig, Player self, int x, int y, int pickPower)
        {
            if (WorldGen.InWorld(x, y, 1))
            {
                Tile t = Main.tile[x, y];
                bool isChestTile = t.HasTile && t.TileType == ModContent.TileType<UpgradeChestTile>();
                if (isChestTile ? ChestSupport.IsLockedChest(x, y) : ChestSupport.HasChestAbove(x, y))
                    return;
            }
            orig(self, x, y, pickPower);
        }

        /// Механизмы (актуаторы) не должны отключать сундук и блоки под ним:
        /// если это всё же произошло, сразу возвращаем состояние и синхронизируем.
        public override void PostUpdateWorld()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient) return;

            foreach (var kv in TileEntity.ByPosition)
            {
                if (kv.Value is not UpgradeChestTE te) continue;

                bool changed = false;
                int x = te.Position.X, y = te.Position.Y;

                for (int dx = 0; dx < 2; dx++)
                {
                    changed |= Restore(x + dx, y);        // сундук (верхний ряд)
                    changed |= Restore(x + dx, y + 1);    // сундук (нижний ряд)
                    changed |= Restore(x + dx, y + 2);    // блоки под сундуком
                }

                if (changed && Main.netMode == NetmodeID.Server)
                    NetMessage.SendTileSquare(-1, x, y, 2, 3);
            }
        }

        private static bool Restore(int i, int j)
        {
            if (!WorldGen.InWorld(i, j, 1)) return false;
            Tile t = Main.tile[i, j];
            if (!t.HasTile || !t.IsActuated) return false;
            t.IsActuated = false;
            return true;
        }
    }
}
