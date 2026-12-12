using System;
using System.Linq;

namespace DevGame.S1
{
    public sealed class S4ArtifactBenefits
    {
        public float StaminaRecovery,CarryWeight,TemperatureResistance,BleedingReduction;
        internal void Add(S4ArtifactEffect effect,float value)
        {switch(effect){case S4ArtifactEffect.StaminaRecovery:StaminaRecovery=Math.Min(.5f,StaminaRecovery+value);break;case S4ArtifactEffect.CarryWeight:CarryWeight=Math.Min(.5f,CarryWeight+value);break;case S4ArtifactEffect.TemperatureResistance:TemperatureResistance=Math.Min(.5f,TemperatureResistance+value);break;case S4ArtifactEffect.BleedingReduction:BleedingReduction=Math.Min(.5f,BleedingReduction+value);break;default:throw new ArgumentOutOfRangeException(nameof(effect));}}
    }
    public sealed class S4ZoneCharacterProposal
    {
        public S4ZoneState Zone;
        public ExpeditionState Character;
        public string LegacyClaimKey;
        public long LegacyClaimGeneration;
        public Guid LegacyClaimUid;
    }
    public static class S4ZoneArtifactRules
    {
        public static void Bind(ExpeditionState character,S4ZoneSettings settings)
        {if(character==null||settings==null)throw new ArgumentNullException();character.S4RuntimeZoneSettings=settings;}
        public static int ActivePlaces(ExpeditionState c)=>c.Items.Any(i=>i.Template==S4ZoneItems.Belt&&i.Slot==S4ZoneItems.BeltSlot&&i.H>0)?2+S2Skills.Level(c.ArtifactSearchXp)/25:0;
        // UID выбирает неизменяемый профиль. Charge живёт только в реальной вещи; metadata не дублирует его.
        public static S4ArtifactMetadata Profile(Guid uid,Guid bornEvent)
        {
            uint roll=S4ZoneEventRules.Seed(uid,"rarity");return new S4ArtifactMetadata{ItemUid=uid,BornEvent=bornEvent,Effect=(S4ArtifactEffect)(roll%4),BenefitFraction=roll%100<70?.10f:roll%100<95?.15f:.20f,RadiationPerSecond=.01f*(1+roll%4)};
        }
        public static S4ArtifactBenefits Benefits(ExpeditionState c,float activeSeconds=0)
        {
            var b=new S4ArtifactBenefits();int capacity=ActivePlaces(c);
            foreach(var i in c.Items.Where(i=>i.Template==S1ItemTemplate.Artifact&&i.ChargeSeconds>0&&S4ZoneItems.ActiveSlot(i.Slot)&&(int)i.Slot-14<capacity))
            {var belt=c.Items.SingleOrDefault(p=>p.Id==i.ParentId&&p.Template==S4ZoneItems.Belt&&p.Slot==S4ZoneItems.BeltSlot);if(belt==null)continue;var profile=Profile(i.Id,Guid.Empty);b.Add(profile.Effect,profile.BenefitFraction*(c.S4RuntimeZoneSettings?.ArtifactBenefitScale??1)*(activeSeconds>0?Math.Min(1,i.ChargeSeconds/activeSeconds):1));}
            return b;
        }
        public static float RadiationRate(ExpeditionState c,float seconds=0)
        {
            float rate=0;foreach(var i in c.Items.Where(i=>i.Template==S1ItemTemplate.Artifact&&i.ChargeSeconds>0))
            {if(i.Slot==S1ItemSlot.Attachment&&c.Items.Any(p=>p.Id==i.ParentId&&p.Template==S1ItemTemplate.ArtifactCase))continue;rate+=Profile(i.Id,Guid.Empty).RadiationPerSecond*(c.S4RuntimeZoneSettings?.ArtifactRadiationScale??1)*(seconds>0&&IsActive(c,i)?Math.Min(1,i.ChargeSeconds/seconds):1);}return rate;
        }
        public static bool IsActive(ExpeditionState c,S1InventoryItem item)=>item.Template==S1ItemTemplate.Artifact&&item.ChargeSeconds>0&&S4ZoneItems.ActiveSlot(item.Slot)&&(int)item.Slot-14<ActivePlaces(c)&&c.Items.Any(b=>b.Id==item.ParentId&&b.Template==S4ZoneItems.Belt&&b.Slot==S4ZoneItems.BeltSlot&&b.H>0);
        // Authored residual10%; existing quote stamp already binds UID/H/M/ChargeSeconds.
        public static decimal PriceFactor(float chargeSeconds)
        {S4ZoneState.Range(chargeSeconds,0,36000);return .1m+.9m*(decimal)chargeSeconds/36000m;}
        // Только полный durable custody scan, включая offline/corpse/storage/auction; не online list.
        public static S4ZoneState PruneMetadata(S4ZoneState current,System.Collections.Generic.ISet<Guid> liveArtifactUids,System.Collections.Generic.ISet<Guid> currentBodyUids)
        {
            current.Validate();if(liveArtifactUids==null||currentBodyUids==null||current.Fields.SelectMany(f=>f.Items).Any(i=>!liveArtifactUids.Contains(i.Item.Id)))throw new InvalidOperationException("S4_ZONE_CUSTODY_SCAN_REQUIRED");var z=current.Copy();
            foreach(var uid in z.Artifacts.Keys.Where(id=>!liveArtifactUids.Contains(id)).ToArray())z.Artifacts.Remove(uid);foreach(var uid in z.Bodies.Keys.Where(id=>!currentBodyUids.Contains(id)).ToArray())z.Bodies.Remove(uid);z.Validate();return z;
        }
        public static S4ZoneCharacterProposal Pickup(S4ZoneState current,ExpeditionState character,Guid uid,S4ZonePoint authoritativePosition,bool lineOfSight)
        {
            current.Validate();character.Validate();RequireConscious(character);authoritativePosition.Validate();var z=current.Copy();var c=character.Copy();
            var field=z.Fields.SingleOrDefault(f=>f.Items.Any(i=>i.Item.Id==uid))??throw new InvalidOperationException("S4_FIELD_ITEM_GONE");var item=field.Items.Single(i=>i.Item.Id==uid);
            if(!item.Revealed||!lineOfSight||authoritativePosition.Distance(item.Position)>3)throw new InvalidOperationException("S4_ARTIFACT_NOT_REACHABLE");
            c.RequireAdditionAllowed();c.S4ReceiveArtifact(item.Item);c.RequireAdditionAllowed();field.Items.Remove(item);c.Validate();z.Validate();
            return new S4ZoneCharacterProposal{Zone=z,Character=c,LegacyClaimKey=item.LegacyResourceKey,LegacyClaimGeneration=item.LegacyResourceGeneration,LegacyClaimUid=item.Item.Id};
        }
        public static ExpeditionState Mount(ExpeditionState current,Guid artifactUid,Guid parentUid,int activeIndex)
        {
            current.Validate();RequireConscious(current);var c=current.Copy();var artifact=c.Items.SingleOrDefault(i=>i.Id==artifactUid&&i.Template==S1ItemTemplate.Artifact)??throw new InvalidOperationException("S4_ARTIFACT_MISSING");
            if(c.Craft!=null&&c.Craft.IngredientId==artifactUid)throw new InvalidOperationException("S4_ARTIFACT_RESERVED");
            if(parentUid==Guid.Empty){artifact.ParentId=Guid.Empty;artifact.Slot=S1ItemSlot.Storage;}
            else
            {
                var parent=c.Items.SingleOrDefault(i=>i.Id==parentUid)??throw new InvalidOperationException("S4_MOUNT_MISSING");
                if(parent.Template==S1ItemTemplate.ArtifactCase){if(c.Items.Any(i=>i.Id!=artifactUid&&i.ParentId==parentUid))throw new InvalidOperationException("S4_CASE_FULL");artifact.ParentId=parentUid;artifact.Slot=S1ItemSlot.Attachment;}
                else {if(parent.Template!=S4ZoneItems.Belt||parent.Slot!=S4ZoneItems.BeltSlot||activeIndex<0||activeIndex>=ActivePlaces(c)||artifact.ChargeSeconds<=0)throw new InvalidOperationException("S4_ARTIFACT_ACTIVE_PLACE");var slot=(S1ItemSlot)(14+activeIndex);if(c.Items.Any(i=>i.Id!=artifactUid&&i.Slot==slot))throw new InvalidOperationException("S4_ARTIFACT_ACTIVE_OCCUPIED");artifact.ParentId=parentUid;artifact.Slot=slot;}
            }
            c.Validate();return c;
        }
        public static ExpeditionState EquipBelt(ExpeditionState current,Guid uid,bool equip=true)
        {
            current.Validate();RequireConscious(current);var c=current.Copy();var belt=c.Items.SingleOrDefault(i=>i.Id==uid&&i.Template==S4ZoneItems.Belt)??throw new InvalidOperationException("S4_BELT_MISSING");if(belt.ParentId!=Guid.Empty||(equip&&belt.H<=0)||c.Craft!=null)throw new InvalidOperationException("S4_BELT_UNAVAILABLE");
            foreach(var old in c.Items.Where(i=>i.Template==S4ZoneItems.Belt&&i.Slot==S4ZoneItems.BeltSlot))old.Slot=S1ItemSlot.Storage;
            foreach(var item in c.Items.Where(i=>S4ZoneItems.ActiveSlot(i.Slot))){item.Slot=S1ItemSlot.Storage;item.ParentId=Guid.Empty;}
            belt.Slot=equip?S4ZoneItems.BeltSlot:S1ItemSlot.Storage;c.Validate();return c;
        }
        public static ExpeditionState EquipProtection(ExpeditionState current,Guid uid,bool equip)
        {
            current.Validate();RequireConscious(current);var c=current.Copy();var item=c.Items.SingleOrDefault(i=>i.Id==uid&&(i.Template==S4ZoneItems.EmissionProtection||i.Template==S4ZoneItems.PsiProtection))??throw new InvalidOperationException("S4_PROTECTION_ITEM_MISSING");
            if(item.ParentId!=Guid.Empty||(equip&&item.H<=0)||c.Craft!=null)throw new InvalidOperationException("S4_PROTECTION_ITEM_UNAVAILABLE");var slot=item.Template==S4ZoneItems.EmissionProtection?S1ItemSlot.Armor:S1ItemSlot.Headgear;
            if(equip&&c.Items.Any(i=>i.Id!=uid&&i.Slot==slot))throw new InvalidOperationException("S4_PROTECTION_SLOT_OCCUPIED");item.Slot=equip?slot:S1ItemSlot.Storage;c.Validate();return c;
        }
        public static S4ZoneCharacterProposal Medicine(S4ZoneState current,ExpeditionState character,Guid uid,bool psi)
        {
            current.Validate();character.Validate();RequireConscious(character);var z=current.Copy();var c=character.Copy();var body=Body(z,c);
            var item=c.Items.SingleOrDefault(i=>i.Id==uid&&i.Template==(psi?S4ZoneItems.PsiMedicine:S4ZoneItems.RadiationMedicine));
            if(item==null||c.HandsId!=uid||item.ParentId!=Guid.Empty||c.Craft!=null||psi&&body.PsiMedicineSeconds>0||!psi&&body.RadiationMedicineSeconds>0|| (psi?c.Vitals.Psi:c.Vitals.Radiation)<=0)throw new InvalidOperationException("S4_MEDICINE_UNAVAILABLE");
            c.ConsumeS2(uid,1);if(psi){body.PsiMedicineSeconds=z.LiveSettings.MedicineSeconds;body.PsiMedicineRate=z.LiveSettings.MedicineDose/z.LiveSettings.MedicineSeconds;}else{body.RadiationMedicineSeconds=z.LiveSettings.MedicineSeconds;body.RadiationMedicineRate=z.LiveSettings.MedicineDose/z.LiveSettings.MedicineSeconds;}c.Validate();z.Validate();return new S4ZoneCharacterProposal{Zone=z,Character=c};
        }
        public static S4ZoneState Detector(S4ZoneState current,ExpeditionState character,bool active,bool boltOffhand,Guid offhandUid)
        {
            current.Validate();character.Validate();RequireConscious(character);var z=current.Copy();var b=Body(z,character);
            if(active&&(character.HandsId!=character.DetectorId||character.DetectorId==Guid.Empty||character.DetectorChargeSeconds<=0))throw new InvalidOperationException("S4_DETECTOR_HAND_OR_POWER");
            // В текущем каталоге совместим нож. Двуручные Rifle/M700 не выдаём за одноручные.
            if(offhandUid!=Guid.Empty&&(boltOffhand||!character.Items.Any(i=>i.Id==offhandUid&&i.Template==S1ItemTemplate.Knife&&i.H>0&&i.ParentId==Guid.Empty&&(i.Slot==S1ItemSlot.Storage||i.Slot==S1ItemSlot.Sheath))))throw new InvalidOperationException("S4_DETECTOR_OFFHAND");
            b.DetectorActive=active;b.BoltOffhand=active&&boltOffhand;b.OffhandUid=active?offhandUid:Guid.Empty;if(active)b.RechargeBatteryUid=Guid.Empty;z.Validate();return z;
        }
        public static S4ZoneState BeginBatteryRecharge(S4ZoneState current,ExpeditionState character,Guid batteryUid,S4ZonePoint position,bool poweredStationInReach)
        {
            current.Validate();character.Validate();RequireConscious(character);position.Validate();var z=current.Copy();var b=Body(z,character);
            var battery=character.Items.SingleOrDefault(i=>i.Id==batteryUid&&i.Template==S1ItemTemplate.Battery&&i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Hands);
            if(!poweredStationInReach||battery==null||battery.ChargeSeconds>=3600)throw new InvalidOperationException("S4_CHARGER_UNAVAILABLE");b.DetectorActive=false;b.RechargeBatteryUid=batteryUid;b.RechargePosition=position.Copy();z.Validate();return z;
        }
        public static S4ZoneBody Body(S4ZoneState zone,ExpeditionState c)
        {
            if(!zone.Bodies.TryGetValue(c.BodyId,out var b)){b=new S4ZoneBody{BodyId=c.BodyId,CharacterId=c.CharacterId,LastTickMilliseconds=zone.RunningMilliseconds};zone.Bodies.Add(c.BodyId,b);}if(b.CharacterId!=c.CharacterId)throw new InvalidOperationException("S4_BODY_OWNER");return b;
        }
        public static void RequireConscious(ExpeditionState c){if(c.Vitals.Life!=S2LifeState.Conscious||c.Vitals.Sleeping)throw new InvalidOperationException("S4_BODY_CANNOT_ACT");}
    }
    public sealed partial class ExpeditionState
    {
        // Этот коэффициент читается основным CarryLimitGrams после объединения catalog-additions.json.
        [NonSerialized] internal S4ZoneSettings S4RuntimeZoneSettings;
        public float S4ArtifactCarryFraction=>S4ZoneArtifactRules.Benefits(this).CarryWeight;
        internal void S4ReceiveArtifact(S3StorageItem source)
        {
            if(source==null||source.Template!=S1ItemTemplate.Artifact||source.Id==Guid.Empty||items.Any(i=>i.Id==source.Id))throw new InvalidOperationException("S4_ARTIFACT_TRANSFER_UID");
            var item=source.ToItem();item.ParentId=Guid.Empty;item.Slot=S1ItemSlot.Storage;items.Add(item);
        }
    }
}
