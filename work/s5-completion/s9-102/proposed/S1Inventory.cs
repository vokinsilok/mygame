using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.S1
{
    public enum S1ItemTemplate : byte { Rifle=1, Magazine, Ammo, Torso, Pants, Boots, Backpack, Knife, Food, Water, Bandage, Medkit, Detector, Battery, ArtifactCase, Artifact, Cloth, RepairKit, Metal, Saline, Sedative, Splint, Painkiller, Antiseptic, Enterosorbent, Antibiotic, Radio, ArmorVest, Helmet, M700, M700FixedMagazine, Ammo308, P9=33, P9Magazine=34, Ammo9x19=35, S9=36, S9Magazine=37,
        ZoneDogTail=64, ZoneFleshEye=65, ZoneBoarTusk=66, ZoneTushkanoHide=67, ZoneRatGland=68, ZoneSnorkFoot=69, ZoneBloodsuckerGland=70, ZonePsyDogFang=71,
        ZoneBayunEar=72, ZoneElkAntler=73, ZoneZombifiedTissue=74, ZoneBurerHand=75, ZoneControllerCortex=76, ZonePoltergeistCore=77, ZoneChimeraClaw=78, ZoneGiantTissue=79,
        ArtifactBelt=80, RadiationMedicine=81, PsiMedicine=82, EmissionProtection=83, PsiProtection=84 }
    public enum S1ItemSlot : byte { Storage, Weapon, Torso, Pants, Boots, Backpack, Sheath, CaseMount, Attachment, Hands, Armor, Headgear, Chamber, ArtifactBelt=13, Artifact1=14, Artifact2=15, Artifact3=16, Artifact4=17, Artifact5=18, Artifact6=19 }
    public sealed class S1InventoryItem
    {
        public Guid Id { get; internal set; }
        public S1ItemTemplate Template { get; internal set; }
        public int Quantity { get; internal set; }
        public S1ItemSlot Slot { get; internal set; }
        public Guid ParentId { get; internal set; }
        public string Origin { get; internal set; }
        public float ChargeSeconds { get; internal set; }
        public bool Contaminated { get; internal set; }
        public S3BoltState BoltState { get; internal set; }
        public S3ChamberState ChamberState { get; internal set; }
        public int WaterMl { get; internal set; }
        public float H { get; internal set; }=100;
        public float M { get; internal set; }=100;
        internal S1InventoryItem Copy() => (S1InventoryItem)MemberwiseClone();
    }

    // Масса пустых предметов/единицы, г; патрон целиком11г, не только пуля3,4г BAL-031.
    public static class S1InventoryCatalog
    {
        public const int BaseCapacityGrams=25000, BackpackBonusGrams=20000, MagazineCapacity=30;
        public const float BatteryCapacitySeconds=3600, ArtifactCapacitySeconds=36000, ZoneProtectionCapacitySeconds=180;
        // Только создание новой authored вещи; restore/transfer берут фактический ChargeSeconds.
        public static float InitialChargeSeconds(S1ItemTemplate type)=>type==S1ItemTemplate.EmissionProtection||type==S1ItemTemplate.PsiProtection?ZoneProtectionCapacitySeconds:type==S1ItemTemplate.Battery?BatteryCapacitySeconds:type==S1ItemTemplate.Artifact?ArtifactCapacitySeconds:0;
        public static bool IsZoneEquipment(S1ItemTemplate type)=>type==S1ItemTemplate.ArtifactBelt||type==S1ItemTemplate.RadiationMedicine||type==S1ItemTemplate.PsiMedicine||type==S1ItemTemplate.EmissionProtection||type==S1ItemTemplate.PsiProtection;
        public static string ZoneEquipmentName(S1ItemTemplate type)
        {
            switch(type)
            {
                case S1ItemTemplate.ArtifactBelt:return "Пояс артефактов";
                case S1ItemTemplate.RadiationMedicine:return "Противорадиационный препарат";
                case S1ItemTemplate.PsiMedicine:return "Пси-препарат";
                case S1ItemTemplate.EmissionProtection:return "Защитный костюм выброса";
                case S1ItemTemplate.PsiProtection:return "Пси-защитный шлем";
                default:throw new InvalidDataException("S4_ZONE_EQUIPMENT_TEMPLATE");
            }
        }
        public static int UnitGrams(S1ItemTemplate type)
        {
            if(Zone.ZonePartCatalog.TryGet(type,out var zonePart))return zonePart.UnitGrams;
            switch(type)
            {
                case S1ItemTemplate.ArtifactBelt:return 450;
                case S1ItemTemplate.RadiationMedicine:case S1ItemTemplate.PsiMedicine:return 50;
                case S1ItemTemplate.EmissionProtection:return 6500;case S1ItemTemplate.PsiProtection:return 1500;
                case S1ItemTemplate.ArmorVest:return 6000;case S1ItemTemplate.Helmet:return 1200;case S1ItemTemplate.Radio:return 800;case S1ItemTemplate.Saline:return 600;case S1ItemTemplate.Splint:return 250;case S1ItemTemplate.Sedative:case S1ItemTemplate.Painkiller:case S1ItemTemplate.Antiseptic:case S1ItemTemplate.Enterosorbent:case S1ItemTemplate.Antibiotic:return 50;
                case S1ItemTemplate.Cloth:return 100;case S1ItemTemplate.RepairKit:return 500;case S1ItemTemplate.Metal:return 200;
                case S1ItemTemplate.M700:return S3WeaponCatalog.M700Grams; case S1ItemTemplate.M700FixedMagazine:return 0; case S1ItemTemplate.Ammo308:return S3WeaponCatalog.Ammo308Grams;
                case S1ItemTemplate.S9:return 2600;case S1ItemTemplate.S9Magazine:return 140;
                case S1ItemTemplate.P9:return 800;case S1ItemTemplate.P9Magazine:return 90;case S1ItemTemplate.Ammo9x19:return 12;
                case S1ItemTemplate.Rifle:return 3000; case S1ItemTemplate.Magazine:return 250;
                case S1ItemTemplate.Ammo:return 11; case S1ItemTemplate.Torso:return 700;
                case S1ItemTemplate.Pants:return 650; case S1ItemTemplate.Boots:return 1200;
                case S1ItemTemplate.Backpack:return 1000; case S1ItemTemplate.Knife:return 350;
                case S1ItemTemplate.Food:return 400; case S1ItemTemplate.Water:return 1100;
                case S1ItemTemplate.Bandage:return 50; case S1ItemTemplate.Medkit:return 300;
                case S1ItemTemplate.Detector:return 500; case S1ItemTemplate.Battery:return 150;
                case S1ItemTemplate.ArtifactCase:return 600; case S1ItemTemplate.Artifact:return 1000;
                default:throw new InvalidDataException("S1_ITEM_TEMPLATE");
            }
        }
        public static int StackLimit(S1ItemTemplate type) => Zone.ZonePartCatalog.TryGet(type,out var zonePart) ? zonePart.StackLimit : type==S1ItemTemplate.Radio ? 1 : type==S1ItemTemplate.Cloth||type==S1ItemTemplate.Metal ? 20 : S3WeaponCatalog.IsAmmo(type) ? 60 :
            type==S1ItemTemplate.RadiationMedicine||type==S1ItemTemplate.PsiMedicine||type==S1ItemTemplate.Saline||type==S1ItemTemplate.Sedative||type==S1ItemTemplate.Splint||type==S1ItemTemplate.Painkiller||type==S1ItemTemplate.Antiseptic||type==S1ItemTemplate.Enterosorbent||type==S1ItemTemplate.Antibiotic|| type==S1ItemTemplate.Food || type==S1ItemTemplate.Water || type==S1ItemTemplate.Bandage || type==S1ItemTemplate.Medkit ? 5 : 1;
        public static Guid DeterministicId(Guid characterId,string role)
        {
            using(var hash=SHA256.Create())
            {
                var bytes=hash.ComputeHash(Encoding.UTF8.GetBytes("devgame-s1-inventory-v2:"+characterId.ToString("D")+":"+role));
                var id=new byte[16]; Array.Copy(bytes,id,16); return new Guid(id);
            }
        }
    }

    public sealed partial class ExpeditionState
    {
        private List<S1InventoryItem> items=new List<S1InventoryItem>();
        public IReadOnlyList<S1InventoryItem> Items => items.AsReadOnly();
        public Guid RifleId => items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Rifle&&(i.Slot==S1ItemSlot.Weapon||i.Slot==S1ItemSlot.Hands))?.Id??Guid.Empty;
        public Guid DetectorId => items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Detector)?.Id??Guid.Empty;
        public Guid ArtifactId => items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Artifact)?.Id ?? Guid.Empty;
        public int Ammunition => items.Where(i=>i.Template==S1ItemTemplate.Ammo).Sum(i=>i.Quantity);
        public int LoadedAmmo => LoadedMagazine()==null?0:AmmoFor(LoadedMagazine()).Quantity;
        public int SpareAmmo => Ammunition-LoadedAmmo-items.Where(i=>i.Template==S1ItemTemplate.Ammo&&i.Slot==S1ItemSlot.Chamber).Sum(i=>i.Quantity);
        public int LooseAmmo => items.Where(i=>i.Template==S1ItemTemplate.Ammo && i.ParentId==Guid.Empty).Sum(i=>i.Quantity);
        public float DetectorChargeSeconds => items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Battery&&i.ParentId==DetectorId)?.ChargeSeconds??0;
        public int WeightGrams => items.Sum(i=>checked(i.Template==S1ItemTemplate.Water?100*i.Quantity+i.WaterMl:S1InventoryCatalog.UnitGrams(i.Template)*i.Quantity));
        public int CarryLimitGrams => checked((int)Math.Floor((S1InventoryCatalog.BaseCapacityGrams+(items.Any(i=>i.Template==S1ItemTemplate.Backpack && i.Slot==S1ItemSlot.Backpack)?S1InventoryCatalog.BackpackBonusGrams:0)+StrengthCarryBonusGrams)*(1+S4ArtifactCarryFraction)));
        public bool Overweight => WeightGrams>CarryLimitGrams;
        private S1InventoryItem One(S1ItemTemplate type) => items.First(i=>i.Template==type);
        private S1InventoryItem LoadedMagazine() => RifleId==Guid.Empty?null:items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Magazine && i.ParentId==RifleId);
        private S1InventoryItem AmmoFor(S1InventoryItem magazine) => items.Single(i=>i.Template==S3WeaponCatalog.MagazineAmmunition(magazine.Template) && i.ParentId==magazine.Id);
        private S1InventoryItem Make(S1ItemTemplate template,string role,int count=1,S1ItemSlot slot=S1ItemSlot.Storage,Guid parent=default,Guid id=default)
        {
            var item=new S1InventoryItem {Id=id==Guid.Empty?S1InventoryCatalog.DeterministicId(BodyId==Guid.Empty?CharacterId:BodyId,role):id,Template=template,Quantity=count,Slot=slot,ParentId=parent,Origin="ordinary",WaterMl=template==S1ItemTemplate.Water?count*1000:0,ChargeSeconds=S1InventoryCatalog.InitialChargeSeconds(template)};
            items.Add(item); return item;
        }
        private void Populate(Guid rifle,Guid detector,Guid artifact,int rounds)
        {
            var weapon=Make(S1ItemTemplate.Rifle,"rifle",slot:S1ItemSlot.Weapon,id:rifle);
            var first=Make(S1ItemTemplate.Magazine,"magazine-1",slot:S1ItemSlot.Attachment,parent:weapon.Id);
            var second=Make(S1ItemTemplate.Magazine,"magazine-2");
            Make(S1ItemTemplate.Ammo,"magazine-ammo-1",Math.Min(rounds,30),S1ItemSlot.Attachment,first.Id);
            Make(S1ItemTemplate.Ammo,"magazine-ammo-2",Math.Min(Math.Max(rounds-30,0),30),S1ItemSlot.Attachment,second.Id);
            int loose=Math.Max(0,rounds-60), index=0;
            while(loose>0) {int count=Math.Min(60,loose);Make(S1ItemTemplate.Ammo,"migration-loose-"+index++,count);loose-=count;}
            Make(S1ItemTemplate.Torso,"torso",slot:S1ItemSlot.Torso); Make(S1ItemTemplate.Pants,"pants",slot:S1ItemSlot.Pants);
            Make(S1ItemTemplate.Boots,"boots",slot:S1ItemSlot.Boots); Make(S1ItemTemplate.Backpack,"backpack",slot:S1ItemSlot.Backpack);
            Make(S1ItemTemplate.Knife,"knife",slot:S1ItemSlot.Sheath); Make(S1ItemTemplate.Food,"food");Make(S1ItemTemplate.Water,"water");
            Make(S1ItemTemplate.Bandage,"bandages",2);Make(S1ItemTemplate.Medkit,"medkit");
            var device=Make(S1ItemTemplate.Detector,"detector",id:detector);
            Make(S1ItemTemplate.Battery,"battery",slot:S1ItemSlot.Attachment,parent:device.Id);
            if(Quest>0 || artifact!=Guid.Empty) AddCase();
            if(artifact!=Guid.Empty) Make(S1ItemTemplate.Artifact,"artifact",slot:S1ItemSlot.Attachment,parent:One(S1ItemTemplate.ArtifactCase).Id,id:artifact);
        }
        internal void AddCase()
        {
            if(!items.Any(i=>i.Template==S1ItemTemplate.ArtifactCase))
                Make(S1ItemTemplate.ArtifactCase,"quest-case",slot:S1ItemSlot.CaseMount);
        }
        internal void AddStashAmmo() => Make(S1ItemTemplate.Ammo,"stash-ammo",12);
        internal void AddArtifact(Guid sourceId) => Make(S1ItemTemplate.Artifact,"artifact",slot:S1ItemSlot.Attachment,parent:One(S1ItemTemplate.ArtifactCase).Id,id:sourceId);
        internal void RemoveArtifact(){Guid id=ArtifactId;items.RemoveAll(i=>i.Id==id);}
        internal void FireLoadedRound()
        {
            var gun=HeldFirearm;
            if(gun==null||!S3WeaponCatalog.IsSelfLoading(gun.Template)||gun.H<=0)throw new InvalidOperationException("Возьмите исправное самозарядное оружие в руки");
            var chamber=FirearmChamberAmmo(gun.Id);
            if(gun.BoltState!=S3BoltState.Closed||gun.ChamberState!=S3ChamberState.Live||chamber.Quantity!=1)
                throw new InvalidOperationException("Нет патрона в закрытом патроннике; передёрните затвор");
            chamber.Quantity=0;gun.ChamberState=S3ChamberState.Empty;
            var rounds=FirearmMagazineAmmo(gun.Id);
            if(rounds!=null&&rounds.Quantity>0){rounds.Quantity--;chamber.Quantity=1;chamber.Origin=rounds.Origin;chamber.H=rounds.H;chamber.M=rounds.M;gun.ChamberState=S3ChamberState.Live;}
            else if((gun.Template==S1ItemTemplate.P9||gun.Template==S1ItemTemplate.S9)&&rounds!=null)gun.BoltState=S3BoltState.Open;
        }
        public void SwapMagazine()
        {
            Validate();var gun=HeldFirearm;
            if(gun==null||!S3WeaponCatalog.IsSelfLoading(gun.Template)||gun.H<=0)throw new InvalidOperationException("Возьмите исправное самозарядное оружие в руки");
            var magazineType=S3WeaponCatalog.MagazineTemplate(gun.Template);var loaded=items.SingleOrDefault(i=>i.Template==magazineType&&i.ParentId==gun.Id);var spare=items.FirstOrDefault(i=>i.Template==magazineType && i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)??throw new InvalidOperationException("Нет запасного магазина");
            if(AmmoFor(spare).Quantity==0)throw new InvalidOperationException("Запасной магазин пуст");
            // The spare vacates one storage slot; the old magazine occupies that same slot.
            // No new node, implicit drop, or chamber mutation is involved.
            if(loaded!=null){loaded.ParentId=Guid.Empty;loaded.Slot=S1ItemSlot.Storage;}
            spare.ParentId=gun.Id;spare.Slot=S1ItemSlot.Attachment;
        }
        public void LoadSpareOneRound()
        {
            Validate();var type=HeldFirearm!=null&&S3WeaponCatalog.IsSelfLoading(HeldFirearm.Template)?S3WeaponCatalog.MagazineTemplate(HeldFirearm.Template):S1ItemTemplate.Magazine;var spare=items.FirstOrDefault(i=>i.Template==type&&i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)??throw new InvalidOperationException("Нет запасного магазина");var target=AmmoFor(spare);
            if(target.Quantity>=S3WeaponCatalog.MagazineCapacity(spare.Template))throw new InvalidOperationException("Запасной магазин полон");
            var source=items.FirstOrDefault(i=>i.Template==S3WeaponCatalog.MagazineAmmunition(spare.Template) && i.ParentId==Guid.Empty && i.Quantity>0 && (target.Quantity==0||i.Origin==target.Origin&&i.H==target.H&&i.M==target.M));
            if(source==null)throw new InvalidOperationException("Нет совместимых свободных патронов");
            if(target.Quantity==0){target.Origin=source.Origin;target.H=source.H;target.M=source.M;}
            source.Quantity--;target.Quantity++;if(source.Quantity==0)items.Remove(source);
        }
        public void ConsumeDetectorCharge(float seconds)
        {
            if(!Finite(seconds)||seconds<0)throw new ArgumentOutOfRangeException(nameof(seconds));
            var battery=items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Battery&&i.ParentId==DetectorId);if(battery==null)return;battery.ChargeSeconds=Math.Max(0,battery.ChargeSeconds-seconds);
        }
        internal void RequireAdditionAllowed()
        {if(Overweight)throw new InvalidOperationException("Превышен допустимый вес");}
    }
}
