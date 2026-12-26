using ExpandChest.UI;
using Terraria;
using Terraria.ModLoader;
using Terraria.UI;

namespace ExpandChest.Common
{
    /// Shift+ЛКМ по предмету в инвентаре кладёт его в открытый сундук мода.
    public class ChestShiftClickSystem : ModSystem
    {
        public override void Load() => On_ItemSlot.LeftClick_ItemArray_int_int += Hook;
        public override void Unload() => On_ItemSlot.LeftClick_ItemArray_int_int -= Hook;

        private static void Hook(On_ItemSlot.orig_LeftClick_ItemArray_int_int orig, Item[] inv, int context, int slot)
        {
            var chest = ModContent.GetInstance<ChestUISystem>().CurrentChest;

            if (chest != null
                && context == ItemSlot.Context.InventoryItem
                && inv == Main.LocalPlayer.inventory
                && ItemSlot.ShiftInUse
                && Main.mouseLeft && Main.mouseLeftRelease
                && !inv[slot].IsAir && !inv[slot].favorited)
            {
                ChestNet.Request(chest, ChestOp.Deposit, invSlots: new[] { slot });
                return;
            }
            orig(inv, context, slot);
        }
    }
}
