using DevGame.S1;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text;

internal sealed partial class Capture
{
    JObject Before= null!;
    readonly Dictionary<Guid,SortedSet<long>> entityVersions=new();
    void BindEntities(DevGame.World.Server.WorldTransactionResult receipt)
    {
        foreach(var v in receipt.Entities){
            Need(v.Version>0&&(Docs.Keys.Any(n=>D(World,"s3-"+n)==v.Id)||History.Any(h=>(string?)h["id"]==v.Id.ToString("D"))),"ATOMIC_RECEIPT_ENTITY_SCOPE_VERSION");
            if(!entityVersions.TryGetValue(v.Id,out var versions))entityVersions[v.Id]=versions=new();
            Need(versions.Add(v.Version),"EACH_NEW_ENTITY_VERSION_HAS_ONE_COMMIT");
        }
    }
    JObject OldDoc(string name)=>(JObject)Before["documents"]![name]!["typed_state"]!;
    JObject NowDoc(string name)=>(JObject)Docs[name]["typed_state"]!;
    Guid Op(int role,string label)=>Guid.Parse((string)Input["operations"]![$"{role}:{label}"]!);
    JObject Step(int role,string label,bool rejected=false)
    {
        var row=Input["native_steps"]![$"{role}:{label}"]!;var sample=(JObject)row["sample"]!;
        Need((long)row["metadata"]!["sequence"]! == (long)sample["sequence"]!&&(bool)sample["complete"]!&&(bool)sample["ready"]!
            &&(string?)sample["status"]==(rejected?"response_error":"response_received"),"AUTHENTIC_NATIVE_STEP_ACK_STATUS");
        var reply=(JObject)sample["response"]!;double received=(double)sample["response_received_unix_seconds"]!,stamp=(double)sample["unix_seconds"]!;
        Need((string?)reply["server"]==World.ToString("D")&&(string?)sample["owner_public_id"]==States[role].PublicCharacterId
            &&received>0&&stamp-received is >=0 and <=3,"NATIVE_ACK_OWNER_SERVER_FRESH_AT_CAPTURE");return reply;
    }
    string Intent(Guid op,string action,JObject args)=>Hash(Encoding.UTF8.GetBytes(new JObject{["server"]=World.ToString("D"),["operation"]=op.ToString("D"),["action"]=action,["args"]=args}.ToString(Formatting.None)));
    async Task Receipt(int role,string label,string nativeLabel,string action,JObject args)
    {
        Guid op=Op(role,label);var ack=Step(role,nativeLabel);Need((string?)ack["operation"]==op.ToString("D")&&string.IsNullOrEmpty((string?)ack["error"]),"NATIVE_MUTATION_OPERATION_ACK");
        await DurableReceipt(role,op,action,args);
    }
    async Task DurableReceipt(int role,Guid op,string action,JObject args)
    {
        Need(Ledger.TryGetValue(op,out var row)&&(string?)row["actor"]==States[role].CharacterId.ToString("D")&&(bool)row["world_receipt"]!,"DURABLE_ONCE_OWN_WORLD_LEDGER");
        var single=await Store.LoadOperationAsync(World,op,Deadline.Token);var world=await Store.LoadWorldOperationAsync(World,op,Deadline.Token);
        Need(single!=null&&world!=null&&single.CharacterId==States[role].CharacterId&&world.ActorCharacterId==single.CharacterId
            &&single.Version==(long)row!["version"]!&&single.Result.SequenceEqual(world.Result)&&world.Characters.Single(v=>v.Id==single.CharacterId).Version==single.Version,"PRODUCTION_WORLD_RECEIPT_DECODER_ACTOR_VERSION");
        var result=JObject.Parse(Encoding.UTF8.GetString(world!.Result));Need(result.Count==3&&(string?)result["kind"]=="S3_INTENT_1"&&(string?)result["intent"]==Intent(op,action,args),"EXACT_REAL_PAYLOAD_INTENT_HASH");
        Need(world.Characters.All(v=>States.Values.Any(s=>s.CharacterId==v.Id)&&v.Version<=(long)Snapshot["characters"]![States.Single(s=>s.Value.CharacterId==v.Id).Key.ToString()]!["version"]!),"ATOMIC_RECEIPT_AFFECTED_CHARACTER_VERSIONS");
        BindEntities(world);
    }
    async Task StockClockReceipt(Guid operation,JObject row)
    {
        Guid actor=Guid.Parse((string)row["actor"]!);
        var single=await Store.LoadOperationAsync(World,operation,Deadline.Token);var receipt=await Store.LoadWorldOperationAsync(World,operation,Deadline.Token);
        byte[] tag=Encoding.UTF8.GetBytes("S2_STOCK_CLOCK_SAVED");
        Need(single!=null&&receipt!=null&&single.CharacterId==actor&&receipt.ActorCharacterId==actor&&single.Version==(long)row["version"]!
            &&single.Result.SequenceEqual(tag)&&receipt.Result.SequenceEqual(tag)&&Hash(tag)=="01e1e81dd8c061673061ed97b481ef96567b4adec036256ab4105bb3237e7547","EXACT_PRODUCTION_STOCK_CLOCK_RESULT_BYTES_ACTOR");
        Need(receipt!.Characters.Count==1&&receipt.Characters[0].Id==actor&&receipt.Characters[0].Version==single!.Version
            &&single.Version>0&&single.Version<=(long)Snapshot["characters"]![States.Single(s=>s.Value.CharacterId==actor).Key.ToString()]!["version"]!&&receipt.Entities.Count is >=1 and <=2&&receipt.Entities.Select(e=>e.Id).Distinct().Count()==receipt.Entities.Count,"STOCK_CLOCK_ONE_ACTOR_TWO_ENTITY_BOUND");
        foreach(var v in receipt.Entities){
            var entity=await Store.ReadEntityAsync(World,v.Id,Deadline.Token);
            Need(entity!=null&&!entity.Tombstone&&entity.FormatVersion==2&&(entity.Kind is "npc-stock" or "harvest")&&v.Version>0&&entity.Version>=v.Version,"STOCK_CLOCK_TYPED_ENTITY_KIND_FORMAT_VERSION_NO_NAMED_DOCUMENT");
        }
    }
    async Task CalendarEconomy()
    {
        var metadata=(JObject)Input["calendar_metadata"]!;var rows=(JArray)metadata["rows"]!;
        Need((string?)metadata["startup_readonly"]=="on"&&(string?)metadata["transaction_readonly"]=="on"&&rows.Count==2,"SEALED_TWO_READONLY_CALENDAR_RECEIPTS");
        var page=await Store.ReadCharactersPageAsync(World,null,1,Deadline.Token);
        Need(page.Count==1&&!States.Values.Any(s=>s.CharacterId==page[0].CharacterId),"SOURCE_FIRST_DB_CALENDAR_CARRIER_OUTSIDE_SIX");
        var carrier=ExpeditionState.Decode(page[0].Snapshot.State);carrier.Validate();Need(carrier.CharacterId==page[0].CharacterId&&carrier.SourceFormat==page[0].Snapshot.FormatVersion,"CALENDAR_CARRIER_CURRENT_TYPED_IDENTITY_NO_OLD_BODY_CLAIM");
        var expected=OldDoc("economy").ToObject<S3EconomyState>()!;long initialVersion=(long)Before["documents"]!["economy"]!["version"]!;
        var operations=new HashSet<Guid>();double previous=(double)Before["captured_unix"]!;
        await using var db=await Open("DEVGAME_WORLD_DATABASE","world");
        for(int index=0;index<rows.Count;index++){
            var row=rows[index];Guid operation=Guid.Parse((string)row["operation_id"]!),actor=Guid.Parse((string)row["character_id"]!);double committed=(double)row["committed_unix"]!;
            Need(operation!=Guid.Empty&&operations.Add(operation)&&actor==carrier.CharacterId&&(bool)row["has_world_receipt"]!&&double.IsFinite(committed)&&committed>previous&&committed<=(double)Snapshot["captured_unix"]!,"EXACT_ORDERED_CALENDAR_OPERATIONS_ACTOR_TIMES");previous=committed;
            await using var command=new Npgsql.NpgsqlCommand("SELECT encode(sha256(convert_to(to_jsonb(o)::text,'UTF8')),'hex') FROM devgame_world.operations o WHERE server_id=@world AND operation_id=@operation AND character_id=@actor",db);
            command.Parameters.AddWithValue("world",World);command.Parameters.AddWithValue("operation",operation);command.Parameters.AddWithValue("actor",actor);
            Need((string?)(await command.ExecuteScalarAsync(Deadline.Token))==(string?)row["row_sha256"],"CALENDAR_FULL_DURABLE_ROW_SHA_INCLUDES_COMMIT_TIME");
            var single=await Store.LoadOperationAsync(World,operation,Deadline.Token);var receipt=await Store.LoadWorldOperationAsync(World,operation,Deadline.Token);byte[] bytes=Convert.FromBase64String((string)row["result_base64"]!);
            var result=JObject.Parse(Encoding.UTF8.GetString(bytes));Need(result.Count==3&&(string?)result["kind"]=="S3_INTENT_1"&&(string?)result["intent"]=="calendar:"+operation.ToString("D")&&(string?)result["message"]=="Календарные сроки обработаны"&&JToken.DeepEquals(result,row["typed_result"]),"EXACT_CALENDAR_RESULT_KIND_INTENT_MESSAGE_BYTES");
            Need(single!=null&&receipt!=null&&single.CharacterId==actor&&receipt.ActorCharacterId==actor&&single.Version==(long)row["version"]!&&single.Result.SequenceEqual(bytes)&&receipt.Result.SequenceEqual(bytes)
                &&receipt.Characters.Count==1&&receipt.Characters[0].Id==actor&&receipt.Characters[0].Version==single.Version&&single.Version>0&&single.Version<=page[0].Snapshot.Version,"PRODUCTION_CALENDAR_ACTOR_CHARACTER_COMMITTED_VERSION");
            Need(receipt!.Entities.Count==1&&receipt.Entities[0].Id==D(World,"s3-economy")&&receipt.Entities[0].Version==initialVersion+index+1,"CALENDAR_ONLY_ECONOMY_EXACT_TWO_ENTITY_VERSIONS");BindEntities(receipt);
            Need(S3Economy.Maintain(expected,(long)Math.Floor(committed)),"TWO_TRUE_PRODUCTION_ECONOMY_MAINTAIN_TRANSITIONS");
            Need((string?)(await command.ExecuteScalarAsync(Deadline.Token))==(string?)row["row_sha256"],"CALENDAR_ROW_STABLE_AFTER_PRODUCTION_RECEIPT_READS");
        }
        Need((long)Docs["economy"]["version"]! == initialVersion+2&&JToken.DeepEquals(JToken.Parse(JsonConvert.SerializeObject(expected)),NowDoc("economy")),"FULL_ECONOMY_EXACT_AFTER_TWO_ACTUAL_CALENDAR_COMMITS");
        Save("calendar-maintenance-binding.json",new{operations=2,source_first_db_carrier=true,carrier_outside_six=true,old_carrier_body_baseline_claimed=false,full_economy_exact=true});
    }
    async Task Absent(int role,string label,string nativeLabel,string fragment)
    {
        Guid op=Op(role,label);var ack=Step(role,nativeLabel,true);
        Need((string?)ack["operation"]==op.ToString("D")&&((string?)ack["error"]??"").Contains(fragment,StringComparison.OrdinalIgnoreCase),"EXACT_REJECTION_OPERATION_REASON");
        Need(!Ledger.ContainsKey(op)&&await Store.LoadOperationAsync(World,op,Deadline.Token)==null&&await Store.LoadWorldOperationAsync(World,op,Deadline.Token)==null,"REJECTION_HAS_NO_SUCCESS_RECEIPT");
    }
    internal async Task VerifyAfter()
    {
        Save("typed-after-observed.json",Snapshot);Before=(JObject)Input["before"]!;
        Need((string?)Before["mode"]=="before"&&(string?)Before["run_id"]==Run&&(string?)Before["server_id"]==World.ToString("D")&&(bool)Before["readonly_verified"]!,"SAME_IMMUTABLE_BEFORE_CHAIN");
        var baseline=States.Keys.ToDictionary(k=>k,k=>ExpeditionState.Decode(Convert.FromBase64String((string)Before["characters"]![k.ToString()]!["state_base64"]!)));
        var native=Input["native"]!;var dissolve=Input["dissolve_native"]!;var preRace=Input["pre_race_native"]!;
        Need((string?)native["status"]=="NATIVE_A1_ONLY_TYPED_PENDING"&&(string?)dissolve["status"]=="FAILED"&&(string?)dissolve["cases"]?["dissolve"]?["native"]=="passed"
            &&(string?)dissolve["failure"]=="UNREVIEWED_ARRIVAL_ANCHOR"&&(string?)preRace["failure"]=="UNREVIEWED_ARRIVAL_ANCHOR","THREE_AUTHENTIC_LINKED_SEGMENTS_NOT_SINGLE_NATIVE_PASS");
        double d1Elapsed=(double)dissolve["elapsed_seconds"]!,preElapsed=(double)preRace["elapsed_seconds"]!;
        Need(double.IsFinite(d1Elapsed)&&double.IsFinite(preElapsed)&&d1Elapsed is >0 and <=600&&preElapsed is >0 and <=600,"PRIOR_SEGMENTS_FINITE_BOUNDED");
        int winner=(int)native["cases"]!["race"]!["winner_ordinal"]!,loser=winner==11?12:11;
        Need((winner is 11 or 12)&&(double)native["elapsed_seconds"]! is >0 and <=600,"ACTUAL_NATIVE_WINNER_AND_BOUND");
        Guid root=Guid.Parse((string)((JArray)Input["bindings"]!["rifle_tree_before"]!).Single(i=>(string?)i["template"]=="Rifle")["uid"]!);
        var tree=baseline[10].S3ExportTree(root);var expected=baseline.ToDictionary(p=>p.Key,p=>p.Value.Copy());
        expected[10].S3RemoveTree(root);expected[winner].S3ImportTree(tree);expected[10].Money=10940;expected[winner].Money=9000;
        foreach(int role in States.Keys)Need(JToken.DeepEquals(Core(States[role]),Core(expected[role])),"FULL_BODY_ID_PUBLIC_ID_WALLET_XP_IDENTITY_UID_SINGLE_BITS");
        Need((string?)Snapshot["characters"]!["3"]!["state_sha256"]==(string?)Before["characters"]!["3"]!["state_sha256"],"ACTOR3_WITNESS_ENTIRE_STATE_UNCHANGED");
        var oldLedger=(JObject)Before["ledger"]!;Need(oldLedger.Properties().All(p=>Ledger.TryGetValue(Guid.Parse(p.Name),out var row)&&JToken.DeepEquals(row,p.Value)),"EVERY_HISTORICAL_TARGET_LEDGER_ROW_EXACT");
        var group=Input["bindings"]!["group_before"]!;string gid=(string)group["Id"]!,room=(string)Input["bindings"]!["group_room_before"]!["Id"]!;
        var society=(JObject)NowDoc("society").DeepClone();var changed=(JObject)((JArray)society["Groups"]!).Single(g=>(string?)g["Id"]==gid);
        var expectedGroup=(JObject)group.DeepClone();expectedGroup["Dissolved"]=true;expectedGroup["TreasuryFunding"]=false;expectedGroup["TreasuryBalance"]=0;expectedGroup["PendingRefunds"]=0;
        foreach(string key in new[]{"Members","Invitations","Applications"})expectedGroup[key]=new JArray();expectedGroup["DissolvedUnixSeconds"]=changed["DissolvedUnixSeconds"];
        Need((long)changed["DissolvedUnixSeconds"]! >= Math.Floor((double)Before["captured_unix"]!)&&(long)changed["DissolvedUnixSeconds"]! <= Math.Floor((double)Snapshot["captured_unix"]!)&&JToken.DeepEquals(changed,expectedGroup),"ONLY_INTENDED_DISSOLVE_GROUP_CHANGES");changed.Replace(group.DeepClone());
        var forfeit=((JArray)society["Audit"]!).Single(a=>(string?)a["OperationId"]==Op(1,"dissolve-125").ToString("D"));
        Need((string?)forfeit["Reason"]=="dissolve-forfeit"&&(long)forfeit["Delta"]! == -125&&(long)forfeit["BalanceAfter"]! == 0&&(long)forfeit["PendingAfter"]! == 0&&(string?)forfeit["GroupId"]==gid&&(string?)forfeit["ActorId"]==States[1].CharacterId.ToString("D")&&(string?)forfeit["RecipientId"]==Guid.Empty.ToString("D")&&(long)forfeit["UnixSeconds"]! == (long)changed["DissolvedUnixSeconds"]!,"EXACT_125_FORFEIT_AUDIT");forfeit.Remove();
        Need(JToken.DeepEquals(society,OldDoc("society")),"SOCIETY_HISTORY_CONTACTS_RANKS_ALL_OTHER_FIELDS_EXACT");
        var storage=(JObject)OldDoc("storage").DeepClone();((JObject)((JArray)storage["Bunkers"]!).Single(b=>(string?)b["Id"]==room))["Closed"]=true;
        foreach(var eq in ((JArray)storage["Equipment"]!).Where(e=>(string?)e["BunkerId"]==room)){eq["BunkerId"]=Guid.Empty.ToString("D");eq["Slot"]=-1;eq["PlacementOwnerLeft"]=false;}
        var afterStorage=(JObject)NowDoc("storage").DeepClone();var newStorageOps=new[]{"deposit-obligation","withdraw-obligation","dissolve-group-room-enter","dissolve-exit-before-close-exit"}.Select(l=>Op(1,l)).ToHashSet();
        var audit=(JArray)afterStorage["Audit"]!;var extraAudit=audit.Where(a=>newStorageOps.Contains(Guid.Parse((string)a["OperationId"]!))).ToArray();
        Need(extraAudit.Length==4&&extraAudit.All(a=>(string?)a["ActorId"]==States[1].CharacterId.ToString("D")&&(long)a["Amount"]! == 0),"FOUR_ORDINARY_STORAGE_AUDITS_NO_FEE");foreach(var a in extraAudit)a.Remove();
        Need(JToken.DeepEquals(afterStorage,storage),"GROUP_ROOM_CLOSED_PERSONAL_ROOM_EQUIPMENT_LEASE_OWNER_FULL_STORAGE_EXACT");
        var auction=NowDoc("auction").ToObject<S3AuctionState>()!;var oldAuction=OldDoc("auction").ToObject<S3AuctionState>()!;
        Guid lotId=D(Op(10,"list"),"s3-auction-lot");var lot=auction.Lots.Single(l=>l.Id==lotId);var quote=Step(10,"list-quote")["detail"]!["service"]!;
        for(int part=0;part<2;part++){
            var rows=(JArray)Input["traces"]![part==0?"server-race-trace.json":"server-buy-replay-trace.json"]!;
            Need(rows.Count==6&&rows.Select(r=>(int)r["sequence"]!).SequenceEqual(Enumerable.Range(part*6+1,6)),"TWELVE_FRESH_SERVER_PHASE_SEQUENCES");
            foreach(int role in new[]{11,12}){
                var pair=rows.Where(r=>(string?)r["operation"]==Op(role,"buy").ToString("D")).ToArray();
                Need(pair.Select(r=>(string?)r["phase"]).SequenceEqual(new[]{"enqueue","lane_start","terminal"}),"EXACT_SERVER_PHASES_PER_ACTOR");
                string actorHash=Hash(Encoding.UTF8.GetBytes($"s3-qa-auction-race-actor-v1:{Run}:{World:D}:{States[role].CharacterId:D}"));
                string lotHash=Hash(Encoding.UTF8.GetBytes($"s3-qa-auction-race-lot-v1:{Run}:{World:D}:{lotId:D}"));
                Need(pair.All(r=>(string?)r["run_id"]==Run&&(string?)r["purpose"]=="devgame-s3-qa-v1"&&(int)r["protocol"]! == 204&&(string?)r["actor_hash"]==actorHash&&(string?)r["lot_hash"]==lotHash
                    &&(string?)r["profile"]=="s3.0.0-dev"&&(int)r["version"]! == 1&&(string?)r["payload_sha256"]==Intent(Op(role,"buy"),"auction-buy",new JObject{["lot"]=lotId.ToString("D"),["version"]=1})),"TRACE_BINDS_REAL_ACTOR_LOT_PAYLOAD");
            }
            if(part==0)Need(rows.Where(r=>(string?)r["phase"]=="enqueue").Max(r=>(int)r["sequence"]!)<rows.Where(r=>(string?)r["phase"]=="terminal").Min(r=>(int)r["sequence"]!)&&(int)rows.Where(r=>(string?)r["phase"]=="enqueue").Last()["queue_depth_before"]! >=1,"ACTUAL_SERVER_ACCEPTED_OVERLAP");
        }
        Need(lot.SellerId==States[10].CharacterId&&lot.WinnerId==States[winner].CharacterId&&lot.RecipientId==lot.WinnerId&&lot.ListingOperationId==Op(10,"list")&&lot.SettlementOperationId==Op(winner,"buy"),"ACTUAL_LOT_OWNERS_OPERATIONS");
        Need(lot.Kind==S3AuctionKind.FixedPrice&&lot.Status==S3AuctionStatus.Issued&&lot.Outcome==S3AuctionOutcome.Sold&&lot.Item==null&&lot.Version==4&&lot.InitialPrice==1000&&lot.FinalPrice==1000
            &&lot.ListingFee==(int)quote["Personal"]!&&lot.ListingFee==S3Money.Fee(1000,oldAuction.Settings.ListingFeePercent)&&lot.SaleFee==S3Money.Fee(1000,lot.SavedSaleFeePercent)&&lot.SavedSaleFeePercent==oldAuction.Settings.SaleFeePercent&&lot.SaleFee==50&&lot.ListingFee==10&&lot.EscrowsReleased&&lot.Escrows.Count==1&&lot.Escrows[lot.WinnerId]==1000,"EXACT_FEES_60_TERMINAL_ISSUED_LOT");
        var pendingAuction=NowDoc("auction").ToObject<S3AuctionState>()!;var pendingLot=pendingAuction.Lots.Single(l=>l.Id==lotId);
        pendingLot.Status=S3AuctionStatus.Pending;pendingLot.Item=tree;pendingLot.Version=2;pendingLot.ArrivalWarningDeliveredUnixSeconds=0;
        long warningStamp=lot.ArrivalWarningDeliveredUnixSeconds;
        var warning=S3Auction.StorageWarnings(pendingAuction,States[winner].CharacterId,warningStamp).Single(w=>w.LotId==lotId&&w.Kind==S3StorageWarningKind.Arrival);
        var sample=Input["native_steps"]![$"{winner}:winner-replay"]!["sample"]!;
        var paint=((JArray)sample["warning_paint"]!["entries"]!).Single(w=>(string?)w["lot"]==lotId.ToString("D")&&(int)w["kind"]! == (int)S3StorageWarningKind.Arrival);
        Need((bool)paint["actualRepaint"]!&&(bool)paint["focused_at_repaint"]!&&!(bool)paint["blocks"]!&&(long)paint["repaint_events"]!>0&&(string?)paint["token"]==warning.DeliveryToken
            &&warningStamp>=Math.Floor((double)paint["first_unix_seconds"]!)&&warningStamp<=Math.Floor((double)sample["unix_seconds"]!),"ACTUAL_NONBLOCKING_REPAINT_TOKEN_AND_TYPED_DELIVERY_STAMP");
        var warningArgs=new JObject{["lot"]=lotId.ToString("D"),["kind"]=(int)S3StorageWarningKind.Arrival,["token"]=warning.DeliveryToken};
        Guid warningOp=Ledger.Single(p=>!oldLedger.ContainsKey(p.Key.ToString("D"))&&(string?)p.Value["actor"]==States[winner].CharacterId.ToString("D")&&p.Value["result"] is JObject wr
            &&(string?)wr["intent"]==Intent(p.Key,"warning-delivered",warningArgs)&&(string?)wr["message"]=="Доставка предупреждения устойчиво зафиксирована").Key;
        await DurableReceipt(winner,warningOp,"warning-delivered",warningArgs);
        S3Auction.ConfirmStorageWarningDelivered(pendingAuction,States[winner].CharacterId,lotId,S3StorageWarningKind.Arrival,warning.DeliveryToken,warningStamp,warningOp);
        Need(pendingLot.Version==3&&((JArray)Step(winner,"winner-replay")["lots"]!).Single(l=>(string?)l["id"]==lotId.ToString("D"))["version"]!.Value<long>()==3,"PUBLIC_PENDING_VERSION_THREE_AFTER_REAL_WARNING_COMMIT");
        var receiver=baseline[winner].Copy();receiver.Money=9000;
        S3Auction.Collect(pendingAuction,new Dictionary<Guid,ExpeditionState>{{receiver.CharacterId,receiver}},receiver.CharacterId,lotId,3,(long)Math.Floor((double)Input["native_steps"]![$"{winner}:collect"]!["sample"]!["response_received_unix_seconds"]!),Op(winner,"collect"));
        Need(JToken.DeepEquals(JToken.Parse(JsonConvert.SerializeObject(pendingLot)),JToken.Parse(JsonConvert.SerializeObject(lot))),"PRODUCTION_WARNING_TWO_TO_THREE_COLLECT_THREE_TO_FOUR_EXACT_LOT");
        var normalizedAuction=(JObject)NowDoc("auction").DeepClone();((JArray)normalizedAuction["Lots"]!).Single(l=>(string?)l["Id"]==lotId.ToString("D")).Remove();Need(JToken.DeepEquals(normalizedAuction,OldDoc("auction")),"ONLY_ONE_NEW_LOT_OTHER_AUCTION_PENDING_CREDITS_EXACT");
        var cupboard=((JArray)Input["bindings"]!["equipment_before"]!).Single(e=>(int)e["Kind"]! == 0);string equipment=(string)cupboard["Id"]!,cloth=(string)Input["bindings"]!["cloth_before"]!["uid"]!;
        await Receipt(1,"deposit-obligation","deposit-obligation","storage",new JObject{["command"]="DepositCupboard",["equipment"]=equipment,["item"]=cloth});
        await Receipt(1,"withdraw-obligation","withdraw-obligation","storage",new JObject{["command"]="WithdrawCupboard",["equipment"]=equipment,["item"]=cloth});
        await Receipt(1,"dissolve-group-room-enter","dissolve-group-room-enter","storage",new JObject{["command"]="EnterBunker",["bunker"]=room,["point"]="shared"});
        await Receipt(1,"dissolve-exit-before-close-exit","dissolve-exit-before-close-exit","storage",new JObject{["command"]="ExitBunker"});
        await Receipt(1,"dissolve-125","dissolve-125","society",new JObject{["command"]="Dissolve",["group"]=gid});
        var listingArgs=(JObject)quote["Args"]!.DeepClone();listingArgs["token"]=quote["Token"]!;
        await Receipt(10,"list-quote","list-quote","service-quote",new JObject{["action"]="auction-list",["params"]=quote["Args"]!.DeepClone()});
        await Receipt(10,"list","list","auction-list",listingArgs);await Receipt(winner,"buy","barrier-buy","auction-buy",new JObject{["lot"]=lotId.ToString("D"),["version"]=1});
        await Receipt(winner,"collect","collect","auction-collect",new JObject{["lot"]=lotId.ToString("D"),["version"]=3});
        await Absent(1,"reject-nonempty","reject-nonempty","Все шкафы должны быть пусты");await Absent(1,"closed-room-reject","closed-room-reject","закрыт");await Absent(loser,"buy","barrier-buy","Версия");
        Need((bool)Step(1,"dissolve-replay")["replayed"]!&&(bool)Step(winner,"winner-replay")["replayed"]!&&(bool)Step(winner,"collect-replay")["replayed"]!,"ACTUAL_SAVED_REPLAY_ACKS_NO_NEW_OPERATIONS");
        var required=new[]{Op(1,"deposit-obligation"),Op(1,"withdraw-obligation"),Op(1,"dissolve-group-room-enter"),Op(1,"dissolve-exit-before-close-exit"),Op(1,"dissolve-125"),Op(10,"list-quote"),Op(10,"list"),Op(winner,"buy"),warningOp,Op(winner,"collect")}.ToHashSet();
        var clocks=new HashSet<Guid>();var arrivals=new Dictionary<Guid,int>();int stockClocks=0;
        var expectedArrivals=new Dictionary<Guid,int>{{States[1].CharacterId,1},{States[10].CharacterId,3},{States[11].CharacterId,2},{States[12].CharacterId,1}};
        foreach(var p in Ledger.Where(p=>!oldLedger.ContainsKey(p.Key.ToString("D"))&&!required.Contains(p.Key)&&(bool)p.Value["world_receipt"]!)){
            var result=p.Value["result"] as JObject;
            if(result==null){await StockClockReceipt(p.Key,p.Value);stockClocks++;Need(stockClocks<=42,"ACTUAL_FROZEN_STOCK_CLOCK_COUNT_BOUND");continue;}
            Need(result.Count==3&&(string?)result["kind"]=="S3_INTENT_1","NEW_WORLD_RESULT_TYPED_KIND");
            Guid actor=Guid.Parse((string)p.Value["actor"]!);Need(expectedArrivals.ContainsKey(actor),"EXTRA_WORLD_OPERATION_ONLY_ACTUALLY_ADMITTED_ACTOR");
            if((string?)result!["intent"]=="played-time:"+p.Key.ToString("D")){Need((string?)result["message"]=="Наигранное время сохранено","EXACT_CLOCK_RESULT");clocks.Add(p.Key);}
            else{Need((string?)result["intent"]==Intent(p.Key,"spawn-select",new JObject{["point"]="continue",["kit"]="base"}),"ONLY_NORMAL_CONTINUE_EXTRA_WORLD_ACTION");arrivals[actor]=arrivals.GetValueOrDefault(actor)+1;Need(arrivals[actor]<=expectedArrivals[actor],"NORMAL_CONTINUES_BOUNDED_BY_SEVEN_REAL_LEASES");}
            var receipt=await Store.LoadWorldOperationAsync(World,p.Key,Deadline.Token);var single=await Store.LoadOperationAsync(World,p.Key,Deadline.Token);
            Need(receipt!=null&&single!=null&&receipt.ActorCharacterId==actor&&single.CharacterId==actor&&single.Version==(long)p.Value["version"]!&&receipt.Result.SequenceEqual(single.Result)
                &&JToken.DeepEquals(JObject.Parse(Encoding.UTF8.GetString(receipt.Result)),result)&&receipt.Characters.Single(v=>v.Id==actor).Version==single.Version,"PRODUCTION_EXTRA_WORLD_RECEIPT_RESULT_ACTOR_VERSION");
            Need(receipt!.Characters.All(v=>States.Values.Any(s=>s.CharacterId==v.Id)&&v.Version<=(long)Snapshot["characters"]![States.Single(s=>s.Value.CharacterId==v.Id).Key.ToString()]!["version"]!),"CLOCK_CONTINUE_AFFECTED_CHARACTER_VERSIONS");BindEntities(receipt);
        }
        var progress=(JObject)NowDoc("progress").DeepClone();var oldProgress=OldDoc("progress");var oldOps=(JArray)oldProgress["ProcessedOperations"]!;var newOps=(JArray)progress["ProcessedOperations"]!;
        Need(newOps.Take(oldOps.Count).Select(x=>x.ToString()).SequenceEqual(oldOps.Select(x=>x.ToString()))&&newOps.Select(x=>x.ToString()).Distinct().Count()==newOps.Count
            &&newOps.Skip(oldOps.Count).Select(x=>Guid.Parse(x.ToString())).ToHashSet().SetEquals(clocks)&&(long)Docs["progress"]["version"]! == (long)Before["documents"]!["progress"]!["version"]!+clocks.Count,"EXACT_VERIFIED_CLOCK_OPERATIONS_AND_VERSION");
        foreach(int role in new[]{1,10,11,12}){string id=States[role].CharacterId.ToString("D");double elapsed=role==1?d1Elapsed:(double)native["elapsed_seconds"]!+(role==10?d1Elapsed+preElapsed:role==11?preElapsed:0);long old=(long)oldProgress["Characters"]![id]!["PlayedSeconds"]!,now=(long)progress["Characters"]![id]!["PlayedSeconds"]!;Need(now>=old&&now-old<=Math.Ceiling(elapsed),"BOUNDED_PLAYED_TIME_BY_ACTUAL_ROLE_SEGMENTS");progress["Characters"]![id]!["PlayedSeconds"]=old;}
        progress["ProcessedOperations"]=oldOps.DeepClone();Need(JToken.DeepEquals(progress,oldProgress),"ALL_QUEST_REWARD_RIGHT_PROVENANCE_EVENTS_XP_OTHER_PROGRESS_EXACT");
        await CalendarEconomy();
        foreach(string name in new[]{"administration","spawn"})Need(JToken.DeepEquals(Docs[name],Before["documents"]![name]),"UNTOUCHED_NAMED_DOCUMENT_EXACT");
        foreach(string name in Docs.Keys){long start=(long)Before["documents"]![name]!["version"]!,end=(long)Docs[name]["version"]!;entityVersions.TryGetValue(D(World,"s3-"+name),out var versions);Need(end>=start&&end-start<=64&&(versions??new SortedSet<long>()).SequenceEqual(Enumerable.Range(1,(int)(end-start)).Select(i=>start+i)),"EVERY_NAMED_DOCUMENT_VERSION_BOUND_TO_ACTUAL_COMMIT");}
        var custody=History.SelectMany(h=>((JArray)h["body"]!["rows"]!).Select(r=>new{Header=h["body"]!,Row=r})).Where(r=>(string?)r.Header["kind"]=="auction-custody"&&(string?)r.Row["Lot"]?["Id"]==lotId.ToString("D")).ToArray();
        Need(custody.Length==1&&(string?)custody[0].Header["operation"]==Op(winner,"collect").ToString("D")&&JToken.DeepEquals(custody[0].Row["Item"],JToken.Parse(JsonConvert.SerializeObject(tree)))&&JToken.DeepEquals(custody[0].Row["Lot"],JToken.Parse(JsonConvert.SerializeObject(lot))),"EXACT_ONCE_ARCHIVED_ORIGINAL_TREE_CUSTODY");
        foreach(var old in (JArray)Before["history"]!)Need(History.Any(h=>(string?)h["id"]==(string?)old["id"]&&(string?)h["sha256"]==(string?)old["sha256"]),"HISTORICAL_CUSTODY_SOCIETY_PAGES_UNCHANGED");
        Need(clocks.Count==24&&arrivals.Values.Sum()==4&&stockClocks==42,"EIGHTY_ACTUAL_WORLD_RECEIPTS_EXACTLY_TEN_BUSINESS_TWENTYFOUR_CLOCK_FOUR_CONTINUE_FORTYTWO_STOCK");
        Save("new-world-receipt-classes.json",new{business=required.Count,played_time=clocks.Count,normal_continue=arrivals.Values.Sum(),stock_clock=stockClocks,stock_historical_payload_exact_claimed=false});
        Save("linked-segments.json",new{mode="linked-native-continuation",dissolve_original_status=(string?)dissolve["status"],pre_race_original_status=(string?)preRace["status"],a1_actual_status=(string?)native["status"],expected_native_leases=7,uninterrupted_native_pass=false});
    }
}
