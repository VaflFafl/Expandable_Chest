using System;
using System.Collections.Generic;
using ExpandChest.Content.Tiles;
using ExpandChest.UI;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace ExpandChest.Common
{
    /// Крафт из предметов сундука: открытый сундук + (если есть предмет-разрешение) закрытые сундуки рядом.
    public static class ChestCrafting
    {
        /// Предметы-разрешения, зарегистрированные другими модами через Mod.Call.
        public static readonly HashSet<int> ExtraEnablers = new();

        private static bool Carries(Player p, int type)
        {
            for (int i = 0; i < 58 && i < p.inventory.Length; i++)
                if (p.inventory[i].type == type && p.inventory[i].stack > 0) return true;
            for (int i = 0; i < 10 && i < p.armor.Length; i++)   // броня и аксессуары
                if (p.armor[i].type == type && p.armor[i].stack > 0) return true;
            return false;
        }

        public static bool HasEnabler(Player p)
        {
            var cfg = ModContent.GetInstance<ExpandChestConfig>();
            if (cfg == null) return false;

            foreach (var def in cfg.CraftFromClosedChestItems)
                if (def != null && def.Type > 0 && Carries(p, def.Type)) return true;
            foreach (int t in ExtraEnablers)
                if (Carries(p, t)) return true;
            return false;
        }

        /// Сундуки, предметы которых сейчас можно использовать для крафта.
        public static List<UpgradeChestTE> Sources(Player p)
        {
            var list = new List<UpgradeChestTE>();
            if (Main.netMode == Terraria.ID.NetmodeID.Server || p == null) return list;

            var cfg = ModContent.GetInstance<ExpandChestConfig>();
            if (cfg == null) return list;

            var open = ModContent.GetInstance<ChestUISystem>()?.CurrentChest;
            if (cfg.CraftFromOpenChest && open != null) list.Add(open);

            if (HasEnabler(p))
            {
                float range = cfg.NearbyRadiusTiles * 16f;
                foreach (var kv in TileEntity.ByPosition)
                {
                    if (kv.Value is not UpgradeChestTE te || list.Contains(te)) continue;
                    Vector2 center = new Vector2(te.Position.X + 1, te.Position.Y + 1) * 16f;
                    if (Vector2.Distance(p.Center, center) <= range) list.Add(te);
                }
            }
            return list;
        }

        public static Dictionary<int, int> CountInventory(Player p)
        {
            var d = new Dictionary<int, int>();
            void Add(Item it) { if (it != null && !it.IsAir) d[it.type] = d.GetValueOrDefault(it.type) + it.stack; }

            for (int i = 0; i < 58 && i < p.inventory.Length; i++) Add(p.inventory[i]);
            if (p.useVoidBag()) foreach (var it in p.bank4.item) Add(it);

            if (p.chest >= 0 && p.chest < Main.chest.Length && Main.chest[p.chest]?.item != null)
            {
                foreach (var it in Main.chest[p.chest].item) Add(it);
            }
            else if (p.chest == -2) foreach (var it in p.bank.item) Add(it);
            else if (p.chest == -3) foreach (var it in p.bank2.item) Add(it);
            else if (p.chest == -4) foreach (var it in p.bank3.item) Add(it);
            else if (p.chest == -5 && !p.useVoidBag()) foreach (var it in p.bank4.item) Add(it);

            return d;
        }

        private static Dictionary<int, int> CountChest(UpgradeChestTE te)
        {
            var d = new Dictionary<int, int>();
            foreach (var g in te.Groups) d[g.Type] = d.GetValueOrDefault(g.Type) + g.Total;
            return d;
        }

        private static bool Accepts(Recipe r, int have, int need) => have == need || r.AcceptedByItemGroups(have, need);

        /// Можно ли сделать рецепт из инвентаря + материалов сундуков (станции и условия проверяем как ваниль).
        public static bool CanCraft(Recipe recipe, Player p, Dictionary<int, int> total)
        {
            if (recipe.createItem.type <= 0) return false;

            foreach (int tile in recipe.requiredTile)
            {
                if (tile < 0) break;
                if (!p.adjTile[tile]) return false;
            }
            if (!RecipeLoader.RecipeAvailable(recipe)) return false;

            bool hasGroups = recipe.acceptedGroups.Count > 0;
            foreach (Item r in recipe.requiredItem)
            {
                if (r.type <= 0) break;
                int have;
                if (!hasGroups)
                {
                    have = total.GetValueOrDefault(r.type);
                }
                else
                {
                    have = 0;
                    foreach (var kv in total)
                        if (Accepts(recipe, kv.Key, r.type)) have += kv.Value;
                }
                if (have < r.stack) return false;
            }
            return true;
        }

        /// После обычного FindRecipes добавляет рецепты, которые становятся доступны благодаря сундукам.
        public static void ExtendAvailableRecipes(Player p, List<UpgradeChestTE> sources, int prevRecipe, float prevY)
        {
            var total = CountInventory(p);
            foreach (var te in sources)
                foreach (var kv in CountChest(te))
                    total[kv.Key] = total.GetValueOrDefault(kv.Key) + kv.Value;

            var existing = new HashSet<int>();
            for (int i = 0; i < Main.numAvailableRecipes; i++) existing.Add(Main.availableRecipe[i]);

            var result = new List<int>();
            for (int n = 0; n < Recipe.numRecipes; n++)
                if (existing.Contains(n) || CanCraft(Main.recipe[n], p, total)) result.Add(n);

            int limit = Math.Min(result.Count, Main.availableRecipe.Length);
            if (limit == Main.numAvailableRecipes) return; // ничего не добавилось

            Main.numAvailableRecipes = limit;
            for (int i = 0; i < limit; i++)
            {
                Main.availableRecipe[i] = result[i];
                Main.availableRecipeY[i] = 65f * i;
            }

            // сохраняем позицию прокрутки на прежнем рецепте (как это делает ваниль)
            int focus = prevRecipe >= 0 ? result.IndexOf(prevRecipe) : -1;
            if (focus < 0 || focus >= limit) focus = Math.Clamp(Main.focusRecipe, 0, Math.Max(0, limit - 1));
            Main.focusRecipe = focus;
            if (limit > 0)
            {
                float shift = Main.availableRecipeY[focus] - prevY;
                for (int i = 0; i < limit; i++) Main.availableRecipeY[i] -= shift;
            }
        }

        /// Всё, чего не хватило в инвентаре для только что созданного предмета, списываем из сундуков.
        public static void ConsumeShortfall(Recipe recipe, List<Item> consumed, Player p, List<UpgradeChestTE> sources)
        {
            var invLeft = CountInventory(p);
            var chestLeft = new Dictionary<UpgradeChestTE, Dictionary<int, int>>();
            var plan = new Dictionary<UpgradeChestTE, List<(int type, int amount)>>();

            foreach (Item r in recipe.requiredItem)
            {
                if (r.type <= 0) break;

                int got = 0;
                foreach (var c in consumed)
                    if (Accepts(recipe, c.type, r.type)) got += c.stack;

                int need = r.stack - got;
                if (need <= 0) continue;

                // Если часть (или весь) остаток остался в инвентаре (например, сработал шанс сохранить материал
                // на алхимическом столе), вычитаем доступный остаток инвентаря, но не обнуляем реальную нехватку.
                int invAvailable = 0;
                foreach (var kv in invLeft)
                    if (kv.Value > 0 && Accepts(recipe, kv.Key, r.type)) invAvailable += kv.Value;

                need -= invAvailable;
                if (need <= 0) continue;

                foreach (var te in sources)
                {
                    if (need <= 0) break;
                    if (!chestLeft.TryGetValue(te, out var counts)) chestLeft[te] = counts = CountChest(te);

                    foreach (int key in new List<int>(counts.Keys))
                    {
                        if (need <= 0) break;
                        if (counts[key] <= 0 || !Accepts(recipe, key, r.type)) continue;

                        int take = Math.Min(need, counts[key]);
                        counts[key] -= take;
                        need -= take;

                        if (!plan.TryGetValue(te, out var list)) plan[te] = list = new List<(int, int)>();
                        list.Add((key, take));
                    }
                }
            }

            foreach (var kv in plan)
                ChestNet.RequestConsume(kv.Key, kv.Value);
        }
    }

    public class ChestCraftingSystem : ModSystem
    {
        public override void Load() => On_Recipe.FindRecipes += FindRecipesHook;
        public override void Unload() => On_Recipe.FindRecipes -= FindRecipesHook;

        private static void FindRecipesHook(On_Recipe.orig_FindRecipes orig, bool canDelayCheck)
        {
            if (canDelayCheck || Main.dedServ || Main.gameMenu || Main.LocalPlayer == null)
            {
                orig(canDelayCheck);
                return;
            }

            int prevRecipe = -1;
            float prevY = 0f;
            if (Main.numAvailableRecipes > 0 && Main.focusRecipe >= 0 && Main.focusRecipe < Main.numAvailableRecipes)
            {
                prevRecipe = Main.availableRecipe[Main.focusRecipe];
                prevY = Main.availableRecipeY[Main.focusRecipe];
            }

            orig(false);

            if (Main.guideItem.type > 0) return; // режим "что можно сделать из предмета гида": не трогаем

            var sources = ChestCrafting.Sources(Main.LocalPlayer);
            if (sources.Count > 0)
                ChestCrafting.ExtendAvailableRecipes(Main.LocalPlayer, sources, prevRecipe, prevY);
        }
    }

    /// Официальный хук: после крафта списываем недостающее из сундуков
    /// (GlobalRecipe устарел; вместо него GlobalItem.OnCreated с контекстом рецепта).
    public class ChestCraftItem : GlobalItem
    {
        public override void OnCreated(Item item, ItemCreationContext context)
        {
            if (Main.dedServ || context is not RecipeItemCreationContext rctx) return;

            Recipe recipe = rctx.Recipe;
            List<Item> consumed = rctx.ConsumedItems;
            if (recipe == null || consumed == null) return;

            var sources = ChestCrafting.Sources(Main.LocalPlayer);
            if (sources.Count > 0)
                ChestCrafting.ConsumeShortfall(recipe, consumed, Main.LocalPlayer, sources);
        }
    }

    /// Раз в полсекунды обновляем список рецептов, пока открыт инвентарь (игрок мог подойти к сундукам / взять предмет).
    public class ChestCraftPlayer : ModPlayer
    {
        public override void PostUpdate()
        {
            if (Player.whoAmI != Main.myPlayer || !Main.playerInventory) return;
            if (Main.GameUpdateCount % 30 != 0) return;
            if (ChestCrafting.HasEnabler(Player)) Recipe.FindRecipes(true);
        }
    }
}
