using System.IO;
using ExpandChest.Common;
using Terraria.ModLoader;

namespace ExpandChest
{
    public class ExpandChest : Mod
    {
        public override void Load() => L.Register(this);

        public override void Unload() => ChestCrafting.ExtraEnablers.Clear();

        /// API для других модов: Call("AddChestCraftingItem", itemType) делает предмет "разрешением"
        /// на крафт из закрытых сундуков этого мода.
        public override object Call(params object[] args)
        {
            if (args.Length >= 2 && args[0] is string cmd && cmd == "AddChestCraftingItem" && args[1] is int type)
            {
                ChestCrafting.ExtraEnablers.Add(type);
                return true;
            }
            return null;
        }

        public override void HandlePacket(BinaryReader reader, int whoAmI)
        {
            switch (reader.ReadByte())
            {
                case ChestNet.SyncId: ChestNet.HandleSync(reader); break;
                case ChestNet.RequestId: ChestNet.HandleRequest(reader, whoAmI); break;
                case ChestNet.ReplyId: ChestNet.HandleReply(reader); break;
                case ChestNet.ViewId: ChestNet.HandleView(reader, whoAmI); break;
                case ChestNet.OpenStateId: ChestNet.HandleOpenState(reader); break;
                case ChestNet.RenameId: ChestNet.HandleRename(reader, whoAmI); break;
            }
        }
    }
}
