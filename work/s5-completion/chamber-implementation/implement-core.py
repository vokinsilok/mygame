from pathlib import Path
D=Path(__file__).parent/'proposed/apps/unity/DevGame/Assets/DevGame'
def edit(name,fn):
 p=D/name;s=p.read_text();p.write_text(fn(s))
def rep(s,a,b):
 assert s.count(a)==1,(a[:120],s.count(a));return s.replace(a,b)
def codec(s):
 s=rep(s,'public const int Format=6;','public const int Format=7, MaximumInventoryNodes=128, MaximumSaveBytes=65536;')
 s=rep(s,'            Validate();\n            using(var stream=new MemoryStream())','            Validate();if(NeedsChamberMigration)throw new InvalidDataException("S5_CHAMBER_MIGRATION_REQUIRED");\n            using(var stream=new MemoryStream())')
 s=rep(s,'state.Validate();return state;\n        }','state=state.ProposeChamberMigration();state.Validate();return state;\n        }')
 s=rep(s,'bytes.Length>16384','bytes.Length>MaximumSaveBytes')
 s=rep(s,'format==5||format==Format','format==5||format==6||format==Format')
 s=rep(s,'count>64','count>(format>=7?MaximumInventoryNodes:64)')
 return s
edit('S1/Runtime/ZoneExpedition.cs',codec)
def validation(s):
 s=rep(s,'items.Count>64','items.Count>MaximumInventoryNodes')
 s=rep(s,'chamberParent.Template!=S1ItemTemplate.M700||item.Template!=S1ItemTemplate.Ammo308','!S3WeaponCatalog.IsFirearm(chamberParent.Template)||item.Template!=S3WeaponCatalog.Profile(chamberParent.Template).Ammunition')
 s=rep(s,'items.Count(i=>i.ParentId==rifle.Id)>1','items.Count(i=>i.ParentId==rifle.Id&&i.Slot!=S1ItemSlot.Chamber)>1')
 return s
edit('S1/Runtime/S1InventoryValidation.cs',validation)
def weapons(s):
 s=rep(s,'item.Template!=S1ItemTemplate.M700&&(item.BoltState','!S3WeaponCatalog.IsFirearm(item.Template)&&(item.BoltState')
 s=rep(s,'(item.Template!=S1ItemTemplate.Ammo308||item.Quantity>1)','(!S3WeaponCatalog.IsAmmo(item.Template)||item.Quantity>1)')
 s=rep(s,'            foreach(var weapon in items.Where(i=>i.Template==S1ItemTemplate.M700))','''            foreach(var weapon in items.Where(i=>i.Template==S1ItemTemplate.Rifle))
            {
                var chambers=items.Where(i=>i.ParentId==weapon.Id&&i.Slot==S1ItemSlot.Chamber).ToArray();
                bool legacy=weapon.BoltState==S3BoltState.None&&weapon.ChamberState==S3ChamberState.None&&chambers.Length==0;
                if(legacy)continue; // Read-only legacy trees in corpses/storage; migrate explicitly on receive.
                if((weapon.BoltState!=S3BoltState.Closed&&weapon.BoltState!=S3BoltState.Open)||
                    weapon.ChamberState<S3ChamberState.Empty||weapon.ChamberState>S3ChamberState.Spent||chambers.Length!=1||
                    chambers[0].Quantity!=(weapon.ChamberState==S3ChamberState.Live?1:0)||
                    weapon.BoltState==S3BoltState.Open&&weapon.ChamberState==S3ChamberState.Spent)
                    throw new InvalidDataException("S5_K1_CHAMBER_STATE");
            }
            foreach(var weapon in items.Where(i=>i.Template==S1ItemTemplate.M700))''')
 s=rep(s,'        private void ValidateWeapons()','''        internal S1InventoryItem FirearmMagazineAmmo(Guid weapon)
        {
            var w=items.Single(i=>i.Id==weapon&&S3WeaponCatalog.IsFirearm(i.Template));
            var magazine=items.SingleOrDefault(i=>i.ParentId==weapon&&i.Slot==S1ItemSlot.Attachment&&
                i.Template==(w.Template==S1ItemTemplate.M700?S1ItemTemplate.M700FixedMagazine:S1ItemTemplate.Magazine));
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
        private void ValidateWeapons()''')
 # General bolt action, retaining existing M700 fixed loading.
 s=rep(s,'weapon==null||weapon.Template!=S1ItemTemplate.M700||weapon.H<=0','weapon==null||!S3WeaponCatalog.IsFirearm(weapon.Template)||weapon.H<=0')
 s=rep(s,'Возьмите исправную M700 в руки','Возьмите исправное огнестрельное оружие в руки')
 s=rep(s,'var magazine=n.M700MagazineAmmo(w.Id);var chamber=n.M700ChamberAmmo(w.Id);','var magazine=n.FirearmMagazineAmmo(w.Id);var chamber=n.FirearmChamberAmmo(w.Id);var ammoType=S3WeaponCatalog.Profile(w.Template).Ammunition;')
 s=rep(s,'i.Template==S1ItemTemplate.Ammo308&&i.ParentId==Guid.Empty&&i.Origin==chamber.Origin','i.Template==ammoType&&i.ParentId==Guid.Empty&&i.Origin==chamber.Origin')
 s=rep(s,'n.Items.Count>=64','n.Items.Count>=ExpeditionState.MaximumInventoryNodes')
 s=rep(s,'Template=S1ItemTemplate.Ammo308,Slot=S1ItemSlot.Storage,Quantity=1','Template=ammoType,Slot=S1ItemSlot.Storage,Quantity=1')
 s=rep(s,'chamber.Quantity==0&&magazine.Quantity>0','chamber.Quantity==0&&magazine!=null&&magazine.Quantity>0')
 s=rep(s,'                case ExpeditionAction.LoadFixedRound:\n','                case ExpeditionAction.LoadFixedRound:\n                    if(w.Template!=S1ItemTemplate.M700)throw new InvalidOperationException("У этого оружия съёмный магазин");\n')
 # Fire here remains manual M700. Automatic K1 fire is in FireLoadedRound.
 s=rep(s,'                case ExpeditionAction.Fire:\n','                case ExpeditionAction.Fire:\n                    if(w.Template!=S1ItemTemplate.M700)throw new InvalidOperationException("Неверный режим огня");\n')
 return s
