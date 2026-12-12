"""Prepare additive pistol data outside active product sources; no database or installed binary writes."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';S=R/'apps/unity/DevGame/Assets/DevGame/S1/Runtime'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
names=['S1Inventory.cs','S1InventoryValidation.cs','S1InventoryWeapons.cs','S2CombatRules.cs','S3Economy.cs']
before={}
for name in names:
    p=S/name;before[name]=H(p);q=D/'before'/name
    if q.exists():assert q.read_bytes()==p.read_bytes()
    else:q.write_bytes(p.read_bytes())
def load(name):return (D/'before'/name).read_text()
def save(name,s):(D/'proposed'/name).write_text(s)
def change(s,a,b,count=1):
    assert s.count(a)==count,(a,s.count(a));return s.replace(a,b)
s=load('S1Inventory.cs')
s=change(s,'Ammo308,\n        ZoneDogTail','Ammo308, P9=33, P9Magazine=34, Ammo9x19=35,\n        ZoneDogTail')
s=change(s,'                case S1ItemTemplate.Rifle:return 3000;', '                case S1ItemTemplate.P9:return 800;case S1ItemTemplate.P9Magazine:return 90;case S1ItemTemplate.Ammo9x19:return 12;\n                case S1ItemTemplate.Rifle:return 3000;')
s=change(s,'i.Template==S1ItemTemplate.Ammo && i.ParentId==magazine.Id','i.Template==S3WeaponCatalog.MagazineAmmunition(magazine.Template) && i.ParentId==magazine.Id')
s=change(s,'gun.Template!=S1ItemTemplate.Rifle','!S3WeaponCatalog.IsSelfLoading(gun.Template)',count=2)
s=s.replace('Возьмите исправный K1 в руки','Возьмите исправное самозарядное оружие в руки')
s=change(s,'if(rounds!=null&&rounds.Quantity>0){rounds.Quantity--;chamber.Quantity=1;chamber.Origin=rounds.Origin;chamber.H=rounds.H;chamber.M=rounds.M;gun.ChamberState=S3ChamberState.Live;}', 'if(rounds!=null&&rounds.Quantity>0){rounds.Quantity--;chamber.Quantity=1;chamber.Origin=rounds.Origin;chamber.H=rounds.H;chamber.M=rounds.M;gun.ChamberState=S3ChamberState.Live;}\n            else if(gun.Template==S1ItemTemplate.P9&&rounds!=null)gun.BoltState=S3BoltState.Open;')
s=change(s,'var loaded=items.SingleOrDefault(i=>i.Template==S1ItemTemplate.Magazine&&i.ParentId==gun.Id);var spare=items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Magazine && i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)', 'var magazineType=S3WeaponCatalog.MagazineTemplate(gun.Template);var loaded=items.SingleOrDefault(i=>i.Template==magazineType&&i.ParentId==gun.Id);var spare=items.FirstOrDefault(i=>i.Template==magazineType && i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)')
s=change(s,'Validate();var spare=items.FirstOrDefault(i=>i.Template==S1ItemTemplate.Magazine&&i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)', 'Validate();var type=HeldFirearm?.Template==S1ItemTemplate.P9?S1ItemTemplate.P9Magazine:S1ItemTemplate.Magazine;var spare=items.FirstOrDefault(i=>i.Template==type&&i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage)')
s=change(s,'if(target.Quantity>=30)','if(target.Quantity>=S3WeaponCatalog.MagazineCapacity(spare.Template))')
s=change(s,'i.Template==S1ItemTemplate.Ammo && i.ParentId==Guid.Empty && i.Quantity>0 && (target.Quantity==0', 'i.Template==S3WeaponCatalog.MagazineAmmunition(spare.Template) && i.ParentId==Guid.Empty && i.Quantity>0 && (target.Quantity==0')
save('S1Inventory.cs',s)
s=load('S1InventoryWeapons.cs')
s=change(s,'ContentRevision=1,','ContentRevision=2,')
anchor='        public static bool IsFirearm(S1ItemTemplate type)=>type==S1ItemTemplate.Rifle||type==S1ItemTemplate.M700;'
new='''        // Fictional authored P9 tuning, not a real-world weapon passport.
        public const int P9Capacity=15,P9Price=12000,P9MagazinePrice=350,Ammo9Price=25;
        public static readonly S3AmmunitionProfile Ammo9=new S3AmmunitionProfile(7.5f,340,40,12,.0012f);
        public static readonly S3WeaponProfile P9=new S3WeaponProfile(S1ItemTemplate.P9,S1ItemTemplate.Ammo9x19,P9Capacity,340,Ammo9,.18f,-.18f,.47f,0,-.05f,.52f);
        public static bool IsSelfLoading(S1ItemTemplate type)=>type==S1ItemTemplate.Rifle||type==S1ItemTemplate.P9;
        public static bool IsFirearm(S1ItemTemplate type)=>IsSelfLoading(type)||type==S1ItemTemplate.M700;
        public static S1ItemTemplate MagazineTemplate(S1ItemTemplate weapon)=>weapon==S1ItemTemplate.Rifle?S1ItemTemplate.Magazine:weapon==S1ItemTemplate.P9?S1ItemTemplate.P9Magazine:weapon==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:throw new InvalidOperationException("Неизвестный образец оружия");
        public static S1ItemTemplate MagazineAmmunition(S1ItemTemplate magazine)=>magazine==S1ItemTemplate.Magazine?S1ItemTemplate.Ammo:magazine==S1ItemTemplate.P9Magazine?S1ItemTemplate.Ammo9x19:magazine==S1ItemTemplate.M700FixedMagazine?S1ItemTemplate.Ammo308:throw new InvalidOperationException("Неизвестный магазин");
        public static int MagazineCapacity(S1ItemTemplate magazine)=>magazine==S1ItemTemplate.Magazine?30:magazine==S1ItemTemplate.P9Magazine?P9Capacity:magazine==S1ItemTemplate.M700FixedMagazine?M700Capacity:throw new InvalidOperationException("Неизвестный магазин");'''
s=change(s,anchor,new)
s=change(s,'type==S1ItemTemplate.Ammo||type==S1ItemTemplate.Ammo308;','type==S1ItemTemplate.Ammo||type==S1ItemTemplate.Ammo308||type==S1ItemTemplate.Ammo9x19;')
s=change(s,'type==S1ItemTemplate.M700?M700:type==S1ItemTemplate.Rifle?K1:throw','type==S1ItemTemplate.M700?M700:type==S1ItemTemplate.Rifle?K1:type==S1ItemTemplate.P9?P9:throw')
s=change(s,'type==S1ItemTemplate.Ammo308?"Патроны .308":"";','type==S1ItemTemplate.Ammo308?"Патроны .308":type==S1ItemTemplate.P9?"Пистолет P9":type==S1ItemTemplate.P9Magazine?"Магазин P9":type==S1ItemTemplate.Ammo9x19?"Патроны 9×19":"";')
s=change(s,'weapon==S1ItemTemplate.M700?2.1f:1.1f','weapon==S1ItemTemplate.M700?2.1f:weapon==S1ItemTemplate.P9?1.3f:1.1f')
s=change(s,'(w.Template==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:S1ItemTemplate.Magazine)','S3WeaponCatalog.MagazineTemplate(w.Template)')
s=change(s,'foreach(var weapon in items.Where(i=>i.Template==S1ItemTemplate.Rifle))','foreach(var weapon in items.Where(i=>S3WeaponCatalog.IsSelfLoading(i.Template)))')
s=change(s,'bool legacy=weapon.BoltState==S3BoltState.None','bool legacy=weapon.Template==S1ItemTemplate.Rifle&&weapon.BoltState==S3BoltState.None')
s=change(s,'if(legacy)continue; // Read-only legacy trees in corpses/storage; migrate explicitly on receive.','if(legacy)continue; // Read-only K1 legacy trees; new P9 always has an explicit chamber.\n                if(weapon.Template==S1ItemTemplate.P9&&weapon.ChamberState==S3ChamberState.Spent)throw new InvalidDataException("S5_P9_SPENT_CHAMBER");')
s=change(s,'return w.Template==S1ItemTemplate.Rifle?Propose(opened,ExpeditionAction.CloseBolt,operation):opened;','return S3WeaponCatalog.IsSelfLoading(w.Template)?Propose(opened,ExpeditionAction.CloseBolt,operation):opened;')
s=change(s,'if(w.Template==S1ItemTemplate.Rifle){n.FireLoadedRound();break;}','if(S3WeaponCatalog.IsSelfLoading(w.Template)){n.FireLoadedRound();break;}')
s=change(s,'(weapon.Template==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:S1ItemTemplate.Magazine)','S3WeaponCatalog.MagazineTemplate(weapon.Template)')
save('S1InventoryWeapons.cs',s)
s=load('S1InventoryValidation.cs')
s=change(s,'i.Template==S1ItemTemplate.Magazine||i.Template==S1ItemTemplate.M700FixedMagazine','i.Template==S1ItemTemplate.Magazine||i.Template==S1ItemTemplate.M700FixedMagazine||i.Template==S1ItemTemplate.P9Magazine')
s=change(s,'(magazine.Template==S1ItemTemplate.Magazine?S1ItemTemplate.Ammo:S1ItemTemplate.Ammo308)','S3WeaponCatalog.MagazineAmmunition(magazine.Template)')
s=change(s,'(magazine.Template==S1ItemTemplate.Magazine?30:S3WeaponCatalog.M700Capacity)','S3WeaponCatalog.MagazineCapacity(magazine.Template)')
s=change(s,'foreach(var rifle in items.Where(i=>i.Template==S1ItemTemplate.Rifle))','foreach(var rifle in items.Where(i=>S3WeaponCatalog.IsSelfLoading(i.Template)))')
s=change(s,'=>child==S1ItemTemplate.M700FixedMagazine','=>child==S1ItemTemplate.P9Magazine&&parent==S1ItemTemplate.P9||child==S1ItemTemplate.Ammo9x19&&parent==S1ItemTemplate.P9Magazine||child==S1ItemTemplate.M700FixedMagazine')
save('S1InventoryValidation.cs',s)
s=load('S2CombatRules.cs')
s=change(s,'case S1ItemTemplate.M700:case S1ItemTemplate.Rifle:return S1ItemSlot.Weapon;','case S1ItemTemplate.P9:case S1ItemTemplate.M700:case S1ItemTemplate.Rifle:return S1ItemSlot.Weapon;')
s=change(s,'(i.Template==S1ItemTemplate.Magazine||i.Template==S1ItemTemplate.M700FixedMagazine)&&i.ParentId==weaponUid','i.Template==S3WeaponCatalog.MagazineTemplate(item.Template)&&i.ParentId==weaponUid')
save('S2CombatRules.cs',s)
s=load('S3Economy.cs')
s=change(s,'            if(template==S1ItemTemplate.M700)\n','''            if(template==S1ItemTemplate.P9)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"p9-chamber-ammo-v1"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.P9Magazine)tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"empty-ammo"),ParentId=id,Template=S1ItemTemplate.Ammo9x19,Slot=S1ItemSlot.Attachment,Quantity=0,H=100,M=100,Origin="npc"});
            if(template==S1ItemTemplate.M700)
''')
s=change(s,'if(template==S1ItemTemplate.M700||template==S1ItemTemplate.M700FixedMagazine||template==S1ItemTemplate.Ammo308)continue;','if(template==S1ItemTemplate.M700||template==S1ItemTemplate.M700FixedMagazine||template==S1ItemTemplate.Ammo308||template==S1ItemTemplate.P9||template==S1ItemTemplate.P9Magazine||template==S1ItemTemplate.Ammo9x19)continue;')
s=change(s,'            foreach(var type in new[]{S1ItemTemplate.M700,S1ItemTemplate.Ammo308})\n            {\n                if(state.Catalog.Any(r=>r.Template==type||r.Id==type.ToString()))throw new InvalidOperationException("S3_WEAPON_CATALOG_CONFLICT");\n                decimal price=type==S1ItemTemplate.M700?S3WeaponCatalog.M700Price:S3WeaponCatalog.Ammo308Price;', '''            var types=state.WeaponContentRevision<1?new[]{S1ItemTemplate.M700,S1ItemTemplate.Ammo308,S1ItemTemplate.P9,S1ItemTemplate.P9Magazine,S1ItemTemplate.Ammo9x19}:new[]{S1ItemTemplate.P9,S1ItemTemplate.P9Magazine,S1ItemTemplate.Ammo9x19};
            // Validate every conflict and calendar bound before mutating this proposal.
            foreach(var type in types)if(state.Catalog.Any(r=>r.Template==type||r.Id==type.ToString()))throw new InvalidOperationException("S3_WEAPON_CATALOG_CONFLICT");
            long nextMaintenance=checked(now+state.Settings.MaintenanceSeconds);
            foreach(var type in types)
            {
                decimal price=type==S1ItemTemplate.M700?S3WeaponCatalog.M700Price:type==S1ItemTemplate.Ammo308?S3WeaponCatalog.Ammo308Price:type==S1ItemTemplate.P9?S3WeaponCatalog.P9Price:type==S1ItemTemplate.P9Magazine?S3WeaponCatalog.P9MagazinePrice:S3WeaponCatalog.Ammo9Price;''')
# Only the new additive weapon block gets this prevalidated deadline; unrelated zone restocking stays exact.
needle='foreach(var owner in state.Traders.Where(t=>t.StockOwnerId==Guid.Empty))owner.Stocks.Add(new S3NpcStock{CatalogId=row.Id,Quantity=row.Target,NextMaintenanceUnixSeconds=checked(now+state.Settings.MaintenanceSeconds)});'
assert s.count(needle)==2 and s.index(needle)<s.index('public static bool EnsureZoneContent')
s=s.replace(needle,needle.replace('checked(now+state.Settings.MaintenanceSeconds)','nextMaintenance'),1)
save('S3Economy.cs',s)
(D/'STAGED.json').write_text(json.dumps({'status':'P9_DATA_PROPOSAL_NOT_ACTIVE_NOT_COMPILED_OR_QUALIFIED','before':before,'proposed':{n:H(D/'proposed'/n)for n in names},'newTemplateIDs':[33,34,35],'legacyHeaderUnchanged':8,'oldItemsRewritten':False,'databaseAccessed':False,'p9PurchasedOrIssued':False,'requiredBeforeFirstWrite':'qualify separate readonly reader9 against existing50; coherent protocol209 delivery and atomic additive catalog upgrade'},indent=2)+'\n')
print('STAGED_P9_DATA_FIVE_FILES_NO_ACTIVE_PRODUCT_OR_DB_WRITES')
