using System.Collections.Generic;
using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace ExpandChest.Common
{
    public class ExpandChestConfig : ModConfig
    {
        public override ConfigScope Mode => ConfigScope.ServerSide;

        /// Открытый сундук (окно на экране) всегда даёт свои предметы для крафта.
        [DefaultValue(true)]
        public bool CraftFromOpenChest;

        /// Если у игрока есть любой из этих предметов (инвентарь или аксессуары), крафт идёт и
        /// из ЗАКРЫТЫХ сундуков поблизости. Сюда можно добавить предмет из другого мода,
        /// который даёт крафт из ближайших сундуков.
        public List<ItemDefinition> CraftFromClosedChestItems = new();

        /// Радиус поиска закрытых сундуков (в тайлах).
        [Range(5, 43)]
        [DefaultValue(30)]
        public int NearbyRadiusTiles;
    }
}
