using ExpandChest.Common;
using ExpandChest.Content.Items;
using ExpandChest.UI;
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.ObjectInteractions;
using Terraria.Enums;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace ExpandChest.Content.Tiles
{
    public static class TileUtils
    {
        /// Верхний левый угол мультитайла 2x2 (стиль 0).
        public static Point16 GetTopLeft(int i, int j)
        {
            Tile t = Main.tile[i, j];
            return new Point16(i - t.TileFrameX / 18 % 2, j - t.TileFrameY / 18 % 2);
        }
    }

    public class UpgradeChestTile : ModTile
    {
        public override void SetStaticDefaults()
        {
            Main.tileFrameImportant[Type] = true;
            Main.tileSolidTop[Type] = false;   // по сундуку нельзя ходить / стоять на нём
            Main.tileNoAttach[Type] = true;
            Main.tileLavaDeath[Type] = false;
            TileID.Sets.DisableSmartCursor[Type] = true;
            TileID.Sets.HasOutlines[Type] = true;   // контур выделения при наведении / умном курсоре (UpgradeChestTile_Highlight.png)

            DustType = DustID.WoodFurniture;

            TileObjectData.newTile.CopyFrom(TileObjectData.Style2x2);
            TileObjectData.newTile.CoordinateHeights = new[] { 16, 18 };
            var te = ModContent.GetInstance<UpgradeChestTE>();
            TileObjectData.newTile.HookPostPlaceMyPlayer = new PlacementHook(te.AfterPlacement, -1, 0, true);
            TileObjectData.addTile(Type);

            AddMapEntry(new Color(200, 150, 80), this.GetLocalization("MapEntry"));
        }

        // Лист: кадры 32x34 подряд по горизонтали (0 = завязан ... последний = открыт)
        private const int FrameCount = 6, FrameW = 32;

        public override bool PreDraw(int i, int j, SpriteBatch spriteBatch)
        {
            Tile tile = Main.tile[i, j];
            int dx = tile.TileFrameX / 18 % 2;
            int dy = tile.TileFrameY / 18 % 2;

            float anim = 0f;
            if (TileEntity.ByPosition.TryGetValue(new Point16(i - dx, j - dy), out TileEntity te) && te is UpgradeChestTE chest)
                anim = chest.Anim;
            int frame = Math.Clamp((int)Math.Round(anim * (FrameCount - 1)), 0, FrameCount - 1);

            Texture2D tex = Terraria.GameContent.TextureAssets.Tile[Type].Value;
            int h = dy == 0 ? 16 : 18;
            var src = new Rectangle(frame * FrameW + dx * 16, dy * 16, 16, h);

            Vector2 zero = Main.drawToScreen ? Vector2.Zero : new Vector2(Main.offScreenRange);
            Vector2 pos = new Vector2(i * 16, j * 16) - Main.screenPosition + zero;
            spriteBatch.Draw(tex, pos, src, Lighting.GetColor(i, j), 0f, Vector2.Zero, 1f, SpriteEffects.None, 0f);
            return false; // ванильную отрисовку отключаем
        }

        // Умное взаимодействие (подсветка и открытие, как у обычного сундука)
        public override bool HasSmartInteract(int i, int j, SmartInteractScanSettings settings) => true;

        public override void MouseOver(int i, int j)
        {
            Player player = Main.LocalPlayer;
            player.noThrow = 2;

            // как у ванильного сундука: переименован -> только имя рядом с курсором, ничего не рисуем;
            // не переименован -> иконка сундука без текста
            if (TileEntity.ByPosition.TryGetValue(TileUtils.GetTopLeft(i, j), out TileEntity te)
                && te is UpgradeChestTE chest && !string.IsNullOrEmpty(chest.ChestName))
            {
                player.cursorItemIconEnabled = false;
                player.cursorItemIconText = "";
                ChestNameHoverSystem.Set(chest.ChestName);
            }
            else
            {
                player.cursorItemIconEnabled = true;
                player.cursorItemIconText = "";
                player.cursorItemIconID = ModContent.ItemType<UpgradeChestItem>();
            }
        }

        public override bool RightClick(int i, int j)
        {
            Point16 origin = TileUtils.GetTopLeft(i, j);
            if (!TileEntity.ByPosition.TryGetValue(origin, out TileEntity te) || te is not UpgradeChestTE chest)
                return false;

            Main.playerInventory = true;
            ModContent.GetInstance<ChestUISystem>().Open(chest);
            return true;
        }

        // Нельзя сломать, пока внутри что-то лежит (молча, без сообщения)
        public override bool CanKillTile(int i, int j, ref bool blockDamaged)
        {
            Point16 origin = TileUtils.GetTopLeft(i, j);
            if (TileEntity.ByPosition.TryGetValue(origin, out TileEntity te) && te is UpgradeChestTE c)
            {
                if (c.HasUpgrades) return false;
                foreach (var it in c.items) if (!it.IsAir) return false;
            }
            return true;
        }

        // Пустой или нет, взрывы, бомбы и т.п. сундук не ломают: только кирка
        public override bool CanExplode(int i, int j) => false;

        public override void KillMultiTile(int i, int j, int frameX, int frameY)
        {
            // предмет-сундук выпадает автоматически (item.createTile)
            ModContent.GetInstance<UpgradeChestTE>().Kill(i, j);
        }
    }
}
