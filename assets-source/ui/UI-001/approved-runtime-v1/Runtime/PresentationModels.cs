using System;
using UnityEngine;

namespace DevGame.Presentation
{
    public enum ViewState { Ready, Loading, Pending, Error, Empty, Stale, Full, Denied }
    public enum ItemCategory { All, Equipment, Weapons, Supplies, Materials, Other }
    public enum ItemAction { TakeInHands, StowHands, Equip, Unequip, Use }

    [Serializable] public sealed class ActionSnapshot
    {
        public ItemAction Action;
        public bool Allowed;
        public string Reason = "";
    }
    [Serializable] public sealed class ItemSnapshot
    {
        public string Id = "", Name = "", Description = "", Location = "", Condition = "";
        public ItemCategory Category;
        public int Quantity = 1;
        public long WeightGrams;
        public Sprite Icon;
        public ActionSnapshot[] Actions = Array.Empty<ActionSnapshot>();
    }
    [Serializable] public sealed class EquipmentSnapshot
    {
        public string Slot = "", ItemName = "Не занято", ItemId = "";
    }
    [Serializable] public sealed class InventorySnapshot
    {
        public ViewState State;
        public string Message = "", Revision = "";
        public long WeightGrams, CapacityGrams;
        public ItemSnapshot[] Items = Array.Empty<ItemSnapshot>();
        public EquipmentSnapshot[] Equipment = Array.Empty<EquipmentSnapshot>();
        public Texture CharacterPreview; // Готовый RenderTexture/рендер от адаптера, не AI-концепт.
    }
    [Serializable] public sealed class HudSnapshot
    {
        public string Callsign = "", Location = "", Interaction = "", Action = "", Message = "";
        public string InventoryBinding = "", VoiceBinding = "";
        public float Hunger, Thirst, Stamina; // Нормализованные значения 0..1 от адаптера.
        public string Blood = "", Hands = "Руки свободны";
        // Необязательные owner-only поля. Отсутствие не заменяется макетными данными.
        public float HeadingDegrees = float.NaN;
        public string CompassMarker = "", InteractionBinding = "", FireMode = "", WeaponCondition = "";
        public int AmmoInMagazine = -1, AmmoReserve = -1;
        public string RadioFrequency = "", RadioStatus = "";
        public bool RadioTransmitting;
        public Texture MiniMapTexture;
        public string MiniMapLabel = "", MiniMapMessage = "Карта пока недоступна";
        public string[] ChatLines = Array.Empty<string>();
    }
    [Serializable] public sealed class TradeLineSnapshot
    {
        public string Name = "", Disposition = "";
        public int Quantity;
        public long Amount;
    }
    [Serializable] public sealed class TradeSnapshot
    {
        public ViewState State;
        public string TraderId = "", TraderName = "", Token = "", Revision = "", Message = "";
        public string PaymentSource = "", Direction = "";
        public bool CanConfirm;
        public long Total;
        public string ItemName = "", Description = "";
        public Sprite PreviewIcon;
        public TradeLineSnapshot[] Lines = Array.Empty<TradeLineSnapshot>();
    }
    public readonly struct ItemIntent
    {
        public readonly string ItemId, Revision;
        public readonly ItemAction Action;
        public ItemIntent(string itemId, ItemAction action, string revision)
        { ItemId = itemId; Action = action; Revision = revision; }
    }
    public readonly struct TradeIntent
    {
        public readonly string TraderId, Token, Revision;
        public TradeIntent(string traderId, string token, string revision)
        { TraderId = traderId; Token = token; Revision = revision; }
    }
}
