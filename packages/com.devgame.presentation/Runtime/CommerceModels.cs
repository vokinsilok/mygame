using System;
using UnityEngine;

namespace DevGame.Presentation
{
    public enum TradeDirection { Buy, Sell }
    [Serializable] public sealed class CatalogEntrySnapshot
    {
        public string Id = "", Name = "", Description = "", DeniedReason = "";
        public int Stock;
        public bool CanQuote;
        public Sprite Icon;
        public long WeightGrams = -1;
        public ItemCategory Category = ItemCategory.Other;
    }
    [Serializable] public sealed class SaleItemSnapshot
    {
        public string ItemId = "", Name = "", Description = "", DeniedReason = "";
        public bool CanQuote;
        public Sprite Icon;
        public long WeightGrams = -1;
        public ItemCategory Category = ItemCategory.Other;
    }
    [Serializable] public sealed class TraderSnapshot
    {
        public string Id = "", Name = "", AccessReason = "";
        public bool Near;
        public CatalogEntrySnapshot[] Catalog = Array.Empty<CatalogEntrySnapshot>();
        public SaleItemSnapshot[] SaleItems = Array.Empty<SaleItemSnapshot>();
    }
    [Serializable] public sealed class TradeCatalogSnapshot
    {
        public ViewState State;
        public string Revision = "", Message = "";
        public bool HasMore;
        public TraderSnapshot[] Traders = Array.Empty<TraderSnapshot>();
    }
    public readonly struct QuoteIntent
    {
        public readonly TradeDirection Direction;
        public readonly string TraderId, CatalogId, ItemId, Revision;
        public readonly int Quantity;
        public QuoteIntent(TradeDirection direction, string traderId, string catalogId, string itemId, int quantity, string revision)
        { Direction = direction; TraderId = traderId; CatalogId = catalogId; ItemId = itemId; Quantity = quantity; Revision = revision; }
    }
}
