using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace DevGame.S1
{
    public enum S3BoltState : byte { None, Closed, Open, Jammed }
    public enum S3ChamberState : byte { None, Empty, Live, Spent }
    // BAL-038: исходный игровой профиль, не паспорт реального образца.
    public sealed class S3AmmunitionProfile
    {
        public readonly float ProjectileGrams,ReferenceSpeed,Damage,Penetration,DragPerMetre;
        internal S3AmmunitionProfile(float grams,float speed,float damage,float penetration,float drag)
        {ProjectileGrams=grams;ReferenceSpeed=speed;Damage=damage;Penetration=penetration;DragPerMetre=drag;}
    }
    public sealed class S3WeaponProfile
    {
        public readonly S1ItemTemplate Weapon,Ammunition;
        public readonly S3AmmunitionProfile AmmunitionProfile;
        public readonly int Capacity;
        public readonly float MuzzleSpeed;
        public float ProjectileGrams=>AmmunitionProfile.ProjectileGrams;
        public float Damage=>AmmunitionProfile.Damage;
        public float Penetration=>AmmunitionProfile.Penetration;
        public float DragPerMetre=>AmmunitionProfile.DragPerMetre;
        public readonly float HipX,HipY,HipZ,AdsX,AdsY,AdsZ;
        internal S3WeaponProfile(S1ItemTemplate weapon,S1ItemTemplate ammunition,int capacity,float speed,S3AmmunitionProfile ammo,float x,float y,float z,float ax,float ay,float az)
        {Weapon=weapon;Ammunition=ammunition;Capacity=capacity;MuzzleSpeed=speed;AmmunitionProfile=ammo;HipX=x;HipY=y;HipZ=z;AdsX=ax;AdsY=ay;AdsZ=az;}
    }
    public static class S3WeaponCatalog
    {
        public const int ContentRevision=3, M700Capacity=5, M700Grams=4200, Ammo308Grams=24, M700Price=80000, Ammo308Price=80;
        public const float BoltSeconds=1.9f,LoadRoundSeconds=1.9f,MalfunctionClearSeconds=2.5f;
        public static readonly S3AmmunitionProfile Ammo545=new S3AmmunitionProfile(3.4f,750,55,30,.0006f);
        public static readonly S3AmmunitionProfile Ammo308=new S3AmmunitionProfile(9.7f,790,80,45,.0006f);
        public static readonly S3WeaponProfile K1=new S3WeaponProfile(S1ItemTemplate.Rifle,S1ItemTemplate.Ammo,30,750,Ammo545,.22f,-.205f,1.37f,.22f,-.205f,1.37f);
        // v4 camera-local Muzzle + shared ADS wrapper(-.16,+.087,-.24).
        public static readonly S3WeaponProfile M700=new S3WeaponProfile(S1ItemTemplate.M700,S1ItemTemplate.Ammo308,5,790,Ammo308,.16f,-.1394f,1.1573f,0,-.0524f,.9173f);
        // Fictional authored P9 tuning, not a real-world weapon passport.
        public const int P9Capacity=15,P9Price=12000,P9MagazinePrice=350,Ammo9Price=25;
        public static readonly S3AmmunitionProfile Ammo9=new S3AmmunitionProfile(7.5f,340,40,12,.0012f);
        public static readonly S3WeaponProfile P9=new S3WeaponProfile(S1ItemTemplate.P9,S1ItemTemplate.Ammo9x19,P9Capacity,340,Ammo9,.18f,-.18f,.47f,0,-.023f,.52f);
        // Original fictional compact S9; shared9x19 ballistics, longer barrel changes only muzzle speed.
        public const int S9Capacity=30,S9Price=18000,S9MagazinePrice=500;
        public static readonly S3WeaponProfile S9=new S3WeaponProfile(S1ItemTemplate.S9,S1ItemTemplate.Ammo9x19,S9Capacity,400,Ammo9,.18f,-.21f,.50f,0,-.045f,.57f);
        public const double MinimumFireIntervalSeconds=.12;
        public static double FireIntervalSeconds(S1ItemTemplate type)
        {if(!IsFirearm(type))throw new InvalidOperationException("Неизвестный образец оружия");return type==S1ItemTemplate.S9?MinimumFireIntervalSeconds:.22;}
        public static bool IsSelfLoading(S1ItemTemplate type)=>type==S1ItemTemplate.Rifle||type==S1ItemTemplate.P9||type==S1ItemTemplate.S9;
        public static bool IsFirearm(S1ItemTemplate type)=>IsSelfLoading(type)||type==S1ItemTemplate.M700;
        public static S1ItemTemplate MagazineTemplate(S1ItemTemplate weapon)=>weapon==S1ItemTemplate.Rifle?S1ItemTemplate.Magazine:weapon==S1ItemTemplate.P9?S1ItemTemplate.P9Magazine:weapon==S1ItemTemplate.S9?S1ItemTemplate.S9Magazine:weapon==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:throw new InvalidOperationException("Неизвестный образец оружия");
        public static S1ItemTemplate MagazineAmmunition(S1ItemTemplate magazine)=>magazine==S1ItemTemplate.Magazine?S1ItemTemplate.Ammo:magazine==S1ItemTemplate.P9Magazine||magazine==S1ItemTemplate.S9Magazine?S1ItemTemplate.Ammo9x19:magazine==S1ItemTemplate.M700FixedMagazine?S1ItemTemplate.Ammo308:throw new InvalidOperationException("Неизвестный магазин");
        public static int MagazineCapacity(S1ItemTemplate magazine)=>magazine==S1ItemTemplate.Magazine?30:magazine==S1ItemTemplate.P9Magazine?P9Capacity:magazine==S1ItemTemplate.S9Magazine?S9Capacity:magazine==S1ItemTemplate.M700FixedMagazine?M700Capacity:throw new InvalidOperationException("Неизвестный магазин");
        public static bool IsAmmo(S1ItemTemplate type)=>type==S1ItemTemplate.Ammo||type==S1ItemTemplate.Ammo308||type==S1ItemTemplate.Ammo9x19;
        public static S3WeaponProfile Profile(S1ItemTemplate type)=>type==S1ItemTemplate.M700?M700:type==S1ItemTemplate.Rifle?K1:type==S1ItemTemplate.P9?P9:type==S1ItemTemplate.S9?S9:throw new InvalidOperationException("В руках нет огнестрельного оружия");
        public static string ChamberLabel(S3ChamberState state)=>state==S3ChamberState.Live?"патрон":state==S3ChamberState.Spent?"гильза":state==S3ChamberState.Empty?"пусто":"—";
        public static string Name(S1ItemTemplate type)=>type==S1ItemTemplate.M700?"Винтовка M700":type==S1ItemTemplate.M700FixedMagazine?"Несъёмный магазин M700":type==S1ItemTemplate.Ammo308?"Патроны .308":type==S1ItemTemplate.P9?"Пистолет P9":type==S1ItemTemplate.P9Magazine?"Магазин P9":type==S1ItemTemplate.Ammo9x19?"Патроны 9×19":type==S1ItemTemplate.S9?"ПП S9":type==S1ItemTemplate.S9Magazine?"Магазин S9":"";
    }
    // BAL: игровые углы, не паспорт реального оружия. Камера не возвращается сама.
    public static class S5WeaponRecoil
    {
        public static float Degrees(S1ItemTemplate weapon, byte stance, int grams, int capacityGrams, float h, float m, float armInstability)
        {
            if(!S3WeaponCatalog.IsFirearm(weapon)||stance>2||grams<0||capacityGrams<=0||
                !float.IsFinite(h)||!float.IsFinite(m)||!float.IsFinite(armInstability)||h<=0||m<=0)return 0;
            float baseline=weapon==S1ItemTemplate.M700?2.1f:weapon==S1ItemTemplate.P9?1.3f:weapon==S1ItemTemplate.S9?.85f:1.1f;
            float posture=stance==2?.55f:stance==1?.78f:1;
            float load=1+.25f*Math.Clamp((float)grams/capacityGrams,0,2);
            float condition=1+.3f*(1-Math.Clamp(h/m,0,1));
            return Math.Clamp(baseline*posture*load*condition*Math.Clamp(armInstability,1,4),0,8);
        }
    }
    public sealed partial class ExpeditionState
    {
        public Guid HeldFirearmId=>items.FirstOrDefault(i=>i.Slot==S1ItemSlot.Hands&&S3WeaponCatalog.IsFirearm(i.Template))?.Id??Guid.Empty;
        public S1InventoryItem HeldFirearm=>items.FirstOrDefault(i=>i.Id==HeldFirearmId);
        public int ActiveMagazineCapacity=>HeldFirearm==null?0:S3WeaponCatalog.Profile(HeldFirearm.Template).Capacity;
        public int ActiveAmmunition=>HeldFirearm==null?0:items.Where(i=>i.Template==S3WeaponCatalog.Profile(HeldFirearm.Template).Ammunition).Sum(i=>i.Quantity);
        public int ActiveLooseAmmo=>HeldFirearm==null?0:items.Where(i=>i.Template==S3WeaponCatalog.Profile(HeldFirearm.Template).Ammunition&&i.ParentId==Guid.Empty).Sum(i=>i.Quantity);
        public int ActiveLoadedAmmo=>HeldFirearm==null?0:FirearmMagazineAmmo(HeldFirearm.Id)?.Quantity??0;
        internal S1InventoryItem M700Magazine(Guid weapon)=>items.Single(i=>i.Template==S1ItemTemplate.M700FixedMagazine&&i.ParentId==weapon);
        internal S1InventoryItem M700MagazineAmmo(Guid weapon){var id=M700Magazine(weapon).Id;return items.Single(i=>i.Template==S1ItemTemplate.Ammo308&&i.ParentId==id);}
        internal S1InventoryItem M700ChamberAmmo(Guid weapon)=>items.Single(i=>i.Template==S1ItemTemplate.Ammo308&&i.ParentId==weapon&&i.Slot==S1ItemSlot.Chamber);
        internal S1InventoryItem FirearmMagazineAmmo(Guid weapon)
        {
            var w=items.Single(i=>i.Id==weapon&&S3WeaponCatalog.IsFirearm(i.Template));
            var magazine=items.SingleOrDefault(i=>i.ParentId==weapon&&i.Slot==S1ItemSlot.Attachment&&
                i.Template==S3WeaponCatalog.MagazineTemplate(w.Template));
            return magazine==null?null:items.Single(i=>i.ParentId==magazine.Id&&S3WeaponCatalog.IsAmmo(i.Template));
        }
        internal S1InventoryItem FirearmChamberAmmo(Guid weapon)=>items.Single(i=>i.ParentId==weapon&&i.Slot==S1ItemSlot.Chamber);
        public bool NeedsChamberMigration=>items.Any(i=>i.Template==S1ItemTemplate.Rifle&&i.BoltState==S3BoltState.None&&i.ChamberState==S3ChamberState.None);
        public ExpeditionState ProposeChamberMigration()
        {
            Validate();var n=Copy();n.items=CanonicalChamberItems(items);
            n.Validate();if(n.WeightGrams!=WeightGrams||n.Ammunition!=Ammunition)throw new InvalidDataException("S5_CHAMBER_CONSERVATION");
            return n;
        }
        // Pure copy proposal, also used by legacy tree receive and authored spawn factories.
        internal static List<S1InventoryItem> CanonicalChamberItems(IEnumerable<S1InventoryItem> source)
        {
            var list=source.Select(i=>i.Copy()).ToList();var scratch=new ExpeditionState();scratch.ReplaceInventory(list);scratch.ValidateLooseItems();
            var legacy=list.Where(i=>i.Template==S1ItemTemplate.Rifle&&i.BoltState==S3BoltState.None&&i.ChamberState==S3ChamberState.None).ToArray();
            if(list.Count+legacy.Length>MaximumInventoryNodes)throw new InvalidOperationException("Недостаточно места для патронника");
            var ids=new HashSet<Guid>(list.Select(i=>i.Id));
            foreach(var gun in legacy)
                if(!ids.Add(S1InventoryCatalog.DeterministicId(gun.Id,"k1-chamber-ammo-v1")))throw new InvalidDataException("S5_CHAMBER_UID_COLLISION");
            foreach(var gun in legacy)
            {
                var magazine=list.SingleOrDefault(i=>i.ParentId==gun.Id&&i.Template==S1ItemTemplate.Magazine);
                var rounds=magazine==null?null:list.Single(i=>i.ParentId==magazine.Id&&i.Template==S1ItemTemplate.Ammo);
                bool feed=rounds!=null&&rounds.Quantity>0;
                list.Add(new S1InventoryItem{Id=S1InventoryCatalog.DeterministicId(gun.Id,"k1-chamber-ammo-v1"),ParentId=gun.Id,
                    Template=S1ItemTemplate.Ammo,Slot=S1ItemSlot.Chamber,Quantity=feed?1:0,
                    Origin=feed?rounds.Origin:gun.Origin,H=feed?rounds.H:gun.H,M=feed?rounds.M:gun.M});
                if(feed)rounds.Quantity--;
                gun.BoltState=S3BoltState.Closed;gun.ChamberState=feed?S3ChamberState.Live:S3ChamberState.Empty;
            }
            scratch.ReplaceInventory(list);scratch.ValidateLooseItems();return list;
        }
        private void ValidateWeapons()
        {
            foreach(var item in items)
            {
                if(!S3WeaponCatalog.IsFirearm(item.Template)&&(item.BoltState!=S3BoltState.None||item.ChamberState!=S3ChamberState.None))throw new InvalidDataException("S3_WEAPON_STATE_TEMPLATE");
                if(item.Template==S1ItemTemplate.M700FixedMagazine&&(item.ParentId==Guid.Empty||item.Slot!=S1ItemSlot.Attachment))throw new InvalidDataException("S3_FIXED_MAGAZINE_PARENT");
                if(item.Slot==S1ItemSlot.Chamber&&(!S3WeaponCatalog.IsAmmo(item.Template)||item.Quantity>1))throw new InvalidDataException("S3_CHAMBER_CONTENT");
            }
            foreach(var weapon in items.Where(i=>S3WeaponCatalog.IsSelfLoading(i.Template)))
            {
                var chambers=items.Where(i=>i.ParentId==weapon.Id&&i.Slot==S1ItemSlot.Chamber).ToArray();
                bool legacy=weapon.Template==S1ItemTemplate.Rifle&&weapon.BoltState==S3BoltState.None&&weapon.ChamberState==S3ChamberState.None&&chambers.Length==0;
                if(legacy)continue; // Read-only K1 legacy trees; new P9 always has an explicit chamber.
                if((weapon.Template==S1ItemTemplate.P9||weapon.Template==S1ItemTemplate.S9)&&weapon.ChamberState==S3ChamberState.Spent)throw new InvalidDataException("S5_P9_SPENT_CHAMBER");
                if((weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open&&weapon.BoltState!=S3BoltState.Jammed)||
                    weapon.ChamberState<S3ChamberState.Empty||weapon.ChamberState>S3ChamberState.Spent||chambers.Length!=1||
                    chambers[0].Quantity!=(weapon.ChamberState==S3ChamberState.Live?1:0)||
                    weapon.BoltState==S3BoltState.Open&&weapon.ChamberState==S3ChamberState.Spent)
                    throw new InvalidDataException("S5_K1_CHAMBER_STATE");
            }
            foreach(var weapon in items.Where(i=>i.Template==S1ItemTemplate.M700))
            {
                if(weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open&&weapon.BoltState!=S3BoltState.Jammed||weapon.ChamberState<S3ChamberState.Empty||weapon.ChamberState>S3ChamberState.Spent)throw new InvalidDataException("S3_WEAPON_STATE");
                var children=items.Where(i=>i.ParentId==weapon.Id).ToList();
                if(children.Count!=2||children.Count(i=>i.Template==S1ItemTemplate.M700FixedMagazine&&i.Slot==S1ItemSlot.Attachment)!=1||children.Count(i=>i.Template==S1ItemTemplate.Ammo308&&i.Slot==S1ItemSlot.Chamber)!=1)throw new InvalidDataException("S3_M700_TREE");
                var chamber=M700ChamberAmmo(weapon.Id);
                if(chamber.Quantity!=(weapon.ChamberState==S3ChamberState.Live?1:0)||weapon.BoltState==S3BoltState.Open&&weapon.ChamberState==S3ChamberState.Spent)throw new InvalidDataException("S3_CHAMBER_STATE");
            }
            if(items.Any(i=>S3WeaponCatalog.IsFirearm(i.Template)&&i.BoltState==S3BoltState.Jammed&&i.ChamberState!=S3ChamberState.Live))throw new InvalidDataException("S5_MALFUNCTION_CHAMBER_STATE");
            if(items.Where(i=>S3WeaponCatalog.IsAmmo(i.Template)).Sum(i=>i.Quantity)>1000)throw new InvalidDataException("S3_AMMO_LIMIT");
        }
    }
    public static class S3WeaponRules
    {
        static S1InventoryItem Require(ExpeditionState n)
        {
            if(n.Vitals.Life!=S2LifeState.Conscious||n.Vitals.Sleeping||n.Health<=0)throw new InvalidOperationException("Персонаж не может обращаться с оружием");
            var weapon=n.HeldFirearm;if(weapon==null||!S3WeaponCatalog.IsFirearm(weapon.Template)||weapon.H<=0)throw new InvalidOperationException("Возьмите исправное огнестрельное оружие в руки");return weapon;
        }
        public static ExpeditionState Propose(ExpeditionState current,ExpeditionAction action,Guid operation)
        {
            current.Validate();if(operation==Guid.Empty)throw new ArgumentException("Нужен ID операции оружия");var n=current.Copy();var w=Require(n);var magazine=n.FirearmMagazineAmmo(w.Id);var chamber=n.FirearmChamberAmmo(w.Id);var ammoType=S3WeaponCatalog.Profile(w.Template).Ammunition;
            if(w.BoltState==S3BoltState.Jammed&&action!=ExpeditionAction.ClearWeaponMalfunction)throw new InvalidOperationException("Устраните задержку оружия");
            switch(action)
            {
                case ExpeditionAction.ClearWeaponMalfunction:
                    if(w.BoltState!=S3BoltState.Jammed)throw new InvalidOperationException("В оружии нет задержки");
                    // Pure, atomic proposal: reuse the existing tuple/UID/capacity-safe ejection and feed.
                    // If ejection has no space, the original jammed state remains untouched.
                    w.BoltState=S3BoltState.Closed;
                    var opened=Propose(n,ExpeditionAction.OpenBolt,operation);
                    return S3WeaponCatalog.IsSelfLoading(w.Template)?Propose(opened,ExpeditionAction.CloseBolt,operation):opened;
                case ExpeditionAction.OpenBolt:
                    if(w.BoltState!=S3BoltState.Closed)throw new InvalidOperationException("Затвор уже открыт");
                    if(w.ChamberState==S3ChamberState.Live)
                    {
                        var loose=n.Items.FirstOrDefault(i=>i.Template==ammoType&&i.ParentId==Guid.Empty&&i.Origin==chamber.Origin&&i.H==chamber.H&&i.M==chamber.M&&i.Quantity<60);
                        if(loose!=null)loose.Quantity++;
                        else{if(n.Items.Count>=ExpeditionState.MaximumInventoryNodes)throw new InvalidOperationException("Нет места для извлечённого патрона");n.S3AppendWeaponItem(new S1InventoryItem{Id=S1InventoryCatalog.DeterministicId(operation,"m700-ejected-round"),Template=ammoType,Slot=S1ItemSlot.Storage,Quantity=1,Origin=chamber.Origin,H=chamber.H,M=chamber.M});}
                    }
                    chamber.Quantity=0;w.ChamberState=S3ChamberState.Empty;w.BoltState=S3BoltState.Open;break;
                case ExpeditionAction.CloseBolt:
                    if(w.BoltState!=S3BoltState.Open)throw new InvalidOperationException("Затвор уже закрыт");
                    if(chamber.Quantity==0&&magazine!=null&&magazine.Quantity>0){magazine.Quantity--;chamber.Quantity=1;chamber.Origin=magazine.Origin;chamber.H=magazine.H;chamber.M=magazine.M;w.ChamberState=S3ChamberState.Live;}else w.ChamberState=chamber.Quantity==1?S3ChamberState.Live:S3ChamberState.Empty;
                    w.BoltState=S3BoltState.Closed;break;
                case ExpeditionAction.LoadFixedRound:
                    if(w.Template!=S1ItemTemplate.M700)throw new InvalidOperationException("У этого оружия съёмный магазин");
                    if(w.BoltState!=S3BoltState.Open)throw new InvalidOperationException("Откройте затвор M700");
                    if(magazine.Quantity>=S3WeaponCatalog.M700Capacity&&chamber.Quantity!=0)throw new InvalidOperationException("Магазин и патронник M700 полны");
                    var source=n.Items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Ammo308&&i.ParentId==Guid.Empty&&i.Quantity>0&&(magazine.Quantity>=S3WeaponCatalog.M700Capacity||magazine.Quantity==0||i.Origin==magazine.Origin&&i.H==magazine.H&&i.M==magazine.M));
                    if(source==null)throw new InvalidOperationException("Нет совместимых свободных патронов .308");
                    if(magazine.Quantity==S3WeaponCatalog.M700Capacity){chamber.Origin=source.Origin;chamber.H=source.H;chamber.M=source.M;chamber.Quantity=1;w.ChamberState=S3ChamberState.Live;}else{magazine.Origin=source.Origin;magazine.H=source.H;magazine.M=source.M;magazine.Quantity++;}source.Quantity--;if(source.Quantity==0)n.S3RemoveWeaponItem(source.Id);break;
                case ExpeditionAction.Fire:
                    if(S3WeaponCatalog.IsSelfLoading(w.Template)){n.FireLoadedRound();break;}
                    if(w.BoltState!=S3BoltState.Closed||w.ChamberState!=S3ChamberState.Live||chamber.Quantity!=1)throw new InvalidOperationException("M700: нужен патрон в закрытом патроннике; передёрните затвор");
                    chamber.Quantity=0;w.ChamberState=S3ChamberState.Spent;break;
                default:throw new InvalidOperationException("Это действие недоступно для M700");
            }
            n.Validate();return n;
        }
        // The server supplies one private random sample per new accepted Fire proposal. Replay reads
        // the existing operation before reaching this method; no sample is drawn inside durable retries.
        public static ExpeditionState ProposeFire(ExpeditionState current,Guid operation,double sample,out bool projectile)
        {
            if(double.IsNaN(sample)||double.IsInfinity(sample)||sample<0||sample>1)throw new ArgumentOutOfRangeException(nameof(sample));
            var shot=Propose(current,ExpeditionAction.Fire,operation); // all ordinary firing preconditions first
            if(sample>=MalfunctionChance(current)){projectile=true;return shot;}
            var jam=current.Copy();jam.HeldFirearm.BoltState=S3BoltState.Jammed;jam.Validate();projectile=false;return jam;
        }
        // A server-side controlled fault uses the same validated failure state. No client RPC flag.
        public static ExpeditionState ProposeFailureToFire(ExpeditionState current,Guid operation)
        {
            Propose(current,ExpeditionAction.Fire,operation);
            var jam=current.Copy();jam.HeldFirearm.BoltState=S3BoltState.Jammed;jam.Validate();return jam;
        }
        public static double MalfunctionChance(ExpeditionState state)
        {
            state.Validate();var weapon=Require(state);
            var magazine=state.Items.SingleOrDefault(i=>i.ParentId==weapon.Id&&i.Slot==S1ItemSlot.Attachment&&
                i.Template==S3WeaponCatalog.MagazineTemplate(weapon.Template));
            // Game tuning: fully serviced H>=95 has no failures; wear and magazine condition increase
            // the chance smoothly, capped at25%. H is actual remaining condition, including lost M.
            double wear=Math.Clamp((95-Math.Min(weapon.H,magazine?.H??100))/95d,0,1);
            return .25*wear*wear;
        }
        public static bool IsM700Action(ExpeditionAction a)=>a==ExpeditionAction.OpenBolt||a==ExpeditionAction.CloseBolt||a==ExpeditionAction.LoadFixedRound||a==ExpeditionAction.ClearWeaponMalfunction;
        public static string Message(ExpeditionAction a)=>a==ExpeditionAction.ClearWeaponMalfunction?"Задержка устранена":a==ExpeditionAction.OpenBolt?"Затвор открыт":a==ExpeditionAction.CloseBolt?"Затвор закрыт":a==ExpeditionAction.LoadFixedRound?"Патрон .308 снаряжён":"Выстрел";
    }
    public sealed partial class ExpeditionState
    {
        internal void S3AppendWeaponItem(S1InventoryItem i)=>items.Add(i);
        internal void S3RemoveWeaponItem(Guid id)=>items.RemoveAll(i=>i.Id==id);
    }
}
namespace DevGame.S1
{
    // Тот же binary receipt, что у прежних ExpeditionAction. Operation ID/actor binds the durable store key.
    public static class S3WeaponReceipt
    {
        public static byte[] Encode(ExpeditionAction action,float x,float y,float z,string message)
        {using(var s=new System.IO.MemoryStream())using(var w=new System.IO.BinaryWriter(s,System.Text.Encoding.UTF8,true)){w.Write((int)action);w.Write(x);w.Write(y);w.Write(z);w.Write(message);w.Flush();return s.ToArray();}}
        public static string Read(byte[] bytes,ExpeditionAction action,float x,float y,float z)
        {using(var s=new System.IO.MemoryStream(bytes,false))using(var r=new System.IO.BinaryReader(s)){if(r.ReadInt32()!=(int)action||r.ReadSingle()!=x||r.ReadSingle()!=y||r.ReadSingle()!=z)throw new InvalidOperationException("S1_OPERATION_PAYLOAD_CHANGED");string result=r.ReadString();if(s.Position!=s.Length)throw new InvalidOperationException("S1_OPERATION_FORMAT");return result;}}
    }
}
