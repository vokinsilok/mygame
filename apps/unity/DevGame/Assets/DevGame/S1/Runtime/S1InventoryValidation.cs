using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DevGame.S1
{
    public sealed partial class ExpeditionState
    {
        private void ValidateInventory()
        {
            if(items==null||items.Count>MaximumInventoryNodes)throw new InvalidDataException("S1_ITEM_COUNT");
            var ids=new Dictionary<Guid,S1InventoryItem>();var slots=new HashSet<S1ItemSlot>();var originUtf8=new UTF8Encoding(false,true);
            foreach(var item in items)
            {
                if(item==null||item.Id==Guid.Empty||ids.ContainsKey(item.Id)||item.ParentId==item.Id)throw new InvalidDataException("S1_ITEM_UID");
                if(!Finite(item.H)||!Finite(item.M)||item.H<0||item.M<0||item.H>item.M||item.M>100)throw new InvalidDataException("S2_ITEM_DURABILITY");
                if(item.Template==S1ItemTemplate.Water?(item.WaterMl<=0||item.WaterMl>item.Quantity*1000||item.Quantity!=(item.WaterMl+999)/1000):item.WaterMl!=0)throw new InvalidDataException("S2_WATER_VOLUME");
                if(item.Contaminated&&item.Template!=S1ItemTemplate.Food&&item.Template!=S1ItemTemplate.Water)throw new InvalidDataException("S2_CONTAMINATED_TEMPLATE");
                ids.Add(item.Id,item);S1InventoryCatalog.UnitGrams(item.Template);
                if((byte)item.Slot>(byte)S1ItemSlot.Artifact6||item.Quantity<0||item.Quantity>S1InventoryCatalog.StackLimit(item.Template)||
                    (item.Quantity==0&&(!S3WeaponCatalog.IsAmmo(item.Template)||item.ParentId==Guid.Empty)))throw new InvalidDataException("S1_ITEM_QUANTITY_SLOT");
                if(string.IsNullOrEmpty(item.Origin)||item.Origin.Length>64)throw new InvalidDataException("S1_ITEM_ORIGIN");
                try {if(originUtf8.GetByteCount(item.Origin)>64)throw new InvalidDataException("S1_ITEM_ORIGIN");}
                catch(EncoderFallbackException error){throw new InvalidDataException("S1_ITEM_ORIGIN",error);}
                float capacity=item.Template==S4ZoneItems.EmissionProtection||item.Template==S4ZoneItems.PsiProtection?180:item.Template==S1ItemTemplate.Battery?S1InventoryCatalog.BatteryCapacitySeconds:item.Template==S1ItemTemplate.Artifact?S1InventoryCatalog.ArtifactCapacitySeconds:0;
                if(!Finite(item.ChargeSeconds)||item.ChargeSeconds<0||item.ChargeSeconds>capacity)throw new InvalidDataException("S1_ITEM_CHARGE");
                if(item.Slot!=S1ItemSlot.Storage&&item.Slot!=S1ItemSlot.Attachment&&item.Slot!=S1ItemSlot.Chamber&&!slots.Add(item.Slot))throw new InvalidDataException("S1_SLOT_OCCUPIED");
            }
            foreach(var item in items)
            {
                if(S4ZoneItems.ActiveSlot(item.Slot))
                {if(item.Template!=S1ItemTemplate.Artifact||!ids.TryGetValue(item.ParentId,out var beltParent)||beltParent.Template!=S4ZoneItems.Belt)throw new InvalidDataException("S4_ARTIFACT_BELT_PARENT");}
                else if(item.Slot==S1ItemSlot.Chamber)
                {if(!ids.TryGetValue(item.ParentId,out var chamberParent)||!S3WeaponCatalog.IsFirearm(chamberParent.Template)||item.Template!=S3WeaponCatalog.Profile(chamberParent.Template).Ammunition)throw new InvalidDataException("S3_CHAMBER_PARENT");}
                else if(item.Slot==S1ItemSlot.Attachment)
                {
                    if(!ids.TryGetValue(item.ParentId,out var parent)||!AttachmentAllowed(item.Template,parent.Template))throw new InvalidDataException("S1_ATTACHMENT");
                }
                else if(item.ParentId!=Guid.Empty||!SlotAllowed(item.Template,item.Slot))throw new InvalidDataException("S1_ITEM_SLOT");
                var visited=new HashSet<Guid>();var cursor=item;
                while(cursor.ParentId!=Guid.Empty)
                {
                    if(!visited.Add(cursor.Id)||!ids.TryGetValue(cursor.ParentId,out cursor))throw new InvalidDataException("S1_ATTACHMENT_CYCLE");
                }
            }
            foreach(var magazine in items.Where(i=>i.Template==S1ItemTemplate.Magazine||i.Template==S1ItemTemplate.M700FixedMagazine||i.Template==S1ItemTemplate.P9Magazine||i.Template==S1ItemTemplate.S9Magazine))
            {
                var ammo=items.Where(i=>i.ParentId==magazine.Id).ToArray();
                if(ammo.Length!=1||ammo[0].Template!=S3WeaponCatalog.MagazineAmmunition(magazine.Template)||ammo[0].Quantity>S3WeaponCatalog.MagazineCapacity(magazine.Template))throw new InvalidDataException("S1_MAGAZINE_CONTENT");
            }
            foreach(var detector in items.Where(i=>i.Template==S1ItemTemplate.Detector||i.Template==S1ItemTemplate.Radio))
                if(items.Count(i=>i.ParentId==detector.Id)>1)throw new InvalidDataException("S1_DETECTOR_BATTERY");
            foreach(var artifactCase in items.Where(i=>i.Template==S1ItemTemplate.ArtifactCase))
                if(items.Count(i=>i.ParentId==artifactCase.Id)>1)throw new InvalidDataException("S1_CASE_CONTENT");
            foreach(var rifle in items.Where(i=>S3WeaponCatalog.IsSelfLoading(i.Template)))
                if(items.Count(i=>i.ParentId==rifle.Id&&i.Slot!=S1ItemSlot.Chamber)>1)throw new InvalidDataException("S1_RIFLE_MAGAZINES");
            // Перевес сам по себе валиден: вещи не исчезают при снятии рюкзака/снижении лимита.
            ValidateWeapons();_=WeightGrams;_=CarryLimitGrams;
        }
        private int Count(S1ItemTemplate type)=>items.Count(i=>i.Template==type);
        private static bool AttachmentAllowed(S1ItemTemplate child,S1ItemTemplate parent)
            =>child==S1ItemTemplate.S9Magazine&&parent==S1ItemTemplate.S9||child==S1ItemTemplate.Ammo9x19&&parent==S1ItemTemplate.S9Magazine||child==S1ItemTemplate.P9Magazine&&parent==S1ItemTemplate.P9||child==S1ItemTemplate.Ammo9x19&&parent==S1ItemTemplate.P9Magazine||child==S1ItemTemplate.M700FixedMagazine&&parent==S1ItemTemplate.M700||child==S1ItemTemplate.Ammo308&&parent==S1ItemTemplate.M700FixedMagazine||child==S1ItemTemplate.Magazine&&parent==S1ItemTemplate.Rifle||child==S1ItemTemplate.Ammo&&parent==S1ItemTemplate.Magazine||child==S1ItemTemplate.Battery&&(parent==S1ItemTemplate.Detector||parent==S1ItemTemplate.Radio)||child==S1ItemTemplate.Artifact&&parent==S1ItemTemplate.ArtifactCase;
        private static bool SlotAllowed(S1ItemTemplate type,S1ItemSlot slot)
        {
            if(type==S1ItemTemplate.Battery||type==S1ItemTemplate.M700FixedMagazine)return false;
            if(type==S1ItemTemplate.Artifact)return slot==S1ItemSlot.Storage;
            if(slot==S1ItemSlot.Storage||slot==S1ItemSlot.Hands)return true;
            return type==S4ZoneItems.Belt&&slot==S4ZoneItems.BeltSlot||type==S4ZoneItems.EmissionProtection&&slot==S1ItemSlot.Armor||type==S4ZoneItems.PsiProtection&&slot==S1ItemSlot.Headgear||type==S1ItemTemplate.ArmorVest&&slot==S1ItemSlot.Armor||type==S1ItemTemplate.Helmet&&slot==S1ItemSlot.Headgear||S3WeaponCatalog.IsFirearm(type)&&slot==S1ItemSlot.Weapon||type==S1ItemTemplate.Torso&&slot==S1ItemSlot.Torso||type==S1ItemTemplate.Pants&&slot==S1ItemSlot.Pants||type==S1ItemTemplate.Boots&&slot==S1ItemSlot.Boots||type==S1ItemTemplate.Backpack&&slot==S1ItemSlot.Backpack||type==S1ItemTemplate.Knife&&slot==S1ItemSlot.Sheath||type==S1ItemTemplate.ArtifactCase&&slot==S1ItemSlot.CaseMount;
        }
    }
}
