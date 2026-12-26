using System.Collections.Generic;
using ExpandChest.Content.Tiles;
using Terraria;

namespace ExpandChest.Common
{
    public enum ChestOp : byte
    {
        Deposit,      // положить предметы-источники (рука / слоты инвентаря)
        TakeStack,    // один стак группы в руку
        TakeOne,      // один предмет в руку
        TakeGroup,    // вся группа в инвентарь
        ClickCell,    // клик по ячейке popup
        LootAll,
        Sort,
        UpgradeLeft,
        UpgradeRight,
        UpgradeAdd,   // положить сундуки из руки в общую ячейку улучшений
        UpgradeTake,  // взять самый большой стак улучшений
        UpgradeTakeOne,
        Consume       // списать материалы для крафта (пары тип/количество в Ints)
    }

    /// Предмет, который клиент отдаёт серверу. Kind: 0 = рука, 1 = слот инвентаря.
    public class Src
    {
        public byte Kind;
        public short Slot;
        public Item Item = new Item();
    }

    public class OpRequest
    {
        public ChestOp Op;
        public int A, B;
        public bool Right, Shift;
        public List<Src> Srcs = new();
        public List<int> Ints = new();
    }

    public class OpResult
    {
        public bool Changed, Blocked;
        public List<Src> Returns = new();   // что вернуть в источники (остаток / новый предмет в руке)
        public List<Item> Give = new();     // что отдать игроку из сундука
    }

    /// Единая логика операций: выполняется на сервере, а в одиночной игре локально.
    public static class ChestOps
    {
        public const int MaxSrcs = 60;

        public static OpResult Execute(UpgradeChestTE te, OpRequest r)
        {
            var res = new OpResult();
            Src handSrc = r.Srcs.Find(s => s.Kind == 0);
            Item h = handSrc?.Item ?? new Item();

            switch (r.Op)
            {
                case ChestOp.Deposit:
                    foreach (var s in r.Srcs)
                        res.Changed |= te.Deposit(s.Item);
                    if (handSrc != null) h = handSrc.Item;
                    break;

                case ChestOp.TakeStack:
                {
                    int gi = te.IndexOfGroup(r.A);
                    if (gi >= 0) res.Changed = te.TakeStack(gi, ref h);
                    break;
                }
                case ChestOp.TakeOne:
                {
                    int gi = te.IndexOfGroup(r.A);
                    if (gi >= 0) res.Changed = te.TakeOneFromGroup(gi, ref h);
                    break;
                }
                case ChestOp.TakeGroup:
                {
                    int gi = te.IndexOfGroup(r.A);
                    if (gi >= 0) res.Changed = te.TakeGroup(gi, res.Give);
                    break;
                }
                case ChestOp.ClickCell:
                    // индекс мог устареть из-за чужих действий: проверяем тип
                    if (r.A >= 0 && r.A < te.items.Length && te.items[r.A].type == r.B)
                        res.Changed = te.ClickCell(r.A, r.Right, r.Shift, ref h, res.Give);
                    break;

                case ChestOp.LootAll:
                    res.Changed = te.LootAll(res.Give);
                    break;

                case ChestOp.Sort:
                    // A = режим (-1 = выкл). Режим запоминается: новые предметы сортируются автоматически
                    if (r.A >= -1 && r.A <= (int)SortMode.Id)
                    {
                        te.AutoSortMode = r.A;
                        te.Normalize();
                        res.Changed = true;
                    }
                    break;

                case ChestOp.Consume:
                    if (r.Ints.Count % 2 == 0 && r.Ints.Count <= 200)
                    {
                        var list = new List<(int type, int amount)>();
                        for (int i = 0; i < r.Ints.Count; i += 2)
                            if (r.Ints[i + 1] > 0) list.Add((r.Ints[i], r.Ints[i + 1]));
                        res.Changed = te.RemoveItems(list);
                    }
                    break;

                case ChestOp.UpgradeAdd:
                    res.Changed = te.UpgradeAdd(ref h, out bool bAdd);
                    res.Blocked = bAdd;
                    break;

                case ChestOp.UpgradeTake:
                    res.Changed = te.UpgradeTake(ref h, out bool bTake);
                    res.Blocked = bTake;
                    break;

                case ChestOp.UpgradeTakeOne:
                    res.Changed = te.UpgradeTakeOne(ref h, out bool bOne);
                    res.Blocked = bOne;
                    break;

                case ChestOp.UpgradeLeft:
                    res.Changed = te.UpgradeLeft(r.A, ref h, out bool bl);
                    res.Blocked = bl;
                    break;

                case ChestOp.UpgradeRight:
                    res.Changed = te.UpgradeRight(r.A, ref h, out bool br);
                    res.Blocked = br;
                    break;
            }

            if (handSrc != null) handSrc.Item = h;
            res.Returns.AddRange(r.Srcs);
            return res;
        }
    }
}
