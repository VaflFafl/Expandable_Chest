using System.Collections.Generic;
using System.IO;
using ExpandChest.Content.Tiles;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace ExpandChest.Common
{
    /// Клиент шлёт "намерение" (запрос), сервер сам меняет сундук, отвечает инициатору
    /// (что вернуть в руку/инвентарь) и рассылает всем новое состояние хранилища.
    /// В одиночной игре те же операции выполняются локально.
    public static class ChestNet
    {
        public const byte SyncId = 1, RequestId = 2, ReplyId = 3, ViewId = 4, OpenStateId = 5, RenameId = 6;
        private const float MaxDistance = 700f;
        public const float QuickStackRange = 600f;

        private static uint pendingUntil;
        private static int pendingCount;

        /// Откуда и что отправили (для анимации "предмет летит в сундук"; сопоставляется с ответом).
        private class FlyInfo
        {
            public UpgradeChestTE Te;
            public bool Loose;   // запрос возврата остатков в сундук: повторно не возвращаем
            public Vector2 End;
            public List<(int type, int stack, Vector2 start)> Origins = new();
        }
        private static readonly Queue<FlyInfo> pendingInfos = new();

        private const int SyncChunkSize = 64;

        private class SyncBuffer
        {
            public bool Open;
            public string ChestName = "";
            public int AutoSortMode = -1;
            public List<Item> Upgrades = new();
            public List<Item> Items = new();
        }
        private static readonly Dictionary<int, SyncBuffer> syncBuffers = new();

        public static void ResetClientState()
        {
            pendingCount = 0;
            pendingUntil = 0;
            pendingInfos.Clear();
            syncBuffers.Clear();
        }

        /// Пока ждём ответ сервера, клики по сундуку игнорируются.
        public static bool Pending =>
            Main.netMode == NetmodeID.MultiplayerClient && pendingCount > 0 && Main.GameUpdateCount < pendingUntil;

        // ---------------- клиент: отправка запроса ----------------

        public static void Request(UpgradeChestTE te, ChestOp op, int a = 0, int b = 0,
                                   bool right = false, bool shift = false,
                                   bool useHand = false, IList<int> invSlots = null, bool force = false,
                                   int handAmount = -1)
        {
            // страховка: если ответ потерялся, сбрасываем ожидание
            if (pendingCount > 0 && Main.GameUpdateCount >= pendingUntil) { pendingCount = 0; pendingInfos.Clear(); }
            if (Pending && !force) return;
            Player p = Main.LocalPlayer;

            var req = new OpRequest { Op = op, A = a, B = b, Right = right, Shift = shift };

            var info = new FlyInfo { Te = te, End = new Vector2(te.Position.X + 1, te.Position.Y + 1) * 16f };
            // анимация открытия/полёта только когда складывают из инвентаря (кнопка, Shift, "сложить по стопкам"),
            // но не когда игрок кладёт предмет из руки мышкой
            if (op == ChestOp.Deposit && !useHand)
                te.Pulse = System.Math.Max(te.Pulse, 30);   // сундук начинает открываться сразу

            // источники сразу очищаем локально; остаток вернётся в ответе
            if (useHand)
            {
                Item hand = Main.mouseItem;
                Item send = hand.Clone();
                if (handAmount > 0 && handAmount < hand.stack)
                {
                    send.stack = handAmount;   // положить только часть стака (ПКМ)
                    hand.stack -= handAmount;
                }
                else hand.TurnToAir();

                req.Srcs.Add(new Src { Kind = 0, Slot = 0, Item = send });
            }
            if (invSlots != null)
                foreach (int slot in invSlots)
                {
                    Item it = p.inventory[slot];
                    req.Srcs.Add(new Src { Kind = 1, Slot = (short)slot, Item = it.Clone() });
                    if (op == ChestOp.Deposit) info.Origins.Add((it.type, it.stack, p.Center));
                    it.TurnToAir();
                }

            Dispatch(te, req, info);
        }

        private static void Dispatch(UpgradeChestTE te, OpRequest req, FlyInfo info)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                ApplyResult(ChestOps.Execute(te, req), info);
                return;
            }

            ModPacket pk = ModContent.GetInstance<ExpandChest>().GetPacket();
            pk.Write(RequestId);
            pk.Write(te.ID);
            pk.Write((byte)req.Op);
            pk.Write(req.A);
            pk.Write(req.B);
            pk.Write((byte)((req.Right ? 1 : 0) | (req.Shift ? 2 : 0)));
            pk.Write((byte)req.Srcs.Count);
            foreach (var s in req.Srcs) WriteSrc(pk, s);
            pk.Write((ushort)req.Ints.Count);
            foreach (int v in req.Ints) pk.Write(v);
            pk.Send();

            pendingInfos.Enqueue(info);   // очередь идёт синхронно с ответами сервера
            pendingCount++;
            pendingUntil = Main.GameUpdateCount + 180; // страховка от зависания (3 сек)
        }

        /// Предметы, которые не поместились в инвентарь, возвращаются обратно в сундук (а не выбрасываются).
        private static void ReturnToChest(UpgradeChestTE te, List<Item> items)
        {
            const int Chunk = 50; // сервер принимает до 60 источников за запрос
            for (int start = 0; start < items.Count; start += Chunk)
            {
                var req = new OpRequest { Op = ChestOp.Deposit };
                for (int i = start; i < System.Math.Min(items.Count, start + Chunk); i++)
                    req.Srcs.Add(new Src { Kind = 2, Slot = (short)(i - start), Item = items[i] });
                Dispatch(te, req, new FlyInfo { Te = te, Loose = true });
            }
        }

        // ---------------- крафт: списание материалов из сундука ----------------

        public static void RequestConsume(UpgradeChestTE te, List<(int type, int amount)> items)
        {
            if (items.Count == 0) return;
            var req = new OpRequest { Op = ChestOp.Consume };
            foreach (var (type, amount) in items) { req.Ints.Add(type); req.Ints.Add(amount); }

            // в мультиплеере сразу списываем у себя (чтобы рецепты обновились), сервер подтвердит рассылкой;
            // в одиночной игре списание выполнит Dispatch
            if (Main.netMode != NetmodeID.SinglePlayer) te.RemoveItems(items);
            Dispatch(te, req, new FlyInfo { Te = te, Loose = true });
        }

        // ---------------- переименование ----------------

        public static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            return name.Length > UpgradeChestTE.MaxNameLength ? name.Substring(0, UpgradeChestTE.MaxNameLength) : name;
        }

        public static void Rename(UpgradeChestTE te, string name)
        {
            name = CleanName(name);
            if (Main.netMode == NetmodeID.SinglePlayer) { te.ChestName = name; return; }

            ModPacket p = ModContent.GetInstance<ExpandChest>().GetPacket();
            p.Write(RenameId);
            p.Write(te.ID);
            p.Write(name);
            p.Send();
        }

        public static void HandleRename(BinaryReader reader, int whoAmI)
        {
            int id = reader.ReadInt32();
            string name = CleanName(reader.ReadString());
            if (Main.netMode != NetmodeID.Server) return;
            if (!TileEntity.ByID.TryGetValue(id, out TileEntity t) || t is not UpgradeChestTE te || !IsNear(whoAmI, te)) return;

            te.ChestName = name;
            SendSync(te);
        }

        /// Ванильное "Сложить по стопкам в ближайшие сундуки" для наших сундуков.
        public static void QuickStackNearby(Player p)
        {
            var near = new List<(UpgradeChestTE te, float dist)>();
            foreach (var kv in TileEntity.ByPosition)
            {
                if (kv.Value is not UpgradeChestTE te) continue;
                Vector2 center = new Vector2(te.Position.X + 1, te.Position.Y + 1) * 16f;
                float d = Vector2.Distance(p.Center, center);
                if (d <= QuickStackRange) near.Add((te, d));
            }
            near.Sort((a, b) => a.dist.CompareTo(b.dist));

            foreach (var (te, _) in near)
            {
                var slots = new List<int>();
                for (int i = 49; i >= 10; i--)
                {
                    Item it = p.inventory[i];
                    if (!it.IsAir && !it.favorited && te.HasType(it.type) && te.HasSpaceFor(it)) slots.Add(i);
                }
                // слоты уже отправленных запросов очищены, поэтому не пересекаются
                if (slots.Count > 0) Request(te, ChestOp.Deposit, invSlots: slots, force: true);
            }
        }

        // ---------------- открытие / закрытие (анимация) ----------------

        /// Клиент сообщает, что смотрит внутрь сундука (или перестал).
        public static void SetViewing(UpgradeChestTE te, bool viewing)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
            {
                te.Open = viewing;
                return;
            }
            ModPacket p = ModContent.GetInstance<ExpandChest>().GetPacket();
            p.Write(ViewId);
            p.Write(te.ID);
            p.Write(viewing);
            p.Send();
        }

        public static void HandleView(BinaryReader reader, int whoAmI)
        {
            int id = reader.ReadInt32();
            bool viewing = reader.ReadBoolean();
            if (Main.netMode != NetmodeID.Server) return;
            if (!TileEntity.ByID.TryGetValue(id, out TileEntity t) || t is not UpgradeChestTE te) return;

            if (viewing)
            {
                if (!IsNear(whoAmI, te)) return;
                te.Viewers.Add(whoAmI);
            }
            else te.Viewers.Remove(whoAmI);

            RefreshOpen(te);
        }

        /// Пересчитывает Open по списку зрителей и рассылает, если изменилось.
        public static void RefreshOpen(UpgradeChestTE te)
        {
            bool now = te.Viewers.Count > 0;
            if (now == te.Open) return;
            te.Open = now;

            ModPacket p = ModContent.GetInstance<ExpandChest>().GetPacket();
            p.Write(OpenStateId);
            p.Write(te.ID);
            p.Write(now);
            p.Send();
        }

        public static void HandleOpenState(BinaryReader reader)
        {
            int id = reader.ReadInt32();
            bool open = reader.ReadBoolean();
            if (Main.netMode == NetmodeID.Server) return;
            if (TileEntity.ByID.TryGetValue(id, out TileEntity t) && t is UpgradeChestTE te)
                te.Open = open;
        }

        // ---------------- клиент: применение результата ----------------

        public static void ApplyResult(OpResult res) => ApplyResult(res, null);

        private static void ApplyResult(OpResult res, FlyInfo info)
        {
            Player p = Main.LocalPlayer;

            // анимация: для каждого источника считаем, сколько реально улетело в сундук
            if (info != null)
            {
                int delay = 6;
                bool any = false;
                for (int i = 0; i < info.Origins.Count && i < res.Returns.Count; i++)
                {
                    var o = info.Origins[i];
                    Item r = res.Returns[i].Item;
                    int remaining = r.IsAir ? 0 : (r.type == o.type ? r.stack : o.stack);
                    if (o.stack - remaining <= 0) continue;

                    FlyingItemSystem.Spawn(o.type, o.start, info.End, delay);
                    any = true;
                    delay = System.Math.Min(delay + 2, 46);
                }
                // держим сундук открытым, пока не прилетит последний предмет, потом он закроется
                if (any && info.Te != null)
                    info.Te.Pulse = System.Math.Max(info.Te.Pulse, delay + FlyingItemSystem.MaxFlightTicks + 4);
            }

            foreach (var s in res.Returns)
            {
                if (s.Item.IsAir) continue;

                if (s.Kind == 0)
                {
                    Item h = Main.mouseItem;
                    if (h.IsAir) Main.mouseItem = s.Item;
                    else if (h.type == s.Item.type && h.prefix == s.Item.prefix && h.stack + s.Item.stack <= h.maxStack)
                        h.stack += s.Item.stack;   // остаток вернулся к тому, что ещё в руке
                    else Give(p, s.Item);
                }
                else if (s.Kind == 1 && s.Slot >= 0 && s.Slot < p.inventory.Length && p.inventory[s.Slot].IsAir)
                    p.inventory[s.Slot] = s.Item;
                else
                    Give(p, s.Item);
            }

            // то, что из сундука не влезло в инвентарь, отправляем обратно в сундук
            var leftovers = new List<Item>();
            foreach (var it in res.Give)
            {
                if (it.IsAir) continue;
                Item left = TryGive(p, it);
                if (!left.IsAir) leftovers.Add(left);
            }
            if (leftovers.Count > 0)
            {
                if (info?.Te != null && !info.Loose) ReturnToChest(info.Te, leftovers);
                else foreach (var it in leftovers) Drop(p, it);
            }

            if (res.Blocked)
                Main.NewText(L.Get("BlockedWarning"), Color.OrangeRed);
            if (res.Changed)
                SoundEngine.PlaySound(SoundID.Grab);

            Recipe.FindRecipes();
        }

        /// Пытается положить в инвентарь, возвращает остаток.
        private static Item TryGive(Player p, Item item) =>
            p.GetItem(p.whoAmI, item, GetItemSettings.LootAllSettings);

        private static void Drop(Player p, Item item) =>
            p.QuickSpawnItemDirect(p.GetSource_Misc("ExpandChest"), item, item.stack);

        /// В инвентарь; если не влезло, выбрасываем рядом с игроком (используется для возврата своих же предметов).
        private static void Give(Player p, Item item)
        {
            Item left = TryGive(p, item);
            if (!left.IsAir) Drop(p, left);
        }

        // ---------------- сервер ----------------

        /// Сервер -> все клиенты: полное состояние хранилища (чанками, чтобы не превысить лимит 65 КБ).
        public static void SendSync(UpgradeChestTE te)
        {
            if (Main.netMode != NetmodeID.Server) return;

            var usedItems = new List<Item>();
            foreach (var it in te.items)
                if (!it.IsAir) usedItems.Add(it);

            int total = usedItems.Count;
            int offset = 0;
            bool first = true;

            do
            {
                int count = System.Math.Min(SyncChunkSize, total - offset);
                bool last = offset + count >= total;

                ModPacket p = ModContent.GetInstance<ExpandChest>().GetPacket();
                p.Write(SyncId);
                p.Write(te.ID);
                p.Write((byte)((first ? 1 : 0) | (last ? 2 : 0)));

                if (first)
                {
                    p.Write(te.Open);
                    p.Write(te.ChestName ?? "");
                    p.Write(te.AutoSortMode);
                    p.Write((byte)te.UpgradeStackCount);
                    foreach (var u in te.upgradeSlots)
                        if (!u.IsAir) ItemIO.Send(u, p, true);
                }

                p.Write((ushort)count);
                for (int i = 0; i < count; i++)
                    ItemIO.Send(usedItems[offset + i], p, true);

                p.Send();

                offset += count;
                first = false;
            }
            while (offset < total);
        }

        public static void HandleSync(BinaryReader reader)
        {
            int id = reader.ReadInt32();
            byte flags = reader.ReadByte();
            bool first = (flags & 1) != 0;
            bool last = (flags & 2) != 0;

            SyncBuffer buf;
            if (first)
            {
                buf = new SyncBuffer
                {
                    Open = reader.ReadBoolean(),
                    ChestName = reader.ReadString(),
                    AutoSortMode = reader.ReadInt32()
                };
                int ucount = reader.ReadByte();
                for (int i = 0; i < ucount; i++)
                    buf.Upgrades.Add(ItemIO.Receive(reader, true));
                syncBuffers[id] = buf;
            }
            else if (!syncBuffers.TryGetValue(id, out buf))
            {
                buf = null;
            }

            int count = reader.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                Item it = ItemIO.Receive(reader, true);
                buf?.Items.Add(it);
            }

            if (Main.netMode == NetmodeID.Server) return; // клиентам состояние не доверяем
            if (!last || buf == null) return;

            syncBuffers.Remove(id);
            if (TileEntity.ByID.TryGetValue(id, out TileEntity t) && t is UpgradeChestTE te)
            {
                te.ApplySyncData(buf.Open, buf.ChestName, buf.AutoSortMode, buf.Upgrades, buf.Items);
                Recipe.FindRecipes(true);   // материалы сундука могли измениться
            }
        }

        public static void HandleRequest(BinaryReader reader, int whoAmI)
        {
            int id = reader.ReadInt32();
            var req = new OpRequest
            {
                Op = (ChestOp)reader.ReadByte(),
                A = reader.ReadInt32(),
                B = reader.ReadInt32()
            };
            byte flags = reader.ReadByte();
            req.Right = (flags & 1) != 0;
            req.Shift = (flags & 2) != 0;
            int count = reader.ReadByte();
            for (int i = 0; i < count; i++) req.Srcs.Add(ReadSrc(reader));
            int intCount = reader.ReadUInt16();
            for (int i = 0; i < intCount && i < 400; i++) req.Ints.Add(reader.ReadInt32());

            if (Main.netMode != NetmodeID.Server) return;

            OpResult res;
            if (count <= ChestOps.MaxSrcs
                && TileEntity.ByID.TryGetValue(id, out TileEntity t) && t is UpgradeChestTE te
                && IsNear(whoAmI, te))
            {
                res = ChestOps.Execute(te, req);
                if (res.Changed) SendSync(te);
            }
            else
            {
                // отказ: просто возвращаем всё как было
                res = new OpResult();
                res.Returns.AddRange(req.Srcs);
            }
            SendReply(whoAmI, res);
        }

        private static bool IsNear(int whoAmI, UpgradeChestTE te)
        {
            Player pl = Main.player[whoAmI];
            Vector2 center = new Vector2(te.Position.X + 1, te.Position.Y + 1) * 16f;
            return pl.active && Vector2.Distance(pl.Center, center) <= MaxDistance;
        }

        private static void SendReply(int toClient, OpResult res)
        {
            ModPacket p = ModContent.GetInstance<ExpandChest>().GetPacket();
            p.Write(ReplyId);
            p.Write((byte)((res.Changed ? 1 : 0) | (res.Blocked ? 2 : 0)));
            p.Write((byte)res.Returns.Count);
            foreach (var s in res.Returns) WriteSrc(p, s);
            p.Write((ushort)res.Give.Count);
            foreach (var it in res.Give) ItemIO.Send(it, p, true);
            p.Send(toClient);
        }

        // ---------------- клиент: ответ сервера ----------------

        public static void HandleReply(BinaryReader reader)
        {
            byte flags = reader.ReadByte();
            var res = new OpResult { Changed = (flags & 1) != 0, Blocked = (flags & 2) != 0 };
            int rc = reader.ReadByte();
            for (int i = 0; i < rc; i++) res.Returns.Add(ReadSrc(reader));
            int gc = reader.ReadUInt16();
            for (int i = 0; i < gc; i++) res.Give.Add(ItemIO.Receive(reader, true));

            if (Main.netMode == NetmodeID.Server) return;
            pendingCount = System.Math.Max(0, pendingCount - 1);
            if (pendingCount == 0) pendingUntil = 0;
            FlyInfo info = pendingInfos.Count > 0 ? pendingInfos.Dequeue() : null;
            ApplyResult(res, info);
        }

        private static void WriteSrc(BinaryWriter w, Src s)
        {
            w.Write(s.Kind);
            w.Write(s.Slot);
            ItemIO.Send(s.Item, w, true);
        }

        private static Src ReadSrc(BinaryReader r) => new Src
        {
            Kind = r.ReadByte(),
            Slot = r.ReadInt16(),
            Item = ItemIO.Receive(r, true)
        };
    }
}
