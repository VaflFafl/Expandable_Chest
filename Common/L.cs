using System.Collections.Generic;
using Terraria.Localization;
using Terraria.ModLoader;

namespace ExpandChest.Common
{
    /// Тексты интерфейса: ключи Mods.ExpandChest.UI.* из Localization/*.hjson.
    /// 1) Ключи регистрируются при загрузке мода (tModLoader применяет переводы только к зарегистрированным ключам).
    /// 2) Если перевод всё равно не подгрузился (файл hjson пересохранён игрой без раздела UI и т.п.),
    ///    используются встроенные запасные тексты: русский для ru, иначе английский. Ключи в интерфейсе не показываются.
    public static class L
    {
        private static readonly Dictionary<string, string> En = new()
        {
            ["DefaultTitle"] = "Expandable Chest",
            ["ChestNamePlaceholder"] = "Chest name",
            ["SearchPlaceholder"] = "Search...",
            ["LootAll"] = "Loot All",
            ["QuickStack"] = "Quick Stack",
            ["Rename"] = "Rename",
            ["SaveName"] = "Save name",
            ["SortLabel"] = "Sort: {0}",
            ["SortType"] = "by type",
            ["SortName"] = "by name",
            ["SortCount"] = "by count",
            ["SortId"] = "by ID",
            ["SortOff"] = "off",
            ["SortHint"] = "Click to change the sort mode (type / name / count / ID / off). Items you add later are sorted automatically",
            ["Capacity"] = "Cells: {0}/{1}  Types: {2}",
            ["DropHint"] = "Chest is empty: click here\nwith an item to put it in",
            ["UpgradeHint"] = "Upgrade slot: put chests of any kind here (+{0} cells each, {1} at most)",
            ["BlockedWarning"] = "Free some cells first: the storage would not fit into the reduced capacity."
        };

        private static readonly Dictionary<string, string> Ru = new()
        {
            ["DefaultTitle"] = "Расширяемый сундук",
            ["ChestNamePlaceholder"] = "Название сундука",
            ["SearchPlaceholder"] = "Поиск...",
            ["LootAll"] = "Забрать всё",
            ["QuickStack"] = "Быстрая стопка",
            ["Rename"] = "Переименовать",
            ["SaveName"] = "Сохранить имя",
            ["SortLabel"] = "Сортировка: {0}",
            ["SortType"] = "по типу",
            ["SortName"] = "по имени",
            ["SortCount"] = "по кол-ву",
            ["SortId"] = "по ID",
            ["SortOff"] = "выкл",
            ["SortHint"] = "ЛКМ: сменить режим сортировки (тип / имя / количество / ID / выкл). Новые предметы сортируются автоматически",
            ["Capacity"] = "Ячеек: {0}/{1}  Типов: {2}",
            ["DropHint"] = "Сундук пуст: кликните сюда предметом,\nчтобы положить его",
            ["UpgradeHint"] = "Слот улучшения: положите сюда сундуки любого вида (+{0} ячеек за каждый, всего не больше {1})",
            ["BlockedWarning"] = "Сначала освободите ячейки: хранилище не уместится в уменьшенную ёмкость."
        };

        public static void Register(Mod mod)
        {
            foreach (var kv in En)
            {
                string text = kv.Value;
                mod.GetLocalization("UI." + kv.Key, () => text);   // английский текст как значение по умолчанию
            }
        }

        private static bool IsRussian =>
            Language.ActiveCulture?.CultureInfo?.TwoLetterISOLanguageName == "ru";

        public static string Get(string key, params object[] args)
        {
            string value = ModContent.GetInstance<ExpandChest>().GetLocalization("UI." + key).Format(args);

            // не подгрузилось: вернулся сам ключ
            if (string.IsNullOrEmpty(value) || value.StartsWith("Mods.ExpandChest."))
            {
                var table = IsRussian ? Ru : En;
                if (!table.TryGetValue(key, out string fallback) && !En.TryGetValue(key, out fallback))
                    return key;
                value = args.Length > 0 ? string.Format(fallback, args) : fallback;
            }
            return value;
        }
    }
}