edit('S1/Runtime/S1InventoryWeapons.cs',weapons)
def inventory(s):
 s=rep(s,'public int SpareAmmo => Ammunition-LoadedAmmo;','public int SpareAmmo => Ammunition-LoadedAmmo-items.Where(i=>i.Template==S1ItemTemplate.Ammo&&i.Slot==S1ItemSlot.Chamber).Sum(i=>i.Quantity);')
 s=rep(s,'            var loaded=LoadedMagazine()??throw new InvalidOperationException("Нет оружия с магазином");var ammo=AmmoFor(loaded); if(ammo.Quantity<=0)throw new InvalidOperationException("Магазин пуст; смените магазин");ammo.Quantity--;','''            var gun=HeldFirearm;
            if(gun==null||gun.Template!=S1ItemTemplate.Rifle||gun.H<=0)throw new InvalidOperationException("Возьмите исправный K1 в руки");
            var chamber=FirearmChamberAmmo(gun.Id);
            if(gun.BoltState!=S3BoltState.Closed||gun.ChamberState!=S3ChamberState.Live||chamber.Quantity!=1)
                throw new InvalidOperationException("Нет патрона в закрытом патроннике; передёрните затвор");
            chamber.Quantity=0;gun.ChamberState=S3ChamberState.Empty;
            var rounds=FirearmMagazineAmmo(gun.Id);
            if(rounds!=null&&rounds.Quantity>0){rounds.Quantity--;chamber.Quantity=1;chamber.Origin=rounds.Origin;chamber.H=rounds.H;chamber.M=rounds.M;gun.ChamberState=S3ChamberState.Live;}''')
 s=rep(s,'Validate(); var loaded=LoadedMagazine()??throw new InvalidOperationException("Нет оружия с магазином"); var spare=','''Validate();var gun=HeldFirearm;
            if(gun==null||gun.Template!=S1ItemTemplate.Rifle||gun.H<=0)throw new InvalidOperationException("Возьмите исправный K1 в руки");
            var loaded=items.SingleOrDefault(i=>i.Template==S1ItemTemplate.Magazine&&i.ParentId==gun.Id);var spare=''')
 s=rep(s,'            loaded.ParentId=Guid.Empty;loaded.Slot=S1ItemSlot.Storage;spare.ParentId=RifleId;spare.Slot=S1ItemSlot.Attachment;','''            // The spare vacates one storage slot; the old magazine occupies that same slot.
            // No new node, implicit drop, or chamber mutation is involved.
            if(loaded!=null){loaded.ParentId=Guid.Empty;loaded.Slot=S1ItemSlot.Storage;}
            spare.ParentId=gun.Id;spare.Slot=S1ItemSlot.Attachment;''')
 return s
