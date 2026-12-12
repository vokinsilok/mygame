using DevGame.S1;
using Newtonsoft.Json;
static class Probe
{
    static int checks;
    const long Now=1800000000;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;Console.WriteLine("PASS "+text);}
    static void Reject(Action action,string text){try{action();}catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException){Check(true,text);return;}throw new Exception(text+": accepted");}
    static ExpeditionState Weapon(int loose=12)
    {
        var c=ExpeditionState.Create(Guid.NewGuid(),0,0,0);c.Money=200000;c=S2Rules.ProposeHands(c,Guid.Empty);
        var tree=S3ItemTree.Template(S1ItemTemplate.M700,1,Guid.NewGuid(),"m700");c.S3ImportTree(tree);
        c=S2Rules.ProposeHands(c,tree.RootId);
        if(loose>0)c.S3ImportTree(S3ItemTree.Template(S1ItemTemplate.Ammo308,loose,Guid.NewGuid(),"ammo"));return c;
    }
    static ExpeditionState Do(ExpeditionState c,ExpeditionAction a)=>S3WeaponRules.Propose(c,a,Guid.NewGuid());
    static string Stamp(ExpeditionState c)=>c.S3ExportTree(c.HeldFirearmId).Stamp();
    static byte[] Legacy(ExpeditionState c,int format)
    {
        using var stream=new MemoryStream();using var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);w.Write(format);w.Write(c.CharacterId.ToByteArray());
        if(format==1){w.Write(c.RifleId.ToByteArray());w.Write(c.DetectorId.ToByteArray());w.Write(Guid.Empty.ToByteArray());w.Write(c.Ammunition);}
        w.Write(c.Money);w.Write(c.Quest);w.Write(c.StashTaken);w.Write(c.X);w.Write(c.Y);w.Write(c.Z);w.Write(c.Health);
        if(format>=2){w.Write(c.Items.Count);foreach(var i in c.Items){w.Write(i.Id.ToByteArray());w.Write((byte)i.Template);w.Write(i.Quantity);w.Write((byte)i.Slot);w.Write(i.ParentId.ToByteArray());w.Write(i.ChargeSeconds);if(format>=3){w.Write(i.H);w.Write(i.M);w.Write(i.WaterMl);w.Write(i.Contaminated);}var origin=System.Text.Encoding.UTF8.GetBytes(i.Origin);w.Write((byte)origin.Length);w.Write(origin);}}
        foreach(var method in (format>=5?new[]{"WriteS2","WriteProgress","WriteCharacter5"}:format>=4?new[]{"WriteS2","WriteProgress"}:format>=3?new[]{"WriteS2"}:Array.Empty<string>()))typeof(ExpeditionState).GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(c,new object[]{w});w.Flush();return stream.ToArray();
    }
    static byte[] LegacyCorpse(ExpeditionState c,int format)
    {
        using var stream=new MemoryStream();using var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true);w.Write(format);foreach(var id in new[]{Guid.NewGuid(),c.CharacterId,c.BodyId,Guid.NewGuid()})w.Write(id.ToByteArray());w.Write(Now);w.Write(c.X);w.Write(c.Y);w.Write(c.Z);if(format>=2){w.Write((byte)0);w.Write((byte)0);w.Write((byte)0);}w.Write((byte)c.Items.Count);foreach(var i in c.Items){w.Write(i.Id.ToByteArray());w.Write((byte)i.Template);w.Write(i.Quantity);w.Write((byte)i.Slot);w.Write(i.ParentId.ToByteArray());w.Write(i.ChargeSeconds);w.Write(i.H);w.Write(i.M);w.Write(i.WaterMl);w.Write(i.Contaminated);var origin=System.Text.Encoding.UTF8.GetBytes(i.Origin);w.Write((byte)origin.Length);w.Write(origin);}w.Flush();return stream.ToArray();
    }
    static void Main()
    {
        var legacy=ExpeditionState.Create(Guid.NewGuid(),1,2,3);var oldIds=legacy.Items.Select(i=>i.Id).ToArray();
        Check((int)S1ItemTemplate.Rifle==1&&(int)S1ItemTemplate.Magazine==2&&(int)S1ItemTemplate.Ammo==3,"legacy enum ids unchanged");
        Check(legacy.LoadedAmmo==30&&legacy.Ammunition==60&&!legacy.Items.Any(i=>i.Template==S1ItemTemplate.M700),"legacy starter kit remains K1/2x30");
        for(int f=1;f<=5;f++){var decoded=ExpeditionState.Decode(Legacy(legacy,f));Check(decoded.RifleId==legacy.RifleId&&decoded.DetectorId==legacy.DetectorId&&decoded.Ammunition==60&&decoded.Money==legacy.Money,"legacy format"+f+" readable without K1/ammo conversion");if(f>=2)Check(decoded.Items.Select(i=>i.Id).SequenceEqual(oldIds),"legacy format"+f+" all item UID preserved");}
        for(int f=1;f<=2;f++){var oldCorpse=S2Corpse.Decode(LegacyCorpse(legacy,f));Check(oldCorpse.Items.Select(i=>i.Id).SequenceEqual(oldIds)&&oldCorpse.Items.All(i=>i.BoltState==S3BoltState.None),"legacy corpse format"+f+" preserves UID without weapon conversion");}
        var receipt=S3WeaponReceipt.Encode(ExpeditionAction.LoadFixedRound,0,0,0,"Патрон снаряжён");Check(S3WeaponReceipt.Read(receipt,ExpeditionAction.LoadFixedRound,0,0,0)=="Патрон снаряжён","durable receipt validates identical retry payload");Reject(()=>S3WeaponReceipt.Read(receipt,ExpeditionAction.CloseBolt,0,0,0),"operation reuse for another weapon action rejected");Reject(()=>S3WeaponReceipt.Read(receipt,ExpeditionAction.LoadFixedRound,1,0,0),"operation reuse with changed aim rejected");
        var copied=ExpeditionState.Decode(legacy.Encode());Check(copied.Items.Select(i=>i.Id).SequenceEqual(oldIds)&&copied.LoadedAmmo==30,"format6 preserves legacy UID and ammo");
        var c=Weapon();var weapon=c.HeldFirearmId;int count=c.ActiveAmmunition,weight=c.WeightGrams;string before=Stamp(c);
        Reject(()=>Do(c,ExpeditionAction.Fire),"empty chamber cannot fire");Reject(()=>Do(c,ExpeditionAction.LoadFixedRound),"closed bolt cannot reload");
        c=Do(c,ExpeditionAction.OpenBolt);for(int i=0;i<5;i++)c=Do(c,ExpeditionAction.LoadFixedRound);
        Check(c.ActiveLoadedAmmo==5&&c.ActiveAmmunition==count&&c.WeightGrams==weight,"five durable single-round steps conserve ammo and weight");
        var plusOne=Do(c,ExpeditionAction.LoadFixedRound);Check(plusOne.ActiveLoadedAmmo==5&&plusOne.HeldFirearm.ChamberState==S3ChamberState.Live,"sixth single round loads separate chamber");plusOne=Do(plusOne,ExpeditionAction.CloseBolt);Check(plusOne.ActiveLoadedAmmo==5&&plusOne.ActiveAmmunition==count,"five plus one survives close bolt");Reject(()=>Do(Do(Do(plusOne,ExpeditionAction.OpenBolt),ExpeditionAction.LoadFixedRound),ExpeditionAction.LoadFixedRound),"five plus one maximum");
        c=Do(c,ExpeditionAction.CloseBolt);Check(c.ActiveLoadedAmmo==4&&c.HeldFirearm.ChamberState==S3ChamberState.Live&&c.ActiveAmmunition==count,"close bolt feeds exactly one separate chamber");
        var roundTrip=ExpeditionState.Decode(c.Encode());Check(Stamp(roundTrip)==Stamp(c),"format6 preserves loaded chamber and bolt");
        var shot=Do(c,ExpeditionAction.Fire);Check(shot.ActiveAmmunition==count-1&&shot.ActiveLoadedAmmo==4&&shot.HeldFirearm.ChamberState==S3ChamberState.Spent,"fire consumes chamber only");
        Reject(()=>Do(shot,ExpeditionAction.Fire),"second fire requires manual bolt");
        var opened=Do(c,ExpeditionAction.OpenBolt);Check(opened.ActiveAmmunition==count&&opened.ActiveLooseAmmo==c.ActiveLooseAmmo+1&&opened.HeldFirearm.ChamberState==S3ChamberState.Empty,"opening live chamber preserves extracted round");
        Check(Stamp(c)==Stamp(roundTrip)&&Stamp(c)!=Stamp(opened),"fingerprint includes bolt/chamber state");
        // A cancelled timer never invokes a proposal; completed steps are ordinary saved inventory.
        var checkpoint=ExpeditionState.Decode(opened.Encode());Check(checkpoint.ActiveLoadedAmmo==opened.ActiveLoadedAmmo&&checkpoint.ActiveAmmunition==count,"interrupted reload checkpoint retains completed steps");
        var noAmmo=Weapon(0);noAmmo=Do(noAmmo,ExpeditionAction.OpenBolt);Reject(()=>Do(noAmmo,ExpeditionAction.LoadFixedRound),"5.45 cannot feed .308 magazine");
        var exhausted=Weapon(1);exhausted=Do(exhausted,ExpeditionAction.OpenBolt);exhausted=Do(exhausted,ExpeditionAction.LoadFixedRound);Check(exhausted.ActiveLooseAmmo==0&&exhausted.Items.All(i=>i.ParentId!=Guid.Empty||i.Quantity>0),"last loose round removes empty root");
        // Full inventory: loaded chamber has no loose stack to merge, therefore opening is atomic refusal.
        var full=Do(exhausted,ExpeditionAction.CloseBolt);while(full.Items.Count<64)full.S3AppendWeaponItem(new S1InventoryItem{Id=Guid.NewGuid(),Template=S1ItemTemplate.Knife,Slot=S1ItemSlot.Storage,Quantity=1,Origin="fixture"});full.Validate();var fullBytes=full.Encode();Reject(()=>Do(full,ExpeditionAction.OpenBolt),"no slot for live ejection rejects entirely");Check(full.Encode().SequenceEqual(fullBytes),"rejected ejection leaves source byte-identical");
        var tree=c.S3ExportTree(weapon);tree.Items.Single(i=>i.Id==weapon).Slot=S1ItemSlot.Storage;var receiver=ExpeditionState.Create(Guid.NewGuid(),0,0,0);receiver.S3ImportTree(JsonConvert.DeserializeObject<S3ItemTree>(JsonConvert.SerializeObject(tree)));Check(receiver.S3ExportTree(weapon).Stamp()==tree.Stamp(),"auction/economy JSON tree keeps weapon state");
        Reject(()=>c.S3ExportTree(c.M700Magazine(weapon).Id),"fixed magazine cannot be exported separately");
        var storeItem=S3StorageItem.From(c.HeldFirearm);var stored=JsonConvert.DeserializeObject<S3StorageItem>(JsonConvert.SerializeObject(storeItem));Check(stored.ToItem().BoltState==c.HeldFirearm.BoltState&&stored.ToItem().ChamberState==S3ChamberState.Live,"storage JSON copier keeps bolt and chamber");
        var dead=c.Copy();dead.Vitals.Life=S2LifeState.Dead;Array.Clear(dead.Vitals.Parts);dead.Health=0;var death=S2LifeRules.ProposeDeath(dead,Guid.NewGuid(),Guid.NewGuid(),DateTimeOffset.FromUnixTimeSeconds(Now));var corpse=S2Corpse.Decode(death.Corpse.Encode());Check(corpse.Items.Single(i=>i.Id==weapon).ChamberState==S3ChamberState.Live&&corpse.Items.Single(i=>i.Id==weapon).BoltState==S3BoltState.Closed,"corpse3 preserves weapon state");
        var looted=S2Corpse.ProposeLoot(corpse,ExpeditionState.Create(Guid.NewGuid(),0,0,0),weapon,DateTimeOffset.FromUnixTimeSeconds(Now+1));Check(looted.Receiver.S3ExportTree(weapon).Stamp()==tree.Stamp(),"corpse loot preserves complete M700 UID tree");
        var economy=S3Economy.Create("test",Now);var trader=Guid.NewGuid();S3Economy.AddTrader(economy,trader,"Торговец",Now);
        Check(economy.Catalog.Single(i=>i.Template==S1ItemTemplate.M700).SellMinimum==80000&&economy.Catalog.Single(i=>i.Template==S1ItemTemplate.Ammo308).SellMinimum==80&&!economy.Catalog.Any(i=>i.Template==S1ItemTemplate.M700FixedMagazine),"explicit M700/.308 prices; no internal magazine market");
        var old=JsonConvert.DeserializeObject<S3EconomyState>(JsonConvert.SerializeObject(economy));old.Catalog.RemoveAll(i=>i.Template==S1ItemTemplate.M700||i.Template==S1ItemTemplate.Ammo308);old.Traders[0].Stocks.RemoveAll(i=>i.CatalogId=="M700"||i.CatalogId=="Ammo308");old.WeaponContentRevision=0;old.Traders[0].Stocks[0].Quantity=37;string oldStock=JsonConvert.SerializeObject(old.Traders[0].Stocks[0]);var oldRows=old.Catalog.Select(JsonConvert.SerializeObject).ToArray();Check(S3Economy.EnsureWeaponContent(old,Now)&&!S3Economy.EnsureWeaponContent(old,Now),"content revision applies once");Check(JsonConvert.SerializeObject(old.Traders[0].Stocks[0])==oldStock&&old.Catalog.Take(oldRows.Length).Select(JsonConvert.SerializeObject).SequenceEqual(oldRows),"additive revision preserves all prior rows and stock");
        var access=new S3TradeAccess{Allowed=true};var actors=new Dictionary<Guid,ExpeditionState>{{c.CharacterId,c}};var q=S3Economy.QuoteSale(economy,actors,c.CharacterId,trader,new[]{weapon},access,Now);Check(q.Lines.All(l=>!l.Sold),"loaded M700 is returned whole on sale");
        var empty=Weapon(0);var ep=empty.HeldFirearmId;var eactors=new Dictionary<Guid,ExpeditionState>{{empty.CharacterId,empty}};var sale=S3Economy.QuoteSale(economy,eactors,empty.CharacterId,trader,new[]{ep},access,Now);S3Economy.Sell(economy,eactors,empty.CharacterId,trader,new[]{ep},access,sale.Token,Now,Guid.NewGuid());Check(!eactors[empty.CharacterId].Items.Any(i=>i.Id==ep||i.Template==S1ItemTemplate.M700FixedMagazine),"unloaded M700 sells as complete inseparable tree");
        // Real domain transfers; JSON roundtrip is a pure checkpoint, not a database restart claim.
        var transferred=c.Copy();transferred=S2Rules.ProposeHands(transferred,Guid.Empty);transferred.X=4;transferred.Z=6;
        var world=Guid.NewGuid();var society=S3SocietyRules.CreateState(world);var societyRules=new S3SocietySettings{ServerId=world};var storage=S3StorageRules.CreateState(world);societyRules.Eligibility[transferred.CharacterId]=new S3SocietyEligibility{ServerId=world,Level=1};var storageRules=S3StorageRules.CreateDefaultSettings(world,societyRules);var moved=new Dictionary<Guid,ExpeditionState>{{transferred.CharacterId,transferred}};
        string transferStamp=transferred.S3ExportTree(weapon).Stamp();
        S3StorageRules.Apply(society,storage,moved,transferred.CharacterId,Guid.NewGuid(),Now,new S3StorageCommand{Action=S3StorageAction.DepositPersonal,PointId="storage-main",ItemId=weapon},storageRules);
        Check(!transferred.Items.Any(i=>i.Id==weapon)&&storage.Containers.Single().Items.Count==4,"storage deposit removes exactly the complete source tree");
        storage=JsonConvert.DeserializeObject<S3StorageState>(JsonConvert.SerializeObject(storage));transferred=ExpeditionState.Decode(transferred.Encode());moved[transferred.CharacterId]=transferred;
        S3StorageRules.Apply(society,storage,moved,transferred.CharacterId,Guid.NewGuid(),Now+1,new S3StorageCommand{Action=S3StorageAction.WithdrawPersonal,PointId="storage-main",ItemId=weapon},storageRules);
        Check(transferred.S3ExportTree(weapon).Stamp()==transferStamp&&storage.Containers.Single().Items.Count==0,"storage checkpoint and withdraw preserve UID/bolt/chamber/ammo");
        var buyer=ExpeditionState.Create(Guid.NewGuid(),0,0,0);buyer.Money=200000;var auctionActors=new Dictionary<Guid,ExpeditionState>{{transferred.CharacterId,transferred},{buyer.CharacterId,buyer}};var auction=S3Auction.Create("test");auction.Settings.DurationsSeconds=new long[]{100};
        var listed=S3Auction.List(auction,auctionActors,transferred.CharacterId,weapon,S3AuctionKind.FixedPrice,100,100,100,Now,Guid.NewGuid());var lot=auction.Lots.Single();
        Check(!transferred.Items.Any(i=>i.Id==weapon)&&lot.Item.Stamp()==transferStamp,"auction escrow retains loaded weapon state and removes source UID");
        auction=JsonConvert.DeserializeObject<S3AuctionState>(JsonConvert.SerializeObject(auction));lot=auction.Lots.Single();S3Auction.BuyNow(auction,auctionActors,buyer.CharacterId,lot.Id,lot.Version,Now+1,Guid.NewGuid());S3Auction.Collect(auction,auctionActors,buyer.CharacterId,lot.Id,lot.Version,Now+2,Guid.NewGuid());
        Check(buyer.S3ExportTree(weapon).Stamp()==transferStamp,"auction checkpoint buy and collect preserve complete weapon tree");Reject(()=>S3Auction.Collect(auction,auctionActors,buyer.CharacterId,lot.Id,lot.Version,Now+3,Guid.NewGuid()),"auction collection cannot duplicate M700 UID");
        var purchase=ExpeditionState.Create(Guid.NewGuid(),0,0,0);purchase.Money=200000;var purchaseActors=new Dictionary<Guid,ExpeditionState>{{purchase.CharacterId,purchase}};var basket=new[]{new S3PurchaseLine{CatalogId="M700",Quantity=1},new S3PurchaseLine{CatalogId="Ammo308",Quantity=6}};var pq=S3Economy.QuotePurchase(economy,purchaseActors,purchase.CharacterId,trader,basket,access,Now);int cash=purchase.Money;S3Economy.Buy(economy,purchaseActors,purchase.CharacterId,trader,basket,access,pq.Token,Now,Guid.NewGuid());
        Check(purchase.Items.Count(i=>i.Template==S1ItemTemplate.M700)==1&&purchase.Items.Where(i=>i.Template==S1ItemTemplate.Ammo308).Sum(i=>i.Quantity)==6&&purchase.Money==cash-pq.Total,"NPC creates complete empty M700 plus separately purchased .308 atomically");
        // The receipt lookup/replay boundary is exercised with an in-memory checkpoint only; DB unknown-outcome remains native T3.
        var retryState=Do(Weapon(),ExpeditionAction.OpenBolt);var op=Guid.NewGuid();var receipts=new Dictionary<Guid,byte[]>();
        retryState=S3WeaponRules.Propose(retryState,ExpeditionAction.LoadFixedRound,op);receipts[op]=S3WeaponReceipt.Encode(ExpeditionAction.LoadFixedRound,0,0,0,"Патрон снаряжён");
        retryState=ExpeditionState.Decode(retryState.Encode());receipts=JsonConvert.DeserializeObject<Dictionary<Guid,byte[]>>(JsonConvert.SerializeObject(receipts));int afterOne=retryState.ActiveLoadedAmmo;string replay=S3WeaponReceipt.Read(receipts[op],ExpeditionAction.LoadFixedRound,0,0,0);Check(replay=="Патрон снаряжён"&&retryState.ActiveLoadedAmmo==afterOne&&afterOne==1,"checkpoint receipt replay does not invoke a second proposal");
        var kitState=S3SpawnRules.CreateDefaultSettings(Guid.NewGuid());Check(!kitState.Kits.SelectMany(k=>k.Items).Any(i=>i.Template==S1ItemTemplate.M700||i.Template==S1ItemTemplate.Ammo308),"existing spawn kits do not issue M700");
        Check(S3WeaponCatalog.K1.Damage==55&&S3WeaponCatalog.K1.MuzzleSpeed==750&&S3WeaponCatalog.M700.Damage==80&&S3WeaponCatalog.M700.Penetration==45,"independent immutable ballistic profiles");
        Console.WriteLine("M700_PURE_PASS checks="+checks);
    }
}
