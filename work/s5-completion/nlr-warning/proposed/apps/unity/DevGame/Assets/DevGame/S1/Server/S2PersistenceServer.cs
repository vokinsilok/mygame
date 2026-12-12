using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.World.Server;
using DevGame.S2.Communication;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static bool UncertainStoreFailure(Exception e) => e is System.IO.IOException || e is TimeoutException || e is TaskCanceledException || NpgsqlWorldStore.IsTransientFailure(e);
        async Task<WorldTransactionResult> CommitWorldDurableAsync(WorldTransaction request,System.Threading.CancellationToken token)
        {
            int attempts=0;
            while(true){
                try{var committed=await store.CommitWorldAsync(request,token);S3QaWeaponFault.AfterStoreSuccess(request,committed);return committed;}
                catch(Exception e)when(UncertainStoreFailure(e)&&!token.IsCancellationRequested){attempts++;if(attempts==2)Debug.LogWarning("S2_WORLD_COMMIT_OUTCOME_PENDING");await Task.Delay(Math.Min(2000,250*attempts),token);}
            }
        }
        async Task<CommitResult> CommitCharacterDurableAsync(CharacterCommit request,System.Threading.CancellationToken token)
        {
            int attempts=0;
            while(true){
                try{return await store.CommitAsync(request,token);}
                catch(Exception e)when(UncertainStoreFailure(e)&&!token.IsCancellationRequested){attempts++;if(attempts==2)Debug.LogWarning("S2_CHARACTER_COMMIT_OUTCOME_PENDING");await Task.Delay(Math.Min(2000,250*attempts),token);}
            }
        }
        bool SpendMovementStamina(Session s,float amount)
        {
            if(s.Busy||HasQueuedCombat(s)||s.Closing||s.State==null||s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping||float.IsNaN(amount)||float.IsInfinity(amount)||amount<0||s.State.Vitals.Stamina<amount)return false;
            var next=s.State.Copy();next.Vitals.Stamina-=amount;next.Validate();s.State=next;s.SimulationDirty=true;s.Player.Project(next,s.Player.Message.Value.ToString());return true;
        }
        async Task FreezeDetached(Session s)
        {
            // Resolve an already durable warning before retiring the body from this world.
            // Disconnect never resets or discards the original deadline.
            if(s.NlrDurableWarning!=null){CheckDurableNlr(s);return;}
            s.Freezing=true;
            try{if(!await SavePose(ulong.MaxValue,s)){s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+1;return;}if(s.Player!=null){var obj=s.Player.GetComponent<NetworkObject>();if(obj.IsSpawned){obj.Despawn(true);ForgetS4Despawn(obj);}else Destroy(s.Player.gameObject);s.Player=null;}var entry=sessions.FirstOrDefault(v=>v.Value==s);if(entry.Value!=null)sessions.Remove(entry.Key);}
            finally{s.Freezing=false;}
        }
        void CheckNlr(Session s,double now) => CheckDurableNlr(s);
        async Task BanNlr(Session s,bool restoredOffline=false)
        {
            s.Busy=true;bool close=true;
            try{
                // Один intent на текущее тело. Snapshot/время фиксируются до первого await,
                // чтобы ожидание I/O не меняло причину, место и время санкционной смерти.
                string accountText=s.Ticket==null?null:(string)s.Ticket["account_id"];
                string ticketServer=s.Ticket==null?null:(string)s.Ticket["server_id"];
                Guid account=s.Character;
                bool trustedColdRestore=restoredOffline&&!game.Network.IsListening&&!s3Ready&&s.Player==null&&
                    s.State!=null&&s.State.CharacterId==s.Character&&!sessions.Values.Contains(s);
                if(!trustedColdRestore&&(!Guid.TryParse(accountText,out account)||account==Guid.Empty||account!=s.Character||
                    ticketServer!=serverId||!Guid.TryParse(ticketServer,out var ticketWorld)||ticketWorld!=worldId))
                    throw new InvalidDataException("S5_NLR_SANCTION_ADMISSION_BINDING");
                var warning=s.NlrDurableWarning;
                if(warning==null||warning.World!=worldId||warning.Character!=s.Character||warning.Body!=s.State.BodyId||
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()<warning.DeadlineUnixMilliseconds){close=false;return;}
                warning.Validate();
                var utc=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                long now=utc.ToUnixTimeSeconds();var state=s.State.Copy();Capture(s,state);
                var zones=state.NlrZones.Where(z=>z.ActiveUnixSeconds<=now&&z.ExpiresUnixSeconds>now&&
                    Vector3.Distance(new Vector3(state.X,state.Y,state.Z),new Vector3(z.X,z.Y,z.Z))<300).ToArray();
                if(state.Vitals.Life==S2LifeState.Dead||zones.Length==0||s.NlrWarningStartedUnixSeconds<=0){close=false;return;}
                Guid operation=S1InventoryCatalog.DeterministicId(state.BodyId,"s5-nlr-sanction-v1");
                Guid corpseId=S1InventoryCatalog.DeterministicId(operation,"corpse");
                Guid banId=S1InventoryCatalog.DeterministicId(account,"s2-nlr-ban");
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                if(prior!=null){
                    RequireNlrSanctionReceipt(prior,account,s.Character,state.BodyId,operation,corpseId,banId);
                    await ReplayNlrSanction(s,operation,prior,corpseId);
                    var warningVersion=prior.Entities.FirstOrDefault(e=>e.Id==NlrWarningKey(s));
                    if(warningVersion!=null){s.NlrDurableVersion=warningVersion.Version;s.NlrDurableWarning=null;BindNlrWarningReceipt(s);}else s.NlrWarningLoaded=false;
                    return;
                }
                var existing=await store.ReadEntityAsync(worldId,banId,lifetime.Token);
                long until=checked(now+4*60*60);
                var receipt=new JObject{
                    ["kind"]="S5_NLR_SANCTION_1",["reason"]="NLR",["server_id"]=worldId.ToString("D"),
                    ["account_id"]=account.ToString("D"),["character_id"]=s.Character.ToString("D"),
                    ["body_id"]=state.BodyId.ToString("D"),["operation_id"]=operation.ToString("D"),["corpse_id"]=corpseId.ToString("D"),
                    ["warning_operation_id"]=warning.Operation.ToString("D"),
                    ["warning_started_unix_ms"]=warning.StartedUnixMilliseconds,
                    ["warning_deadline_unix_ms"]=warning.DeadlineUnixMilliseconds,
                    ["warning_started_unix"]=s.NlrWarningStartedUnixSeconds,
                    ["warning_position"]=new JObject{["x"]=s.NlrWarningPosition.x,["y"]=s.NlrWarningPosition.y,["z"]=s.NlrWarningPosition.z},
                    ["warning_zone_ids"]=new JArray(s.NlrWarningZoneIds.Select(id=>id.ToString("D"))),
                    ["death_unix"]=now,["violation_position"]=new JObject{["x"]=state.X,["y"]=state.Y,["z"]=state.Z},
                    ["violation_zones"]=new JArray(zones.Select(z=>new JObject{["death_operation_id"]=z.DeathOperationId.ToString("D"),
                        ["active_unix"]=z.ActiveUnixSeconds,["expires_unix"]=z.ExpiresUnixSeconds,["x"]=z.X,["y"]=z.Y,["z"]=z.Z,["radius"]=300})),
                    ["ban_until_unix"]=until};
                byte[] audit=Encoding.UTF8.GetBytes(receipt.ToString(Newtonsoft.Json.Formatting.None));
                var ban=new EntityWrite(banId,"world-ban",existing?.Version??0,1,audit,false,DateTimeOffset.FromUnixTimeSeconds(until));
                var dead=S2Rules.ProposeDamage(state,S2BodyPart.Head,500);
                // Обычные corpse/имущество/штраф/задержка/pending NLR и ban входят в ОДИН request.
                // capturePose=false: candidate уже содержит зафиксированный до await authority snapshot.
                await RegisterDeathLocked(s,dead,operation,additionalEntities:new[]{ban,NlrWarningWrite(s,warning,true)},resultReceipt:audit,deathUtc:utc,capturePose:false);
                s.NlrDurableVersion=checked(s.NlrDurableVersion+1);s.NlrDurableWarning=null;BindNlrWarningReceipt(s);
                Say(s,"Нарушение NLR: персонаж погиб; доступ к миру закрыт на4часа");
            }catch(Exception){s.NlrWarningLoaded=false;Debug.LogError("S2_NLR_PERSIST_FAILED");if(restoredOffline)throw;}finally{s.Busy=false;if(close&&s.Player!=null)Close(s.Player.OwnerClientId,s);}
        }
        void RequireNlrSanctionReceipt(WorldTransactionResult prior,Guid account,Guid character,Guid body,Guid operation,Guid corpse,Guid ban)
        {
            var receipt=JObject.Parse(new UTF8Encoding(false,true).GetString(prior.Result));
            long death=(long?)receipt["death_unix"]??0,until=(long?)receipt["ban_until_unix"]??0;
            if(prior.ActorCharacterId!=character||prior.Characters.Count!=1||prior.Characters[0].Id!=character||
                !prior.Entities.Any(e=>e.Id==corpse)||!prior.Entities.Any(e=>e.Id==ban)||
                (string)receipt["kind"]!="S5_NLR_SANCTION_1"||(string)receipt["reason"]!="NLR"||
                (string)receipt["server_id"]!=worldId.ToString("D")||(string)receipt["account_id"]!=account.ToString("D")||
                (string)receipt["character_id"]!=character.ToString("D")||(string)receipt["body_id"]!=body.ToString("D")||
                (string)receipt["operation_id"]!=operation.ToString("D")||(string)receipt["corpse_id"]!=corpse.ToString("D")||
                death<=0||until!=checked(death+4*60*60))
                throw new InvalidDataException("S5_NLR_SANCTION_RECEIPT_BINDING");
        }
        async Task ReplayNlrSanction(Session s,Guid operation,WorldTransactionResult prior,Guid corpseId)
        {
            // Сохранённый receipt — read/adopt, а не новый death proposal/commit/штраф.
            if(s3Ready){
                await s3Lane.WaitAsync(lifetime.Token);
                try{
                    var accepted=await ReloadS3EventCommit(prior.Characters.Select(c=>c.Id),prior,operation);
                    AcceptSurvivor(s,accepted.Characters[s.Character],accepted.Versions[s.Character],"Санкция NLR уже сохранена");
                }finally{s3Lane.Release();}
            }else{
                var saved=await store.LoadAsync(worldId,s.Character,lifetime.Token);
                if(saved==null||saved.Version<prior.Characters[0].Version)throw new InvalidDataException("S5_NLR_SANCTION_CHARACTER_MISSING_OR_OLDER");
                AcceptSurvivor(s,ExpeditionState.Decode(saved.State),saved.Version,"Санкция NLR уже сохранена");
            }
            var corpse=await store.ReadEntityAsync(worldId,corpseId,lifetime.Token);
            if(corpse!=null&&!corpse.Tombstone&&corpse.ExpiresAt>DateTimeOffset.UtcNow){DecodeStoredCorpse(corpse);corpses[corpseId]=corpse;}
        }
        async Task PrepareCharacter(Session session,bool created)
        {
            var state=session.State;
            var identity=await store.ReadIdentityByCharacterAsync(worldId,session.Character,lifetime.Token);
            if(!created&&!state.NeedsMigration&&!state.NeedsChamberMigration&&state.Craft==null&&identity!=null){await RestoreUnregisteredDeath(session);return;}
            if(state.Craft!=null)state=S2Rules.CancelCraft(state,state.Craft.Id);
            state=state.ProposeChamberMigration();
            Guid operation=created?S1InventoryCatalog.DeterministicId(session.Character,"s2-first-create"):Guid.NewGuid();
            var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,session.Character,operation,new[]{new CharacterWrite(session.Character,session.Version,ExpeditionState.Format,state.Encode())},Array.Empty<EntityWrite>(),Encoding.UTF8.GetBytes(created?"STARTER_ISSUED":"S2_PRE_ADMISSION_MIGRATION_CRAFT_CANCELLED"),null,new WorldIdentityWrite(session.Character,state.Identity.Callsign,state.PublicCharacterId)),lifetime.Token);
            session.Version=result.Characters[0].Version;session.State=ExpeditionState.Decode(state.Encode());await RestoreUnregisteredDeath(session);
        }
        async Task RestoreUnregisteredDeath(Session s)
        {
            if(s.State.Vitals.Life==S2LifeState.Dead&&(s.State.Death==null||s.State.Death.BodyId!=s.State.BodyId))await RegisterDeathLocked(s,s.State,S1InventoryCatalog.DeterministicId(s.State.BodyId,"restore-death"));
        }
        async Task RestoreSurvivalWorld()
        {
            Guid? entityCursor=null;
            while(true){
                var page=await store.ReadEntitiesPageByKindAsync(worldId,new[]{"harvest","npc-stock","corpse"},entityCursor,128,lifetime.Token);if(page.Count==0)break;
                foreach(var record in page){if(record.Kind=="harvest"||record.Kind=="npc-stock")stockAnchors[record.EntityId]=Time.realtimeSinceStartupAsDouble;if(record.Kind=="corpse"&&!record.Tombstone){var body=DecodeStoredCorpse(record);corpses.Add(record.EntityId,record);}entityCursor=record.EntityId;}
            }
            int s3Custody=await CountS3ResourceCustody(field);
            if(s3Custody>0&&field!=null&&corpses.Values.Any(r=>S2Corpse.Decode(r.Payload).Items.Any(i=>i.Id==field.ItemId)))
                throw new InvalidOperationException("S3_RESOURCE_DUPLICATE_CUSTODY");
            await ExpireCorpses();
            Guid? cursor=null;bool found=false;
            while(true){
                var page=await store.ReadCharactersPageAsync(worldId,cursor,128,lifetime.Token);if(page.Count==0)break;
                foreach(var record in page){
                    if(record.Snapshot.FormatVersion<1||record.Snapshot.FormatVersion>ExpeditionState.Format)throw new InvalidOperationException("S1_SAVE_MIGRATION_REQUIRED");
                    var state=ExpeditionState.Decode(record.Snapshot.State);if(state.CharacterId!=record.CharacterId)throw new InvalidOperationException("S1_SAVE_OWNER_INVALID");
                    var temporary=new Session{Character=record.CharacterId,State=state,Version=record.Snapshot.Version};await PrepareCharacter(temporary,false);await RestoreNlrWarning(temporary,true);state=temporary.State;RememberS3Identity(state);
                    // В S4 много самостоятельных артефактов. Этот старый ресурсный verifier
                    // по-прежнему проверяет ровно legacy field UID, а не первый произвольный Artifact.
                    Guid trackedArtifact=S4WorldEnabled
                        ? (field!=null&&state.Items.Any(item=>item.Template==S1ItemTemplate.Artifact&&item.Id==field.ItemId)?field.ItemId:Guid.Empty)
                        : state.ArtifactId;
                    if(trackedArtifact!=Guid.Empty){if(found||field==null||field.State!=WorldResourceState.Owned||field.ItemId!=trackedArtifact||field.OwnerCharacterId!=state.CharacterId)throw new InvalidOperationException("S1_RESOURCE_OWNER_INVALID");found=true;}
                    cursor=record.CharacterId;
                }
            }
            foreach(var record in corpses.Values){var body=S2Corpse.Decode(record.Payload);if(field!=null&&field.State==WorldResourceState.Owned&&body.Items.Any(i=>i.Id==field.ItemId)){if(found||body.OwnerCharacterId!=field.OwnerCharacterId)throw new InvalidOperationException("S2_CORPSE_RESOURCE_OWNER");found=true;}}
            if(field!=null){
                if(s3Custody>1||found&&s3Custody!=0)throw new InvalidOperationException("S3_RESOURCE_DUPLICATE_CUSTODY");
                if(s3Custody==1)found=true;
                if(field.State==WorldResourceState.Owned&&!found)throw new InvalidOperationException("S1_RESOURCE_OWNER_MISSING");
            }
        }
        bool expiringCorpses;
        double nextCorpseExpiry;
        async Task ExpireCorpses()
        {
            if(expiringCorpses)return;expiringCorpses=true;
            try{
                foreach(var candidate in corpses.Values.ToArray()){
                    if(candidate.ExpiresAt>DateTimeOffset.UtcNow||!busyEntities.Add(candidate.EntityId))continue;
                    try{
                        var record=await store.ReadEntityAsync(worldId,candidate.EntityId,lifetime.Token);if(record==null||record.Tombstone){corpses.Remove(candidate.EntityId);continue;}
                        var body=S2Corpse.Decode(record.Payload);if(DateTimeOffset.UtcNow.ToUnixTimeSeconds()<body.ExpiresUnixSeconds)continue;
                        var owner=sessions.Values.FirstOrDefault(v=>v.Character==body.OwnerCharacterId);if(owner!=null&&(owner.Busy||HasQueuedCombat(owner)))continue;if(owner!=null)owner.Busy=true;
                        try{
                            var saved=owner==null?await store.LoadAsync(worldId,body.OwnerCharacterId,lifetime.Token):null;
                            var state=owner==null?ExpeditionState.Decode(saved.State):owner.State.Copy();long version=owner==null?saved.Version:owner.Version;
                            WorldResourceMutation mutation=null;var resource=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);
                            Guid operation=S1InventoryCatalog.DeterministicId(body.Id,"expiry");
                            if(resource!=null&&resource.State==WorldResourceState.Owned&&body.Items.Any(i=>i.Id==resource.ItemId))mutation=WorldResourceMutation.RetireOwned(FieldKey,resource.Generation,resource.ItemId,body.OwnerCharacterId,operation);
                            var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,body.OwnerCharacterId,operation,new[]{new CharacterWrite(body.OwnerCharacterId,version,ExpeditionState.Format,state.Encode())},new[]{new EntityWrite(body.Id,"corpse",record.Version,record.FormatVersion,record.Payload,true,record.ExpiresAt)},Encoding.UTF8.GetBytes("S2_CORPSE_EXPIRED"),mutation),lifetime.Token);
                            if(owner!=null)AcceptSurvivor(owner,state,result.Characters[0].Version,"Тело прежнего персонажа исчезло");corpses.Remove(body.Id);
                            if(mutation!=null){field=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);BroadcastField();}
                        }finally{if(owner!=null)owner.Busy=false;}
                    }finally{busyEntities.Remove(candidate.EntityId);}
                }
            }finally{expiringCorpses=false;}
        }
        readonly Dictionary<Guid,double> stockAnchors=new Dictionary<Guid,double>();
        struct Stock { public int Count;public double Elapsed; }
        Stock ReadStock(Guid id,WorldEntityRecord record,int capacity)
        {
            double now=Time.realtimeSinceStartupAsDouble;if(!stockAnchors.TryGetValue(id,out double anchor)){anchor=now;stockAnchors[id]=now;}
            int count=capacity;double elapsed=0;
            if(record!=null){using(var memory=new MemoryStream(record.Payload,false))using(var reader=new BinaryReader(memory)){count=reader.ReadInt32();if(record.FormatVersion>=2)elapsed=reader.ReadDouble();if(memory.Position!=memory.Length||count<0||count>capacity||double.IsNaN(elapsed)||double.IsInfinity(elapsed)||elapsed<0||elapsed>=1800)throw new InvalidDataException("S2_STOCK");}}
            var advanced=S2StockRules.Advance(count,elapsed,now-anchor,capacity==S2StockRules.HarvestCapacity);
            return new Stock{Count=advanced.Count,Elapsed=advanced.ElapsedWorkingSeconds};
        }
        static byte[] StockPayload(int count,double elapsed){using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(count);w.Write(elapsed);return stream.ToArray();}}
        async Task PurchaseSurvival(Session s,S2ActionJob job,ExpeditionState current)
        {
            var type=(S1ItemTemplate)job.Target;Guid source=S1InventoryCatalog.DeterministicId(worldId,"s2-trader-"+type);
            if(!busyEntities.Add(source))throw new InvalidOperationException("Товар занят");
            try{
                var existing=await store.ReadEntityAsync(worldId,source,lifetime.Token);var stock=ReadStock(source,existing,S2StockRules.NpcTarget);
                if(stock.Count<=0)throw new InvalidOperationException("Товар закончился; пополнение через30 рабочих минут");
                var next=S2Rules.ProposeSupplyPurchase(current,type,job.Result);
                var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,s.Character,job.Operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},new[]{new EntityWrite(source,"npc-stock",existing?.Version??0,2,StockPayload(stock.Count-1,stock.Elapsed))},SurvivalReceipt(job,"Покупка сохранена")),lifetime.Token);
                stockAnchors[source]=Time.realtimeSinceStartupAsDouble;AcceptSurvivor(s,next,result.Characters[0].Version,"Покупка сохранена");
            }finally{busyEntities.Remove(source);}
        }
        bool flushingStocks;
        double nextStockCheckpoint;
        async Task FlushStocks()
        {
            if(flushingStocks||stockAnchors.Count==0)return;flushingStocks=true;
            Session actor=null;bool live=false;Guid offlineLocked=Guid.Empty;
            try {
                actor=sessions.Values.FirstOrDefault(s=>s.State!=null&&!s.Busy&&!HasQueuedCombat(s)&&!s.Freezing);
                if(actor!=null){live=true;actor.Busy=true;}
                else {
                    Guid? cursor=null;
                    while(actor==null){
                        var page=await store.ReadCharactersPageAsync(worldId,cursor,128,lifetime.Token);if(page.Count==0)return;
                        foreach(var record in page){cursor=record.CharacterId;if(!heldAccounts.Contains(record.CharacterId)&&!sessions.Values.Any(x=>x.Character==record.CharacterId)&&stockActorLocks.Add(record.CharacterId)){offlineLocked=record.CharacterId;actor=new Session{Character=record.CharacterId,State=ExpeditionState.Decode(record.Snapshot.State),Version=record.Snapshot.Version};break;}}
                    }
                }
                var after=actor.State.Copy();if(live)Capture(actor,after);
                var pending=new List<EntityWrite>();var ids=new List<Guid>();
                foreach(var id in stockAnchors.Keys.ToArray()){
                    if(busyEntities.Contains(id))continue;
                    var record=await store.ReadEntityAsync(worldId,id,lifetime.Token);if(record==null||record.Tombstone)continue;
                    int capacity=record.Kind=="npc-stock"?S2StockRules.NpcTarget:S2StockRules.HarvestCapacity;var stock=ReadStock(id,record,capacity);
                    pending.Add(new EntityWrite(id,record.Kind,record.Version,2,StockPayload(stock.Count,stock.Elapsed)));ids.Add(id);
                    if(pending.Count==2)await CommitBatch();
                }
                if(pending.Count>0)await CommitBatch();
                async Task CommitBatch(){
                    var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,actor.Character,Guid.NewGuid(),new[]{new CharacterWrite(actor.Character,actor.Version,ExpeditionState.Format,after.Encode())},pending,Encoding.UTF8.GetBytes("S2_STOCK_CLOCK_SAVED")),lifetime.Token);
                    if(live)AcceptSurvivor(actor,after,result.Characters[0].Version,actor.Player==null?"":actor.Player.Message.Value.ToString());else actor.Version=result.Characters[0].Version;
                    foreach(var id in ids)stockAnchors[id]=Time.realtimeSinceStartupAsDouble;pending.Clear();ids.Clear();
                }
            }finally{if(live&&actor!=null)actor.Busy=false;if(offlineLocked!=Guid.Empty)stockActorLocks.Remove(offlineLocked);flushingStocks=false;}
        }
        static bool SameIntent(S2ActionJob j,S2Action action,Guid item,ulong target,S2BodyPart part)=>j.Action==action&&j.Item==item&&j.Target==target&&j.Part==part;
        static byte[] SurvivalReceipt(S2ActionJob job,string message)
        {
            using(var memory=new MemoryStream())using(var w=new BinaryWriter(memory,Encoding.UTF8,true)){
                w.Write("S2_INTENT_1");w.Write((int)job.Action);w.Write(job.Item.ToByteArray());w.Write(job.Target);w.Write((int)job.Part);w.Write(message);w.Flush();return memory.ToArray();
            }
        }
        static string ValidateSurvivalReceipt(WorldTransactionResult old,Session s,S2ActionJob job)
        {
            if(old.ActorCharacterId!=s.Character)throw new InvalidOperationException("S2_OPERATION_OWNER");
            using(var memory=new MemoryStream(old.Result,false))using(var r=new BinaryReader(memory)){
                if(r.ReadString()!="S2_INTENT_1"||r.ReadInt32()!=(int)job.Action||new Guid(r.ReadBytes(16))!=job.Item||r.ReadUInt64()!=job.Target||r.ReadInt32()!=(int)job.Part)throw new InvalidOperationException("S2_OPERATION_PAYLOAD_CHANGED");
                string text=r.ReadString();if(memory.Position!=memory.Length)throw new InvalidOperationException("S2_OPERATION_FORMAT");return text;
            }
        }
        public void ConfigureProfile(S1Player player,string operation,string callsign,string biography,int appearance,int skin,int hair)
        {
            if(!sessions.TryGetValue(player.OwnerClientId,out var s)||s.Busy||HasQueuedCombat(s)||s.Closing||s.Authority==null||!s.Authority.IsActive(Time.realtimeSinceStartupAsDouble)||!Guid.TryParse(operation,out var id)||id==Guid.Empty||appearance<0||appearance>7||skin<0||skin>7||hair<0||hair>15)return;
            if(Time.realtimeSinceStartupAsDouble<s.NextIntent)return;s.NextIntent=Time.realtimeSinceStartupAsDouble+.25;
            _=SaveProfile(s,id,callsign,biography,appearance,skin,hair);
        }
        async Task SaveProfile(Session s,Guid operation,string callsign,string biography,int appearance,int skin,int hair)
        {
            s.Busy=true;
            try {
                var payload=new JObject{["kind"]="S2_PROFILE_1",["callsign"]=callsign,["biography"]=biography,["appearance"]=appearance,["skin"]=skin,["hair"]=hair};
                byte[] receipt=Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None));
                var old=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                if(old!=null){if(old.ActorCharacterId!=s.Character||!old.Result.SequenceEqual(receipt))throw new InvalidOperationException("S2_OPERATION_PAYLOAD_CHANGED");Say(s,"Профиль уже сохранён");return;}
                var profile=s.State.Identity.Copy();profile.Callsign=callsign;profile.Biography=biography;profile.Appearance=(byte)appearance;profile.SkinTone=(byte)skin;profile.Hair=(byte)hair;
                var next=S2Rules.ProposeIdentityChange(s.State,profile,DateTimeOffset.UtcNow);
                var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),receipt,null,new WorldIdentityWrite(s.Character,next.Identity.Callsign,next.PublicCharacterId)),lifetime.Token);
                AcceptSurvivor(s,next,result.Characters[0].Version,"Профиль сохранён");
            }catch(System.Data.DBConcurrencyException){Say(s,"Позывной занят или профиль уже изменён");}catch(InvalidOperationException e){Say(s,e.Message);}catch(InvalidDataException){Say(s,"Проверьте позывной, биографию и внешность");}catch(Exception){Close(s.Player.OwnerClientId,s);}finally{s.Busy=false;}
        }
        public bool IsAllowed(ulong clientId)=>sessions.TryGetValue(clientId,out var s)&&!s.Closing&&s.State!=null&&s.Authority!=null&&s.Authority.IsActive(Time.realtimeSinceStartupAsDouble);
        public bool TryGetPeer(ulong clientId,out S2Peer peer)
        {
            peer=default;if(!IsAllowed(clientId))return false;var s=sessions[clientId];if(s.Player==null)return false;var state=s.State;
            peer=new S2Peer{Position=s.Player.transform.position,Callsign=state.Identity.Callsign,PublicId=state.PublicCharacterId,Conscious=state.Vitals.Life==S2LifeState.Conscious&&!state.Vitals.Sleeping,Radio=new S2Radio{Active=state.RadioActive,Working=state.RadioItemId!=Guid.Empty,FrequencyKhz=state.RadioFrequencyKhz,Radius=state.RadioRadiusMetres,Battery=state.RadioChargeSeconds}};return true;
        }
        public bool SharesChannel(ulong sender,ulong recipient,S2TextChannel channel)
        {
            if(!s3Ready||s3Realm==null||!IsAllowed(sender)||!IsAllowed(recipient))return false;
            var a=S3SocietyRules.Membership(s3Realm.Society,sessions[sender].Character);var b=S3SocietyRules.Membership(s3Realm.Society,sessions[recipient].Character);
            return a!=null&&b!=null&&a.Id==b.Id&&(channel==S2TextChannel.Squad&&a.Kind==S3SocietyKind.Squad||channel==S2TextChannel.Faction&&a.Kind==S3SocietyKind.Faction);
        }
        public void OnRadioTransmit(ulong clientId,bool transmitting)
        {
            if(!IsAllowed(clientId))return;var s=sessions[clientId];double now=Time.realtimeSinceStartupAsDouble;
            if(!transmitting){s.RadioTransmitUntil=now;return;}
            if(now<s.NextRadioHint)return;s.NextRadioHint=now+.015;
            // Единственный вызывающий модуль уже проверил320 PCM samples16kHz и55frames/s.
            s.RadioTxPending=Math.Min(10,s.RadioTxPending+.02f);s.RadioTransmitUntil=now+.15;
        }
        void SendItemInspection(Session s,string corpseId,IReadOnlyList<S1InventoryItem> inventory,ulong? target=null)
        {
            if(!target.HasValue){
                if(!Guid.TryParse(corpseId,out var id)||!corpses.TryGetValue(id,out var record))throw new InvalidOperationException("Тело недоступно");
                var body=DecodeStoredCorpse(record);RequireCorpseAccess(s,record,body);inventory=body.Items;
            }
            if(S4WorldEnabled&&target.HasValue&&(!sessions.TryGetValue(target.Value,out var inspected)||S4CharacterSpace(inspected.Character)!=S4CharacterSpace(s.Character)))throw new InvalidOperationException("Персонаж находится в другом помещении");
            var items=new JArray(inventory.Where(i=>i.ParentId==Guid.Empty).Select(i=>new JObject{["id"]=i.Id.ToString("D"),["name"]=i.Template.ToString(),["quantity"]=i.Quantity}));
            var payload=new JObject{["corpse_id"]=corpseId,["items"]=items};if(target.HasValue)payload["target_client"]=target.Value;
            string json=payload.ToString(Newtonsoft.Json.Formatting.None);if(Encoding.UTF8.GetByteCount(json)>16000)throw new InvalidOperationException("S2_CORPSE_VIEW_LIMIT");
            using(var writer=new FastBufferWriter(20000,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s2-corpse",s.Player.OwnerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}
        }
        async Task LootCorpse(Session s,S2ActionJob job,ExpeditionState current)
        {
            // FinishSurvival прочитал сохранённый результат операции до входа в этот метод.
            RequireNewCorpseLootIntent(s);
            await s3Lane.WaitAsync(lifetime.Token);
            Guid locked=Guid.Empty;
            try{
                RequireNewCorpseLootIntent(s);
                var utc=DateTimeOffset.UtcNow;
                var nearby=corpses.Values.Where(r=>!r.Tombstone&&r.ExpiresAt>utc).Select(r=>new{Record=r,Body=DecodeStoredCorpse(r)})
                    .Where(v=>SameCorpseSpace(v.Body,s3Realm?.Storage,s.Character)&&Vector3.Distance(s.Player.transform.position,new Vector3(v.Body.X,v.Body.Y,v.Body.Z))<=2.5f)
                    .OrderBy(v=>Vector3.SqrMagnitude(s.Player.transform.position-new Vector3(v.Body.X,v.Body.Y,v.Body.Z)));
                var chosen=nearby.FirstOrDefault(v=>job.Item==Guid.Empty||v.Body.Items.Any(i=>i.Id==job.Item&&i.ParentId==Guid.Empty));
                if(chosen==null)throw new InvalidOperationException("Нет доступного тела или предмета в вашем пространстве. Старому телу может требоваться подтверждение пространства администратором мира");
                if(!busyEntities.Add(chosen.Body.Id))throw new InvalidOperationException("Тело занято");locked=chosen.Body.Id;
                var fresh=await store.ReadEntityAsync(worldId,locked,lifetime.Token);if(fresh==null)throw new InvalidOperationException("Тело исчезло");
                var body=DecodeStoredCorpse(fresh);RequireCorpseAccess(s,fresh,body);
                corpses[body.Id]=fresh;
                if(job.Item==Guid.Empty){SendItemInspection(s,body.Id.ToString("D"),body.Items);return;}
                var proposal=S2Corpse.ProposeLoot(body,current,job.Item,DateTimeOffset.UtcNow);
                WorldResourceMutation mutation=null;var resource=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);
                if(resource!=null&&resource.State==WorldResourceState.Owned&&proposal.Receiver.Items.Any(i=>i.Id==resource.ItemId)&&!current.Items.Any(i=>i.Id==resource.ItemId))mutation=WorldResourceMutation.TransferOwnership(FieldKey,resource.Generation,resource.ItemId,body.OwnerCharacterId,s.Character);
                RequireCorpseAccess(s,fresh,body);
                if(s.State.BodyId!=current.BodyId)throw new InvalidOperationException("Тело персонажа изменилось");
                var request=new WorldTransaction(worldId,s.Character,job.Operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,proposal.Receiver.Encode())},new[]{new EntityWrite(body.Id,"corpse",fresh.Version,S2Corpse.Format,proposal.Source.Encode(),false,fresh.ExpiresAt)},SurvivalReceipt(job,"Предмет взят с тела"),mutation);
                var result=await CommitWorldDurableAsync(request,lifetime.Token);
                AcceptSurvivor(s,proposal.Receiver,result.Characters[0].Version,"Предмет взят с тела");
                corpses[body.Id]=await store.ReadEntityAsync(worldId,body.Id,lifetime.Token);if(mutation!=null){field=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);BroadcastField();}
            }finally{if(locked!=Guid.Empty)busyEntities.Remove(locked);s3Lane.Release();}
        }
    }
}
