using System.Collections.Generic;
using ExpandChest.Content.Tiles;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace ExpandChest.Common
{
    /// Если игрок вышел с открытым сундуком, сервер "закрывает" его за него.
    public class ChestViewerPlayer : ModPlayer
    {
        public override void PlayerDisconnect()
        {
            if (Main.netMode != NetmodeID.Server) return;

            var list = new List<UpgradeChestTE>();
            foreach (var t in TileEntity.ByID.Values)
                if (t is UpgradeChestTE te) list.Add(te);

            foreach (var te in list)
                if (te.Viewers.Remove(Player.whoAmI))
                    ChestNet.RefreshOpen(te);
        }
    }
}
