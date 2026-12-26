using System;
using System.Collections.Generic;
using ExpandChest.Common;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace ExpandChest.UI
{
    public class ChestUISystem : ModSystem
    {
        private UserInterface ui;
        private ChestUIState state;
        private GameTime lastGameTime;

        public UpgradeChestTE CurrentChest => state?.Chest;

        public override void Load()
        {
            if (!Main.dedServ) ui = new UserInterface();
        }

        public override void Unload()
        {
            ui = null;
            state = null;
        }

        public override void OnWorldUnload()
        {
            Close(false, false);
            ChestNet.ResetClientState();
        }

        public void Open(UpgradeChestTE te)
        {
            // повторный клик по тому же сундуку закрывает окно
            if (state != null && state.Chest == te) { Close(); return; }

            CloseOtherInventories();
            Close(false); // если был открыт другой сундук
            state = new ChestUIState(te);
            state.Activate();
            ChestNet.SetViewing(te, true);
            Recipe.FindRecipes(true);   // материалы открытого сундука учитываются в крафте
            ui.SetState(state);
            SoundEngine.PlaySound(SoundID.MenuOpen);
        }

        /// Открытие нашего сундука закрывает остальные окна (ванильный сундук, банки, магазин, разговор с NPC).
        private static void CloseOtherInventories()
        {
            Player p = Main.LocalPlayer;

            if (p.chest != -1)
            {
                p.chest = -1;
                if (Main.netMode == NetmodeID.MultiplayerClient)
                    NetMessage.SendData(MessageID.SyncPlayerChest, -1, -1, null, -1);
            }

            p.SetTalkNPC(-1);       // магазин, перековка, гид и т.п.
            p.sign = -1;
            Main.editSign = false;
            Main.npcChatText = "";
        }

        public void Close(bool sound = true, bool notify = true)
        {
            if (state == null) return;
            var chest = state.Chest;
            ui?.SetState(null);
            state = null;
            if (notify) ChestNet.SetViewing(chest, false);
            Recipe.FindRecipes(true);
            if (sound) SoundEngine.PlaySound(SoundID.MenuClose);
        }

        public override void UpdateUI(GameTime gameTime)
        {
            lastGameTime = gameTime;
            if (ui?.CurrentState == null) return;
            try { ui.Update(gameTime); }
            catch (Exception e) { Mod.Logger.Error("ExpandChest: UI update failed", e); Close(false); }
        }

        public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
        {
            int i = layers.FindIndex(l => l.Name == "Vanilla: Inventory");
            if (i == -1) return;

            layers.Insert(i, new LegacyGameInterfaceLayer("ExpandChest: Chest", () =>
            {
                if (ui?.CurrentState != null && lastGameTime != null)
                {
                    // исключение внутри нашего окна иначе обрывает отрисовку всех следующих слоёв (пропадает весь интерфейс)
                    try { ui.Draw(Main.spriteBatch, lastGameTime); UiGuard.BeforeVanilla(); }
                    catch (Exception e) { Mod.Logger.Error("ExpandChest: UI draw failed", e); Close(false); }
                }
                else UiGuard.Reset();
                return true;
            }, InterfaceScaleType.UI));

            // сразу после ванильного инвентаря: узнаём, трогает ли курсор его элементы (окно крафта и т.п.)
            layers.Insert(i + 2, new LegacyGameInterfaceLayer("ExpandChest: VanillaGuard", () =>
            {
                UiGuard.AfterVanilla();
                return true;
            }, InterfaceScaleType.UI));
        }
    }
}
