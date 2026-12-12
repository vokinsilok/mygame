using System;
using System.Linq;
namespace DevGame.S1
{
    public static class S2CombatCatalog
    {
        public const float HelmetResistance=15,VestResistance=30,BackfaceFraction=.12f,ArmorWearPerDamage=.2f;
        public const float FistDamage=12,FistRange=1.25f,FistCooldown=.65f,FistStamina=4,FistArmorFactor=.35f;
        public const float KnifeDamage=30,KnifeRange=2,KnifeCooldown=.8f,KnifeWear=1,RifleWear=.05f,MagazineWear=.02f;
        public static int Price(S1ItemTemplate type){switch(type){case S1ItemTemplate.ArmorVest:return 250;case S1ItemTemplate.Helmet:return 120;default:throw new InvalidOperationException("Нет такого снаряжения");}}
        public static S1ItemSlot EquipmentSlot(S1ItemTemplate type)
        {
            switch(type){case S1ItemTemplate.ArtifactBelt:return S1ItemSlot.ArtifactBelt;case S1ItemTemplate.EmissionProtection:return S1ItemSlot.Armor;case S1ItemTemplate.PsiProtection:return S1ItemSlot.Headgear;case S1ItemTemplate.ArmorVest:return S1ItemSlot.Armor;case S1ItemTemplate.Helmet:return S1ItemSlot.Headgear;case S1ItemTemplate.Backpack:return S1ItemSlot.Backpack;case S1ItemTemplate.Torso:return S1ItemSlot.Torso;case S1ItemTemplate.Pants:return S1ItemSlot.Pants;case S1ItemTemplate.Boots:return S1ItemSlot.Boots;case S1ItemTemplate.S9:case S1ItemTemplate.P9:case S1ItemTemplate.M700:case S1ItemTemplate.Rifle:return S1ItemSlot.Weapon;case S1ItemTemplate.Knife:return S1ItemSlot.Sheath;case S1ItemTemplate.ArtifactCase:return S1ItemSlot.CaseMount;default:throw new InvalidOperationException("Для этой вещи нет слота экипировки");}
        }
    }
    public static partial class S2Rules
    {
        public static ExpeditionState ProposeEquip(ExpeditionState current,Guid uid,bool equip)
        {
            current.Validate();var zoneItem=current.Items.SingleOrDefault(i=>i.Id==uid);
            if(zoneItem?.Template==S1ItemTemplate.ArtifactBelt)return S4ZoneArtifactRules.EquipBelt(current,uid,equip);
            if(zoneItem?.Template==S1ItemTemplate.EmissionProtection||zoneItem?.Template==S1ItemTemplate.PsiProtection)return S4ZoneArtifactRules.EquipProtection(current,uid,equip);
            var n=Edit(current);var item=Item(n,uid);Free(n,uid);if(item.ParentId!=Guid.Empty)throw new InvalidOperationException("Нельзя экипировать вложенную вещь");var slot=S2CombatCatalog.EquipmentSlot(item.Template);
            if(equip)
            {if(item.Slot==slot)throw new InvalidOperationException("Вещь уже экипирована");if(item.H<=0)throw new InvalidOperationException("Разрушенное снаряжение недоступно");if(n.Items.Any(i=>i.Id!=uid&&i.Slot==slot))throw new InvalidOperationException("Слот занят; сначала снимите прежнюю вещь");item.Slot=slot;}
            else{if(item.Slot!=slot&&item.Slot!=S1ItemSlot.Hands)throw new InvalidOperationException("Вещь не экипирована");item.Slot=S1ItemSlot.Storage;}
            // Снятие рюкзака может создать перевес; уже имеющиеся вещи сохраняются, INV-003.
            return Done(n);
        }
        public static ExpeditionState ProposeArmorPurchase(ExpeditionState current,S1ItemTemplate type,Guid resultUid)
        {var n=Edit(current);int price=S2CombatCatalog.Price(type);if(n.Money<price)throw new InvalidOperationException("Недостаточно денег");n.RequireAdditionAllowed();n.AddS2(type,resultUid,1,"ordinary");n.RequireAdditionAllowed();n.Money-=price;return Done(n);}
        public static ExpeditionState ProposeBallisticHit(ExpeditionState current,S2BodyPart part,float damage,float penetration,float cosIncidence,out string message)
        {
            S2Vitals.Range(damage,0,500);S2Vitals.Range(penetration,0,1000);S2Vitals.Range(cosIncidence,0,1);S2Vitals.Maximum(part);current.Validate();
            var armor=current.Items.FirstOrDefault(i=>i.H>0&&(part==S2BodyPart.Head?i.Template==S1ItemTemplate.Helmet&&i.Slot==S1ItemSlot.Headgear:(part==S2BodyPart.Chest||part==S2BodyPart.Abdomen)&&i.Template==S1ItemTemplate.ArmorVest&&i.Slot==S1ItemSlot.Armor));
            float hp=damage,shock=0;bool penetrated=true;
            if(armor!=null)
            {
                float q=armor.M>0?armor.H/armor.M:0;float resistance=(armor.Template==S1ItemTemplate.Helmet?S2CombatCatalog.HelmetResistance:S2CombatCatalog.VestResistance)*(.5f+.5f*q)/Math.Max(cosIncidence,.25f);
                penetrated=penetration>resistance;
                // Остаточная энергия/урон после пробития; при остановке остаётся заброневая травма.
                hp=penetrated?damage*Math.Max(0,1-resistance/Math.Max(.001f,penetration)):damage*S2CombatCatalog.BackfaceFraction;
                shock=damage*(penetrated?.1f:.45f);
            }
            var n=ProposeDamage(current,part,hp,penetrated&&hp>0?(byte)1:(byte)0);
            if(!penetrated){byte bit=(byte)(1<<(int)part);n.Vitals.OpenWounds=(byte)((n.Vitals.OpenWounds&~bit)|(current.Vitals.OpenWounds&bit));n.Vitals.WoundExposureSeconds[(int)part]=current.Vitals.WoundExposureSeconds[(int)part];}
            if(armor!=null){var worn=Item(n,armor.Id);worn.H=Math.Max(0,worn.H-damage*S2CombatCatalog.ArmorWearPerDamage);n.Vitals.Shock=Math.Min(100,n.Vitals.Shock+shock);n.Vitals.Evaluate();}
            message=armor==null?"Пулевое ранение":penetrated?"Броня пробита; остаточный урон":"Пуля остановлена бронёй; заброневая травма";return Done(n);
        }
        public static ExpeditionState ProposeKnifeHit(ExpeditionState current,S2BodyPart part,out string message)
        {message="Ножевое ранение";return ProposeDamage(current,part,S2CombatCatalog.KnifeDamage,1);}
        public static ExpeditionState ProposeFistHit(ExpeditionState current,S2BodyPart part,out string message)
        {
            current.Validate();
            bool covered=current.Items.Any(i=>i.H>0&&(part==S2BodyPart.Head?i.Template==S1ItemTemplate.Helmet&&i.Slot==S1ItemSlot.Headgear:
                (part==S2BodyPart.Chest||part==S2BodyPart.Abdomen)&&i.Template==S1ItemTemplate.ArmorVest&&i.Slot==S1ItemSlot.Armor));
            var next=ProposeDamage(current,part,S2CombatCatalog.FistDamage*(covered?S2CombatCatalog.FistArmorFactor:1),0);
            // Ушиб не создаёт новую открытую рану, но сохраняет уже существовавшую.
            next.Vitals.OpenWounds=current.Vitals.OpenWounds;
            next.Vitals.WoundExposureSeconds=(float[])current.Vitals.WoundExposureSeconds.Clone();
            message=covered?"Удар кулаком смягчён защитой":"Удар кулаком";return Done(next);
        }
        public static ExpeditionState ProposeFistCost(ExpeditionState current)
        {
            var next=Edit(current,false);
            if(next.HandsId!=Guid.Empty||next.Vitals.Life!=S2LifeState.Conscious||next.Vitals.Sleeping||next.Vitals.Stamina<S2CombatCatalog.FistStamina)
                throw new InvalidOperationException("Для удара нужны свободные руки и выносливость");
            next.Vitals.Stamina-=S2CombatCatalog.FistStamina;return Done(next);
        }
        public static ExpeditionState ProposeWeaponWear(ExpeditionState current,Guid weaponUid)
        {
            var n=Edit(current,false);var item=Item(n,weaponUid);if(n.HandsId!=weaponUid||item.H<=0)throw new InvalidOperationException("Нужно исправное оружие в руках");
            if(item.Template==S1ItemTemplate.Knife)item.H=Math.Max(0,item.H-S2CombatCatalog.KnifeWear);
            else if(S3WeaponCatalog.IsFirearm(item.Template)){item.H=Math.Max(0,item.H-S2CombatCatalog.RifleWear);var mag=n.Items.FirstOrDefault(i=>i.Template==S3WeaponCatalog.MagazineTemplate(item.Template)&&i.ParentId==weaponUid);if(mag!=null)mag.H=Math.Max(0,mag.H-S2CombatCatalog.MagazineWear);}
            else throw new InvalidOperationException("Это не оружие");return Done(n);
        }
    }
}
