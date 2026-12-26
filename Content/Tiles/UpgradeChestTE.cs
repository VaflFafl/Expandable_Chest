using System;
using System.Collections.Generic;
using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ExpandChest.Content.Tiles
{
    public struct StackGroup
    {
        public int Type, Start, Count, Total;
    }

    public enum SortMode { Category, Name, Count, Id }   // Id должен быть последним

    /// Хранилище: каждая занятая ячейка items = один физический стак.
    /// После любого изменения вызывается Normalize(): слияние, уплотнение,
    /// группировка стаков одного типа в непрерывный диапазон.
    public class UpgradeChestTE : ModTileEntity
    {
        public const int BaseSlots = 40;
        public const int SlotsPerChest = 40;

        /// Максимум сундуков-улучшений суммарно (по всем слотам улучшения).
        public const int MaxUpgrades = 24;
        /// Внутреннее хранилище стаков улучшений. В интерфейсе это ОДНА ячейка (как группа предметов в сундуке),
        /// а разные виды сундуков (деревянные, золотые и т.д.) лежат в ней отдельными стаками.
        public const int UpgradeSlots = MaxUpgrades;

        // Размер массива всегда равен Capacity (растёт и сжимается вместе со слотом улучшения).
        public Item[] items = new Item[BaseSlots];
        public Item[] upgradeSlots = new Item[UpgradeSlots];
        public readonly List<StackGroup> Groups = new();

        // ----- анимация (не сохраняется) -----
        /// Открыт ли сундук хоть у одного игрока (синхронизируется сервером).
        public bool Open;
        /// Прогресс анимации 0 = завязан, 1 = развязан (только на клиенте).
        public float Anim;
        /// Только на сервере: кто сейчас смотрит внутрь.
        public readonly HashSet<int> Viewers = new();

        /// Только клиент: сколько тиков сундук "открыт" ради визуального эффекта (предметы залетают при складывании).
        public int Pulse;

        public const float AnimSpeed = 0.05f;

        public const int MaxNameLength = 20;
        /// Имя сундука (пустое = не переименован). Сохраняется и синхронизируется.
        public string ChestName = "";

        /// Выбранный режим автосортировки: -1 = выкл, иначе (int)SortMode. Новые предметы сортируются сразу.
        public int AutoSortMode = -1;

        public override void Update()
        {
            if (Main.netMode == NetmodeID.Server) return;
            bool visuallyOpen = Open || Pulse > 0;
            if (Pulse > 0) Pulse--;
            float target = visuallyOpen ? 1f : 0f;
            if (Anim < target) Anim = Math.Min(target, Anim + AnimSpeed);
            else if (Anim > target) Anim = Math.Max(target, Anim - AnimSpeed);
        }

        public UpgradeChestTE()
        {
            for (int i = 0; i < items.Length; i++) items[i] = new Item();
            for (int i = 0; i < upgradeSlots.Length; i++) upgradeSlots[i] = new Item();
        }

        /// Подгоняет массив ячеек под текущую ёмкость.
        private void Resize()
        {
            CompactUpgrades();
            int cap = Capacity;
            if (items.Length == cap) return;
            Normalize(); // занятые ячейки идут подряд, при сжатии ничего не теряется
            var n = new Item[cap];
            for (int i = 0; i < cap; i++) n[i] = i < items.Length ? items[i] : new Item();
            items = n;
            Normalize();
        }

        // ---------- ёмкость ----------

        /// Всего сундуков-улучшений во всех слотах.
        public int UpgradeCount
        {
            get { int n = 0; foreach (var it in upgradeSlots) if (!it.IsAir) n += it.stack; return n; }
        }

        public bool HasUpgrades
        {
            get { foreach (var it in upgradeSlots) if (!it.IsAir) return true; return false; }
        }
        public int Capacity => BaseSlots + UpgradeCount * SlotsPerChest;

        public int UsedCells
        {
            get { int n = 0; foreach (var it in items) if (!it.IsAir) n++; return n; }
        }

        public bool CanRemoveUpgrade(int removeCount) =>
            UsedCells <= Capacity - removeCount * SlotsPerChest;

        public static bool IsChestItem(Item item) =>
            !item.IsAir
            && item.createTile >= 0
            && Main.tileContainer[item.createTile]
            && item.createTile != ModContent.TileType<UpgradeChestTile>();

        // ---------- группы ----------

        public bool HasSpaceFor(Item item)
        {
            if (item == null || item.IsAir) return false;
            int cap = Capacity;
            for (int i = 0; i < cap && i < items.Length; i++)
            {
                Item d = items[i];
                if (d.IsAir) return true;
                if (d.type == item.type && d.prefix == item.prefix && d.stack < d.maxStack && ItemLoader.CanStack(d, item))
                    return true;
            }
            return false;
        }

        public bool HasType(int type) => Groups.Exists(g => g.Type == type);

        public bool FindGroup(int type, out StackGroup group)
        {
            foreach (var g in Groups)
                if (g.Type == type) { group = g; return true; }
            group = default;
            return false;
        }

        public int IndexOfGroup(int type) => Groups.FindIndex(g => g.Type == type);

        /// Однократная сортировка групп (стаки внутри группы сохраняют порядок).
        /// Категория предмета для сортировки "по типу" (как в ванильной сортировке).
        private static int CategoryOf(int type)
        {
            Item it = ContentSamples.ItemsByType[type];
            if (it.pick > 0 || it.axe > 0 || it.hammer > 0) return 1;                 // инструменты
            if (it.damage > 0 && it.ammo <= 0) return 0;                              // оружие
            if (it.headSlot >= 0 || it.bodySlot >= 0 || it.legSlot >= 0) return 2;    // броня
            if (it.accessory) return 3;                                               // аксессуары
            if (it.ammo > 0) return 4;                                                // боеприпасы
            if (it.consumable && (it.buffType > 0 || it.healLife > 0 || it.healMana > 0)) return 5; // зелья, еда
            if (it.createTile >= 0 || it.createWall >= 0) return 6;                   // блоки и мебель
            if (it.material) return 7;                                                // материалы
            return 8;
        }

        private static int NameCompare(int a, int b) =>
            string.Compare(Lang.GetItemNameValue(a), Lang.GetItemNameValue(b), StringComparison.CurrentCultureIgnoreCase);

        /// Расставляет группы по выбранному режиму (стаки внутри группы сохраняют порядок).
        private void SortGroups(SortMode mode)
        {
            var gs = new List<StackGroup>(Groups);
            gs.Sort((a, b) =>
            {
                int c = 0;
                switch (mode)
                {
                    case SortMode.Category:
                        c = CategoryOf(a.Type).CompareTo(CategoryOf(b.Type));
                        if (c == 0) c = NameCompare(a.Type, b.Type);
                        break;
                    case SortMode.Name:
                        c = NameCompare(a.Type, b.Type);
                        break;
                    case SortMode.Count:
                        c = b.Total.CompareTo(a.Total);        // больше сверху
                        if (c == 0) c = NameCompare(a.Type, b.Type);
                        break;
                    default:
                        c = a.Type.CompareTo(b.Type);
                        break;
                }
                return c != 0 ? c : a.Type.CompareTo(b.Type);   // детерминированный порядок
            });

            var copy = (Item[])items.Clone();
            Groups.Clear();
            int k = 0;
            foreach (var g in gs)
            {
                var ng = new StackGroup { Type = g.Type, Start = k, Count = g.Count, Total = g.Total };
                for (int n = 0; n < g.Count; n++) items[k++] = copy[g.Start + n];
                Groups.Add(ng);
            }
        }

        /// Слить неполные стаки (тип+префикс), уплотнить, сгруппировать по типу. O(n).
        /// Приводит хранилище в порядок: слияние стаков, уплотнение, группировка и (если включена) автосортировка.
        public void Normalize()
        {
            NormalizeCore();
            if (AutoSortMode >= 0 && AutoSortMode <= (int)SortMode.Id)
                SortGroups((SortMode)AutoSortMode);
        }

        private void NormalizeCore()
        {
            // тип -> стаки в порядке появления; порядок типов = порядок первого появления
            var byType = new Dictionary<int, List<Item>>();
            var order = new List<int>();

            foreach (var it in items)
            {
                if (it.IsAir) continue;
                if (!byType.TryGetValue(it.type, out var list))
                {
                    byType[it.type] = list = new List<Item>();
                    order.Add(it.type);
                }
                list.Add(it);
            }

            Groups.Clear();
            int k = 0;
            var open = new Dictionary<int, Item>(); // префикс -> последний неполный стак

            foreach (int t in order)
            {
                var g = new StackGroup { Type = t, Start = k };
                open.Clear();

                foreach (Item b in byType[t])
                {
                    if (open.TryGetValue(b.prefix, out Item a) && a.stack < a.maxStack && ItemLoader.CanStack(a, b))
                    {
                        int n = Math.Min(b.stack, a.maxStack - a.stack);
                        ItemLoader.OnStack(a, b, n);
                        a.stack += n;
                        b.stack -= n;
                        if (b.stack <= 0) b.TurnToAir();
                    }
                    if (!b.IsAir && b.stack < b.maxStack) open[b.prefix] = b;
                }

                foreach (Item b in byType[t])
                {
                    if (b.IsAir) continue;
                    items[k++] = b;
                    g.Count++;
                    g.Total += b.stack;
                }
                Groups.Add(g);
            }
            for (; k < items.Length; k++) items[k] = new Item();
        }

        // ---------- операции (чистые: без Main.mouseItem и Player, работают и на сервере) ----------

        /// Положить предмет: сначала в неполные стаки, потом в новые ячейки.
        /// Остаток остаётся в source.
        public bool Deposit(Item source)
        {
            if (source.IsAir) return false;
            int before = source.stack;
            int cap = Capacity;

            for (int i = 0; i < cap && !source.IsAir; i++)
            {
                Item d = items[i];
                if (d.IsAir || d.type != source.type || d.prefix != source.prefix) continue;
                if (d.stack >= d.maxStack || !ItemLoader.CanStack(d, source)) continue;

                int n = Math.Min(source.stack, d.maxStack - d.stack);
                ItemLoader.OnStack(d, source, n);
                d.stack += n;
                source.stack -= n;
                if (source.stack <= 0) source.TurnToAir();
            }

            while (!source.IsAir)
            {
                int free = -1;
                for (int i = 0; i < cap; i++) if (items[i].IsAir) { free = i; break; }
                if (free < 0) break;

                Item n = source.Clone();
                n.stack = Math.Min(source.stack, source.maxStack);
                source.stack -= n.stack;
                if (source.stack <= 0) source.TurnToAir();
                items[free] = n;
            }

            Normalize();
            return source.stack != before;
        }

        /// Индекс самого большого стака группы (при равенстве берётся первый).
        public int LargestStackIndex(int groupIndex)
        {
            var g = Groups[groupIndex];
            int best = g.Start;
            for (int i = g.Start + 1; i < g.Start + g.Count; i++)
                if (items[i].stack > items[best].stack) best = i;
            return best;
        }

        /// Взять самый большой стак группы в руку (рука должна быть пустой).
        public bool TakeStack(int groupIndex, ref Item hand)
        {
            if (!hand.IsAir) return false;
            int idx = LargestStackIndex(groupIndex);
            hand = items[idx].Clone();
            items[idx].TurnToAir();
            Normalize();
            return true;
        }

        public bool TakeOneFromGroup(int groupIndex, ref Item hand)
        {
            var g = Groups[groupIndex];
            return TakeOne(g.Start + g.Count - 1, ref hand);
        }

        public bool TakeOne(int idx, ref Item hand)
        {
            Item c = items[idx];
            if (c.IsAir) return false;

            if (hand.IsAir)
            {
                hand = c.Clone();
                hand.stack = 1;
            }
            else if (hand.type == c.type && hand.prefix == c.prefix && hand.stack < hand.maxStack && ItemLoader.CanStack(hand, c))
            {
                ItemLoader.OnStack(hand, c, 1);
                hand.stack++;
            }
            else return false;

            c.stack--;
            if (c.stack <= 0) c.TurnToAir();
            Normalize();
            return true;
        }

        /// Shift+клик: один самый большой стак группы уходит в список give (клиент положит его в инвентарь).
        public bool TakeGroup(int groupIndex, List<Item> give)
        {
            int idx = LargestStackIndex(groupIndex);
            give.Add(items[idx].Clone());
            items[idx].TurnToAir();
            Normalize();
            return true;
        }

        private const int MaxLootStacks = 60;

        public bool LootAll(List<Item> give)
        {
            bool any = false;
            int taken = 0;
            for (int i = 0; i < items.Length && taken < MaxLootStacks; i++)
            {
                if (items[i].IsAir) continue;
                give.Add(items[i].Clone());
                items[i].TurnToAir();
                any = true;
                taken++;
            }
            if (any) Normalize();
            return any;
        }

        /// Списывает предметы по типу (для крафта из сундука); берёт с последних стаков.
        public bool RemoveItems(IList<(int type, int amount)> list)
        {
            bool any = false;
            foreach (var (type, amount) in list)
            {
                int left = amount;
                for (int i = items.Length - 1; i >= 0 && left > 0; i--)
                {
                    Item it = items[i];
                    if (it.IsAir || it.type != type) continue;
                    int take = Math.Min(left, it.stack);
                    it.stack -= take;
                    left -= take;
                    any = true;
                    if (it.stack <= 0) it.TurnToAir();
                }
            }
            if (any) Normalize();
            return any;
        }

        /// Клик по конкретной ячейке (popup со стаками).
        public bool ClickCell(int idx, bool right, bool shift, ref Item hand, List<Item> give)
        {
            Item c = items[idx];
            if (c.IsAir) return false;

            if (right) return TakeOne(idx, ref hand);

            if (shift && hand.IsAir)
            {
                give.Add(c.Clone());
                items[idx].TurnToAir();
                Normalize();
                return true;
            }

            if (hand.IsAir)
            {
                hand = c.Clone();
                items[idx].TurnToAir();
                Normalize();
                return true;
            }

            if (hand.type == c.type && hand.prefix == c.prefix && c.stack < c.maxStack && ItemLoader.CanStack(c, hand))
            {
                int n = Math.Min(hand.stack, c.maxStack - c.stack);
                ItemLoader.OnStack(c, hand, n);
                c.stack += n;
                hand.stack -= n;
                if (hand.stack <= 0) hand.TurnToAir();
                Normalize();
                return true;
            }

            Item old = c.Clone();       // обмен местами
            items[idx] = hand.Clone();
            hand = old;
            Normalize();
            return true;
        }

        // ----- ячейка улучшений: общий стак из сундуков разных видов -----

        /// Сливает одинаковые стаки и прижимает занятые к началу (индексы popup совпадают с индексами массива).
        private void CompactUpgrades()
        {
            var merged = new List<Item>();
            foreach (var it in upgradeSlots)
            {
                if (it.IsAir) continue;
                foreach (var m in merged)
                {
                    if (it.stack <= 0) break;
                    if (m.type != it.type || m.prefix != it.prefix || m.stack >= m.maxStack || !ItemLoader.CanStack(m, it)) continue;
                    int t = Math.Min(it.stack, m.maxStack - m.stack);
                    ItemLoader.OnStack(m, it, t);
                    m.stack += t;
                    it.stack -= t;
                }
                if (it.stack > 0) merged.Add(it);
            }
            for (int i = 0; i < upgradeSlots.Length; i++)
                upgradeSlots[i] = i < merged.Count ? merged[i] : new Item();
        }

        public int UpgradeStackCount
        {
            get { int n = 0; foreach (var it in upgradeSlots) if (!it.IsAir) n++; return n; }
        }

        public bool HasUpgradeType(int type, int prefix)
        {
            foreach (var it in upgradeSlots) if (!it.IsAir && it.type == type && it.prefix == prefix) return true;
            return false;
        }

        private int LargestUpgrade(Func<Item, bool> match = null)
        {
            int best = -1;
            for (int i = 0; i < upgradeSlots.Length; i++)
            {
                Item it = upgradeSlots[i];
                if (it.IsAir || (match != null && !match(it))) continue;
                if (best < 0 || it.stack > upgradeSlots[best].stack) best = i;
            }
            return best;
        }

        /// Положить сундуки из руки в общую ячейку (любой вид; всего не больше MaxUpgrades).
        public bool UpgradeAdd(ref Item hand, out bool blocked)
        {
            blocked = false;
            if (!IsChestItem(hand)) return false;

            int n = Math.Min(hand.stack, MaxUpgrades - UpgradeCount);
            if (n <= 0) return false;

            int left = n;
            foreach (var slot in upgradeSlots)   // сначала достаём до существующих стаков
            {
                if (left <= 0) break;
                if (slot.IsAir || slot.type != hand.type || slot.prefix != hand.prefix || slot.stack >= slot.maxStack || !ItemLoader.CanStack(slot, hand)) continue;
                int t = Math.Min(left, slot.maxStack - slot.stack);
                ItemLoader.OnStack(slot, hand, t);
                slot.stack += t;
                left -= t;
            }
            while (left > 0)                      // остаток в новый стак
            {
                int free = Array.FindIndex(upgradeSlots, x => x.IsAir);
                if (free < 0) break;
                int t = Math.Min(left, hand.maxStack);
                upgradeSlots[free] = hand.Clone();
                upgradeSlots[free].stack = t;
                left -= t;
            }

            int added = n - left;
            if (added <= 0) return false;
            hand.stack -= added;
            if (hand.stack <= 0) hand.TurnToAir();
            Resize();
            return true;
        }

        /// Взять самый большой стак улучшений в руку (рука должна быть пустой).
        public bool UpgradeTake(ref Item hand, out bool blocked)
        {
            blocked = false;
            if (!hand.IsAir) return false;
            int i = LargestUpgrade();
            if (i < 0) return false;

            Item s = upgradeSlots[i];
            if (!CanRemoveUpgrade(s.stack)) { blocked = true; return false; }
            hand = s.Clone();
            s.TurnToAir();
            Resize();
            return true;
        }

        /// Взять один сундук: из самого большого стака (если в руке такой же вид, то из него).
        public bool UpgradeTakeOne(ref Item hand, out bool blocked)
        {
            blocked = false;
            int i;
            if (hand.IsAir) i = LargestUpgrade();
            else
            {
                if (hand.stack >= hand.maxStack) return false;
                int ht = hand.type, hp = hand.prefix;
                i = LargestUpgrade(x => x.type == ht && x.prefix == hp);
            }
            if (i < 0) return false;
            if (!CanRemoveUpgrade(1)) { blocked = true; return false; }

            Item s = upgradeSlots[i];
            if (hand.IsAir) { hand = s.Clone(); hand.stack = 1; }
            else
            {
                if (!ItemLoader.CanStack(hand, s)) return false;
                ItemLoader.OnStack(hand, s, 1);
                hand.stack++;
            }
            s.stack--;
            if (s.stack <= 0) s.TurnToAir();
            Resize();
            return true;
        }

        // ----- конкретный стак улучшений (popup) -----

        public bool UpgradeLeft(int index, ref Item hand, out bool blocked)
        {
            blocked = false;
            if (index < 0 || index >= upgradeSlots.Length) return false;
            Item slot = upgradeSlots[index];
            int total = UpgradeCount;

            if (hand.IsAir)
            {
                if (slot.IsAir) return false;
                if (!CanRemoveUpgrade(slot.stack)) { blocked = true; return false; }
                hand = slot.Clone();
                slot.TurnToAir();
                Resize();
                return true;
            }

            if (!IsChestItem(hand)) return false;

            if (slot.IsAir)
            {
                int n = Math.Min(Math.Min(hand.stack, hand.maxStack), MaxUpgrades - total);
                if (n <= 0) return false;
                upgradeSlots[index] = hand.Clone();
                upgradeSlots[index].stack = n;
                hand.stack -= n;
                if (hand.stack <= 0) hand.TurnToAir();
                Resize();
                return true;
            }

            if (slot.type == hand.type && slot.prefix == hand.prefix && ItemLoader.CanStack(slot, hand))
            {
                int n = Math.Min(hand.stack, Math.Min(slot.maxStack - slot.stack, MaxUpgrades - total));
                if (n <= 0) return false;
                ItemLoader.OnStack(slot, hand, n);
                slot.stack += n;
                hand.stack -= n;
                if (hand.stack <= 0) hand.TurnToAir();
                Resize();
                return true;
            }

            // другой вид сундука: обмен местами, если лимит и вместимость позволяют
            if (hand.stack > hand.maxStack || total - slot.stack + hand.stack > MaxUpgrades) return false;
            if (UsedCells > BaseSlots + (total - slot.stack + hand.stack) * SlotsPerChest) { blocked = true; return false; }
            Item old = slot.Clone();
            upgradeSlots[index] = hand.Clone();
            hand = old;
            Resize();
            return true;
        }

        public bool UpgradeRight(int index, ref Item hand, out bool blocked)
        {
            blocked = false;
            if (index < 0 || index >= upgradeSlots.Length) return false;
            Item slot = upgradeSlots[index];
            if (slot.IsAir) return false;
            if (!hand.IsAir && (hand.type != slot.type || hand.prefix != slot.prefix || hand.stack >= hand.maxStack || !ItemLoader.CanStack(hand, slot))) return false;
            if (!CanRemoveUpgrade(1)) { blocked = true; return false; }

            if (hand.IsAir) { hand = slot.Clone(); hand.stack = 1; }
            else
            {
                ItemLoader.OnStack(hand, slot, 1);
                hand.stack++;
            }

            slot.stack--;
            if (slot.stack <= 0) slot.TurnToAir();
            Resize();
            return true;
        }

        // ---------- TileEntity ----------

        public override bool IsTileValidForEntity(int x, int y)
        {
            Tile t = Main.tile[x, y];
            return t.HasTile && t.TileType == ModContent.TileType<UpgradeChestTile>()
                && t.TileFrameX == 0 && t.TileFrameY == 0;
        }

        /// Вызывается через PlacementHook (координаты уже верхний левый угол).
        public int AfterPlacement(int i, int j, int type, int style, int direction, int alternate)
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                NetMessage.SendTileSquare(Main.myPlayer, i, j, 2, 2);
                NetMessage.SendData(MessageID.TileEntityPlacement, number: i, number2: j, number3: Type);
                return -1;
            }
            return Place(i, j);
        }

        public override void SaveData(TagCompound tag)
        {
            var ups = new List<TagCompound>();
            foreach (var u in upgradeSlots) if (!u.IsAir) ups.Add(ItemIO.Save(u));
            tag["upgrades"] = ups;
            tag["name"] = ChestName ?? "";
            tag["sort"] = AutoSortMode;
            var list = new List<TagCompound>();
            foreach (var it in items)
                if (!it.IsAir) list.Add(ItemIO.Save(it)); // пустые ячейки не пишем
            tag["items"] = list;
        }

        public override void LoadData(TagCompound tag)
        {
            for (int i = 0; i < upgradeSlots.Length; i++) upgradeSlots[i] = new Item();
            if (tag.ContainsKey("upgrades"))
            {
                var ups = tag.GetList<TagCompound>("upgrades");
                int k = 0;
                foreach (var t in ups)
                {
                    Item u = ItemIO.Load(t);
                    if (!u.IsAir && k < upgradeSlots.Length) upgradeSlots[k++] = u;
                }
            }
            else upgradeSlots[0] = ItemIO.Load(tag.GetCompound("upgrade"));   // самые старые сохранения: один слот
            CompactUpgrades();
            ChestName = tag.GetString("name") ?? "";
            AutoSortMode = tag.ContainsKey("sort") ? tag.GetInt("sort") : -1;

            var loaded = new List<Item>();
            foreach (var t in tag.GetList<TagCompound>("items"))
            {
                Item it = ItemIO.Load(t);
                if (!it.IsAir) loaded.Add(it); // старые сохранения содержат и пустые ячейки
            }

            int size = Math.Max(Capacity, loaded.Count);
            items = new Item[size];
            for (int i = 0; i < size; i++) items[i] = i < loaded.Count ? loaded[i] : new Item();
            Normalize();
        }

        public override void NetSend(BinaryWriter writer)
        {
            writer.Write(Open);
            writer.Write(ChestName ?? "");
            writer.Write(AutoSortMode);
            writer.Write((byte)UpgradeStackCount);
            foreach (var u in upgradeSlots) if (!u.IsAir) ItemIO.Send(u, writer, true);

            int used = 0;
            foreach (var it in items) if (!it.IsAir) used++;
            writer.Write(used);
            foreach (var it in items)
                if (!it.IsAir) ItemIO.Send(it, writer, true);
        }

        public override void NetReceive(BinaryReader reader)
        {
            Open = reader.ReadBoolean();
            ChestName = reader.ReadString();
            AutoSortMode = reader.ReadInt32();
            int ucount = reader.ReadByte();
            for (int i = 0; i < upgradeSlots.Length; i++)
                upgradeSlots[i] = i < ucount ? ItemIO.Receive(reader, true) : new Item();
            CompactUpgrades();

            int used = reader.ReadInt32();
            int size = Math.Max(Capacity, used);
            items = new Item[size];
            for (int i = 0; i < size; i++) items[i] = i < used ? ItemIO.Receive(reader, true) : new Item();
            Normalize();
        }

        public void ApplySyncData(bool open, string chestName, int autoSortMode, List<Item> upgrades, List<Item> loadedItems)
        {
            Open = open;
            ChestName = chestName ?? "";
            AutoSortMode = autoSortMode;

            for (int i = 0; i < upgradeSlots.Length; i++)
                upgradeSlots[i] = i < upgrades.Count ? upgrades[i] : new Item();
            CompactUpgrades();

            int size = Math.Max(Capacity, loadedItems.Count);
            items = new Item[size];
            for (int i = 0; i < size; i++)
                items[i] = i < loadedItems.Count ? loadedItems[i] : new Item();
            Normalize();
        }
    }
}
