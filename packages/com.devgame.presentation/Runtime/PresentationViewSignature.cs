using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DevGame.Presentation
{
    // Только ключ видимого содержимого. Revision модели обновляется всегда и читается при intent.
    internal static class PresentationViewSignature
    {
        static void Part(StringBuilder key, object value)
        {
            string text = value is UnityEngine.Object asset ? asset.GetInstanceID().ToString(CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            key.Append(text.Length).Append(':').Append(text);
        }
        internal static string Inventory(InventorySnapshot model)
        {
            var key = new StringBuilder(); Part(key, model.State); Part(key, model.Message); Part(key, model.WeightGrams); Part(key, model.CapacityGrams); Part(key, model.CharacterPreview);
            Part(key, model.Items?.Length ?? 0);
            foreach (var item in model.Items ?? Array.Empty<ItemSnapshot>())
            {
                if (item == null) { Part(key, null); continue; }
                Part(key, item.Id); Part(key, item.Name); Part(key, item.Description); Part(key, item.Location); Part(key, item.Condition); Part(key, item.Category); Part(key, item.Quantity); Part(key, item.WeightGrams); Part(key, item.Icon);
                Part(key, item.Actions?.Length ?? 0);
                foreach (var action in item.Actions ?? Array.Empty<ActionSnapshot>()) if (action != null) { Part(key, action.Action); Part(key, action.Allowed); Part(key, action.Reason); }
            }
            Part(key, model.Equipment?.Length ?? 0);
            foreach (var slot in model.Equipment ?? Array.Empty<EquipmentSnapshot>()) if (slot != null) { Part(key, slot.Slot); Part(key, slot.ItemId); Part(key, slot.ItemName); }
            return key.ToString();
        }
        internal static string Catalog(TradeCatalogSnapshot model)
        {
            var key = new StringBuilder(); Part(key, model.State); Part(key, model.Message); Part(key, model.HasMore);
            Part(key, model.Traders?.Length ?? 0);
            foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>())
            {
                if (trader == null) { Part(key, null); continue; }
                Part(key, trader.Id); Part(key, trader.Name); Part(key, trader.Near); Part(key, trader.AccessReason);
                Part(key, trader.Catalog?.Length ?? 0);
                foreach (var row in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>()) if (row != null)
                { Part(key, row.Id); Part(key, row.Name); Part(key, row.Description); Part(key, row.DeniedReason); Part(key, row.Stock); Part(key, row.CanQuote); Part(key, row.WeightGrams); Part(key, row.Category); Part(key, row.Icon); }
                Part(key, trader.SaleItems?.Length ?? 0);
                foreach (var row in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>()) if (row != null)
                { Part(key, row.ItemId); Part(key, row.Name); Part(key, row.Description); Part(key, row.DeniedReason); Part(key, row.CanQuote); Part(key, row.WeightGrams); Part(key, row.Category); Part(key, row.Icon); }
            }
            return key.ToString();
        }
    }
}