edit('S1/Runtime/S1Inventory.cs',inventory)
def life(s):
 s=rep(s,'RequireAdditionAllowed();foreach(var item in tree){if(items.Any(i=>i.Id==item.Id))throw new InvalidOperationException("Повтор UID предмета");var copy=item.Copy();if(copy.Id==rootId){copy.ParentId=Guid.Empty;copy.Slot=S1ItemSlot.Storage;}items.Add(copy);}RequireAdditionAllowed();','''RequireAdditionAllowed();var incoming=tree.Select(i=>i.Copy()).ToList();
            var root=incoming.SingleOrDefault(i=>i.Id==rootId)??throw new InvalidOperationException("Предмет не найден");root.ParentId=Guid.Empty;root.Slot=S1ItemSlot.Storage;
            incoming=CanonicalChamberItems(incoming);
            if(items.Count+incoming.Count>MaximumInventoryNodes||incoming.Any(i=>items.Any(old=>old.Id==i.Id)))throw new InvalidOperationException("Нет места или повтор UID предмета");
            var proposal=Copy();proposal.items.AddRange(incoming);proposal.ValidateLooseItems();proposal.RequireAdditionAllowed();
            items=proposal.items;''')
 s=rep(s,'items.First(i=>i.Template==S1ItemTemplate.Rifle).Slot=S1ItemSlot.Hands;}','items=CanonicalChamberItems(items);items.First(i=>i.Template==S1ItemTemplate.Rifle).Slot=S1ItemSlot.Hands;}')
 s=rep(s,'public const int Format=4;','public const int Format=5;')
 s=rep(s,'bytes.Length>16384','bytes.Length>ExpeditionState.MaximumSaveBytes')
 s=rep(s,'if(count>64)throw new InvalidDataException("S2_CORPSE_COUNT")','if(count>(format>=5?ExpeditionState.MaximumInventoryNodes:64))throw new InvalidDataException("S2_CORPSE_COUNT")')
 return s
edit('S1/Runtime/S2Life.cs',life)
def economy(s):
 s=rep(s,'Items.Count>64||Items.Any(i=>i==null)','Items.Count>ExpeditionState.MaximumInventoryNodes||Items.Any(i=>i==null)')
 s=rep(s,'            if(template==S1ItemTemplate.M700)\n','''            if(template==S1ItemTemplate.Rifle)
            {
                root.BoltState=S3BoltState.Closed;root.ChamberState=S3ChamberState.Empty;
                tree.Items.Add(new S3StoredItem{Id=S1InventoryCatalog.DeterministicId(id,"k1-chamber-ammo-v1"),ParentId=id,Template=S1ItemTemplate.Ammo,Slot=S1ItemSlot.Chamber,Quantity=0,H=100,M=100,Origin="npc"});
            }
            if(template==S1ItemTemplate.M700)
''')
 return s
edit('S1/Runtime/S3Economy.cs',economy)
def prepare(s):
 s=rep(s,'!state.NeedsMigration&&state.Craft==null','!state.NeedsMigration&&!state.NeedsChamberMigration&&state.Craft==null')
 s=rep(s,'            if(state.Craft!=null)state=S2Rules.CancelCraft(state,state.Craft.Id);','            if(state.Craft!=null)state=S2Rules.CancelCraft(state,state.Craft.Id);\n            state=state.ProposeChamberMigration();')
 return s
edit('S1/Server/S2PersistenceServer.cs',prepare)
print('Core codec/migration/receive/weapon proposals written; integration and downstream UI/profile work pending')
