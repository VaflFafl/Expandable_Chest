using ExpandChest.Content.Tiles;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace ExpandChest.Content.Items
{
    public class UpgradeChestItem : ModItem
    {
        public override void SetDefaults()
        {
            Item.DefaultToPlaceableTile(ModContent.TileType<UpgradeChestTile>());
            Item.width = 26;
            Item.height = 22;
            Item.value = Item.sellPrice(gold: 1);
            Item.rare = ItemRarityID.Green;
        }

        public override void AddRecipes()
        {
            CreateRecipe()
                .AddIngredient(ItemID.Chest)
                .AddIngredient(ItemID.Rope, 10)
                .AddTile(TileID.WorkBenches)
                .Register();
        }
    }
}
