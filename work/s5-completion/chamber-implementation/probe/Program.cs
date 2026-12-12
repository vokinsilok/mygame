using DevGame.S1;
using System.Reflection;
using System.Text;
static class Probe
{
 static int checks;
 static void Check(bool b,string name){if(!b)throw new Exception(name);checks++;}
 static void Reject(Action a,string name){try{a();}catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException){checks++;return;}throw new Exception("accepted: "+name);}
 static S1InventoryItem Rifle(ExpeditionState c)=>c.Items.First(i=>i.Template==S1ItemTemplate.Rifle);
 static ExpeditionState Legacy()
 {
  var c=ExpeditionState.Create(Guid.NewGuid(),1,2,3);var w=Rifle(c);var chamber=c.FirearmChamberAmmo(w.Id);c.FirearmMagazineAmmo(w.Id).Quantity+=chamber.Quantity;
  c.S3RemoveWeaponItem(chamber.Id);w.BoltState=S3BoltState.None;w.ChamberState=S3ChamberState.None;c.Validate();return c;
 }
 static byte[] Old(ExpeditionState c,int format)
 {
  using var s=new MemoryStream();using var w=new BinaryWriter(s,Encoding.UTF8,true);w.Write(format);w.Write(c.CharacterId.ToByteArray());
  if(format==1){w.Write(c.RifleId.ToByteArray());w.Write(c.DetectorId.ToByteArray());w.Write(Guid.Empty.ToByteArray());w.Write(c.Ammunition);}
  w.Write(c.Money);w.Write(c.Quest);w.Write(c.StashTaken);w.Write(c.X);w.Write(c.Y);w.Write(c.Z);w.Write(c.Health);
  if(format>=2){w.Write(c.Items.Count);foreach(var i in c.Items)Item(w,i,format>=3,format>=6);}
  foreach(string n in format>=5?new[]{"WriteS2","WriteProgress","WriteCharacter5"}:format>=4?new[]{"WriteS2","WriteProgress"}:format>=3?new[]{"WriteS2"}:Array.Empty<string>())
   typeof(ExpeditionState).GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(c,new object[]{w});
  w.Flush();return s.ToArray();
 }
 static void Item(BinaryWriter w,S1InventoryItem i,bool health,bool weapon)
 {
  w.Write(i.Id.ToByteArray());w.Write((byte)i.Template);w.Write(i.Quantity);w.Write((byte)i.Slot);w.Write(i.ParentId.ToByteArray());w.Write(i.ChargeSeconds);
  if(health){w.Write(i.H);w.Write(i.M);w.Write(i.WaterMl);w.Write(i.Contaminated);}var o=Encoding.UTF8.GetBytes(i.Origin);w.Write((byte)o.Length);w.Write(o);if(weapon){w.Write((byte)i.BoltState);w.Write((byte)i.ChamberState);}
 }
 static byte[] OldCorpse(ExpeditionState c,int f)
 {
  using var s=new MemoryStream();using var w=new BinaryWriter(s,Encoding.UTF8,true);w.Write(f);foreach(var id in new[]{Guid.NewGuid(),c.CharacterId,c.BodyId,Guid.NewGuid()})w.Write(id.ToByteArray());
  w.Write(1800000000L);w.Write(c.X);w.Write(c.Y);w.Write(c.Z);if(f>=2){w.Write((byte)0);w.Write((byte)0);w.Write((byte)0);}w.Write((byte)c.Items.Count);foreach(var i in c.Items)Item(w,i,true,f>=3);
  if(f>=4){w.Write((byte)S2CorpseSpace.Surface);w.Write(Guid.NewGuid().ToByteArray());w.Write(Guid.Empty.ToByteArray());}w.Flush();return s.ToArray();
 }
 static string Tree(ExpeditionState c,Guid id)=>c.S3ExportTree(id).Stamp();
 static ExpeditionState Climate(ExpeditionState c,float air,bool rain=false){for(int i=0;i<120;i++)c=S2Rules.ProposeTick(c,10,new S2Environment{AmbientTemperature=air,Raining=rain});return c;}
 static void Main()
 {
  var old=Legacy();var raw=Old(old,6);var decoded=ExpeditionState.Decode(raw);var originalIds=decoded.Items.Select(i=>i.Id).ToHashSet();
  Check(decoded.SourceFormat==6&&decoded.NeedsChamberMigration&&decoded.Items.Count==old.Items.Count,"decode6 read-only");Reject(()=>decoded.Encode(),"unmigrated canonical write");
  var next=decoded.ProposeChamberMigration();Check(next.Items.Count==decoded.Items.Count+1&&originalIds.IsSubsetOf(next.Items.Select(i=>i.Id)),"old UIDs preserved");
  Check(Old(decoded,6).SequenceEqual(raw),"migration source unchanged");Check(next.Ammunition==decoded.Ammunition&&next.WeightGrams==decoded.WeightGrams&&next.Money==decoded.Money&&next.BodyId==decoded.BodyId,"migration conserved mass rounds identity money body");
  Check(next.LoadedAmmo==29&&next.FirearmChamberAmmo(next.RifleId).Quantity==1,"one magazine round feeds chamber");
  var round=ExpeditionState.Decode(next.Encode());Check(round.SourceFormat==7&&!round.NeedsMigration&&!round.NeedsChamberMigration,"new codec roundtrip");Check(round.Encode().SequenceEqual(round.ProposeChamberMigration().Encode()),"canonical migration idempotent");
  for(int f=1;f<=6;f++){var c=ExpeditionState.Decode(Old(old,f));Check(c.Ammunition==old.Ammunition&&c.Money==old.Money&&c.RifleId==old.RifleId&&c.NeedsChamberMigration,"legacy char "+f);if(f>=2)Check(c.Items.Select(i=>i.Id).ToHashSet().SetEquals(originalIds),"legacy UIDs "+f);Check(c.ProposeChamberMigration().Ammunition==60,"legacy migration "+f);}
  for(int f=1;f<=4;f++){var corpse=S2Corpse.Decode(OldCorpse(old,f));Check(corpse.Items.Select(i=>i.Id).ToHashSet().SetEquals(originalIds)&&corpse.Items.All(i=>i.BoltState==S3BoltState.None),"corpse dual reader "+f);}
  var full=Legacy();full.ReplaceInventory(Enumerable.Range(0,64).Select(_=>new S1InventoryItem{Id=Guid.NewGuid(),Template=S1ItemTemplate.Rifle,Slot=S1ItemSlot.Storage,Quantity=1,Origin=new string('x',64)}));full.Validate();var fullBytes=Old(full,6);var migrated=ExpeditionState.Decode(fullBytes).ProposeChamberMigration();
  Check(migrated.Items.Count==128&&migrated.WeightGrams==full.WeightGrams&&migrated.Items.Where(i=>i.Template==S1ItemTemplate.Rifle).Select(i=>i.Id).ToHashSet().SetEquals(full.Items.Select(i=>i.Id)),"full64 becomes128 without loss");
  for(int i=0;i<64;i++)migrated.NlrZones.Add(new S2NlrZone{DeathOperationId=Guid.NewGuid(),ActiveUnixSeconds=1800000000,ExpiresUnixSeconds=1800001800,X=i,Y=0,Z=0});
  var large=migrated.Encode();Check(large.Length>16384&&large.Length<=ExpeditionState.MaximumSaveBytes&&ExpeditionState.Decode(large).Items.Count==128,"maximum metadata payload roundtrip");
  var collision=Legacy();var uid=S1InventoryCatalog.DeterministicId(collision.RifleId,"k1-chamber-ammo-v1");collision.S3AppendWeaponItem(new S1InventoryItem{Id=uid,Template=S1ItemTemplate.Bandage,Slot=S1ItemSlot.Storage,Quantity=1,Origin="ordinary"});var before=Old(collision,6);Reject(()=>collision.ProposeChamberMigration(),"migration UID collision");Check(before.SequenceEqual(Old(collision,6)),"collision source unchanged");
  var invalid=Legacy();Rifle(invalid).BoltState=S3BoltState.Closed;Reject(()=>invalid.ProposeChamberMigration(),"partial shape rejected");
  var gun=ExpeditionState.Create(Guid.NewGuid(),0,0,0);var chamber=gun.FirearmChamberAmmo(gun.HeldFirearmId);chamber.Origin="quest";chamber.H=57;chamber.M=80;var chamberId=chamber.Id;int ammo=gun.Ammunition;
  gun.SwapMagazine();Check(chamber.Id==chamberId&&chamber.Quantity==1&&chamber.Origin=="quest"&&chamber.H==57&&chamber.M==80,"swap preserves chamber tuple");gun.FireLoadedRound();Check(gun.Ammunition==ammo-1&&chamber.Id==chamberId&&chamber.Quantity==1&&chamber.Origin=="ordinary"&&chamber.H==100,"fire consumes chamber then feeds tuple");
  var noMagazine=ExpeditionState.Create(Guid.NewGuid(),0,0,0);var attached=noMagazine.Items.Single(i=>i.Template==S1ItemTemplate.Magazine&&i.ParentId==noMagazine.HeldFirearmId);attached.ParentId=Guid.Empty;attached.Slot=S1ItemSlot.Storage;noMagazine.Validate();int na=noMagazine.Ammunition;noMagazine.FireLoadedRound();Check(noMagazine.Ammunition==na-1&&noMagazine.HeldFirearm.ChamberState==S3ChamberState.Empty,"chamber fires without magazine");Reject(()=>noMagazine.FireLoadedRound(),"empty chamber rejected");
  var bolt=ExpeditionState.Create(Guid.NewGuid(),0,0,0);int bn=bolt.Ammunition;bolt=S3WeaponRules.Propose(bolt,ExpeditionAction.OpenBolt,Guid.NewGuid());Check(bolt.Ammunition==bn&&bolt.HeldFirearm.BoltState==S3BoltState.Open&&bolt.HeldFirearm.ChamberState==S3ChamberState.Empty,"K1 open ejects preserved round");bolt=S3WeaponRules.Propose(bolt,ExpeditionAction.CloseBolt,Guid.NewGuid());Check(bolt.Ammunition==bn&&bolt.HeldFirearm.ChamberState==S3ChamberState.Live,"K1 close feeds");
  var recv=ExpeditionState.Create(Guid.NewGuid(),0,0,0);while(recv.Items.Count<127)recv.S3AppendWeaponItem(new S1InventoryItem{Id=Guid.NewGuid(),Template=S1ItemTemplate.Bandage,Slot=S1ItemSlot.Storage,Quantity=1,Origin="ordinary"});recv.Validate();var rb=recv.Encode();var legacyGun=new S1InventoryItem{Id=Guid.NewGuid(),Template=S1ItemTemplate.Rifle,Slot=S1ItemSlot.Storage,Quantity=1,Origin="quest"};Reject(()=>recv.ReceiveTree(new[]{legacyGun},legacyGun.Id),"atomic receive capacity");Check(rb.SequenceEqual(recv.Encode())&&legacyGun.BoltState==S3BoltState.None,"receive failure leaves both sources unchanged");
  recv=ExpeditionState.Create(Guid.NewGuid(),0,0,0);int weight=recv.WeightGrams;recv.ReceiveTree(new[]{legacyGun},legacyGun.Id);Check(recv.Items.Count(i=>i.ParentId==legacyGun.Id&&i.Slot==S1ItemSlot.Chamber)==1&&recv.WeightGrams==weight+3000&&legacyGun.BoltState==S3BoltState.None,"legacy receive canonical on private copy");
  var dup=ExpeditionState.Create(Guid.NewGuid(),0,0,0);var dupId=S1InventoryCatalog.DeterministicId(legacyGun.Id,"k1-chamber-ammo-v1");dup.S3AppendWeaponItem(new S1InventoryItem{Id=dupId,Template=S1ItemTemplate.Bandage,Slot=S1ItemSlot.Storage,Quantity=1,Origin="ordinary"});var db=dup.Encode();Reject(()=>dup.ReceiveTree(new[]{legacyGun},legacyGun.Id),"receive derived UID collision");Check(db.SequenceEqual(dup.Encode()),"late duplicate atomic");
  var two=ExpeditionState.Create(Guid.NewGuid(),0,0,0);Guid first=two.HeldFirearmId;string firstStamp=Tree(two,first);var t=S3ItemTree.Template(S1ItemTemplate.Rifle,1,Guid.NewGuid(),"second");two.S3ImportTree(t);two=S2Rules.ProposeHands(two,t.RootId);firstStamp=Tree(two,first);var second=two.FirearmChamberAmmo(t.RootId);second.Quantity=1;two.HeldFirearm.ChamberState=S3ChamberState.Live;two.Validate();two.FireLoadedRound();Check(second.Quantity==0&&Tree(two,first)==firstStamp,"held weapon selected instead of first rifle");
  var m=ExpeditionState.Create(Guid.NewGuid(),0,0,0);var mt=S3ItemTree.Template(S1ItemTemplate.M700,1,Guid.NewGuid(),"m700");m.S3ImportTree(mt);m=S2Rules.ProposeHands(m,mt.RootId);m.S3ImportTree(S3ItemTree.Template(S1ItemTemplate.Ammo308,5,Guid.NewGuid(),"308"));m=S3WeaponRules.Propose(m,ExpeditionAction.OpenBolt,Guid.NewGuid());m=S3WeaponRules.Propose(m,ExpeditionAction.LoadFixedRound,Guid.NewGuid());m=S3WeaponRules.Propose(m,ExpeditionAction.CloseBolt,Guid.NewGuid());int mn=m.ActiveAmmunition;m=S3WeaponRules.Propose(m,ExpeditionAction.Fire,Guid.NewGuid());Check(m.ActiveAmmunition==mn-1&&m.HeldFirearm.ChamberState==S3ChamberState.Spent,"M700 manual chamber preserved");Reject(()=>S3WeaponRules.Propose(m,ExpeditionAction.Fire,Guid.NewGuid()),"M700 requires manual bolt");
  var dressed=ExpeditionState.Create(Guid.NewGuid(),0,0,0);var naked=dressed.Copy();foreach(var item in naked.Items.Where(i=>i.Slot==S1ItemSlot.Torso||i.Slot==S1ItemSlot.Pants||i.Slot==S1ItemSlot.Boots))item.Slot=S1ItemSlot.Storage;
  var ruined=dressed.Copy();foreach(var item in ruined.Items.Where(i=>i.Slot==S1ItemSlot.Torso||i.Slot==S1ItemSlot.Pants||i.Slot==S1ItemSlot.Boots))item.H=0;
  var coldDress=Climate(dressed,-30);var coldNaked=Climate(naked,-30);var coldRuined=Climate(ruined,-30);Check(coldDress.Vitals.Temperature>coldNaked.Vitals.Temperature,"dry worn clothing protects in cold");Check(Math.Abs(coldRuined.Vitals.Temperature-coldNaked.Vitals.Temperature)<.0001f,"ruined clothing loses protection");
  var wet=dressed.Copy();wet.Vitals.Wetness=100;var coldWet=Climate(wet,-30,true);Check(coldWet.Vitals.Temperature<coldDress.Vitals.Temperature,"wet clothing loses insulation");
  var hotDress=Climate(dressed,45);var hotNaked=Climate(naked,45);Check(hotDress.Vitals.Temperature>hotNaked.Vitals.Temperature&&hotDress.Vitals.Thirst<hotNaked.Vitals.Thirst,"heat and clothing affect temperature and water use");
  Check(coldDress.Vitals.Hunger>coldNaked.Vitals.Hunger,"cold increases energy use without protective clothing");Check(dressed.Vitals.Temperature==37&&dressed.Vitals.Wetness==0&&dressed.Vitals.Hunger==100,"pure climate proposal preserves source/offline snapshot");
  Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{scope="PURE_DOMAIN_NOT_GAME_NOT_DATABASE",checks,legacyFormats=6,legacyCorpseFormats=4,fullLegacyNodes=64,migratedNodes=128,maxMetadataBytes=large.Length,passed=true}));
 }
}
