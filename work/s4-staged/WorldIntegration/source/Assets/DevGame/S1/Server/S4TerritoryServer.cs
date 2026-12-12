using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        readonly Guid s4TerritoryRun=Guid.NewGuid();
        readonly long s4BootUnixMilliseconds=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        readonly long s4ClockStart=System.Diagnostics.Stopwatch.GetTimestamp();
        readonly List<S4TerritoryObservation> s4Observations=new List<S4TerritoryObservation>();
        List<S4TerritoryActor> s4LastActors=new List<S4TerritoryActor>();
        long s4SampledThrough=-1;
        bool s4SamplingStopped,s4AwardPumpRunning,s4CriticalPumpRunning;
        int s4CommitRevision,s4PredictedRevision=-1;
        long s4PredictedThrough;
        readonly Dictionary<Guid,decimal> s4PredictedProgress=new Dictionary<Guid,decimal>();
        readonly Dictionary<Guid,long> s4PredictedRemaining=new Dictionary<Guid,long>();
        double s4NextCheckpoint;
        const int S4MaximumBufferedObservations=16384;
        Guid S4SystemActor=>S1InventoryCatalog.DeterministicId(worldId,"s4-territory-system");
        long S4Uptime=>checked((long)decimal.Floor((System.Diagnostics.Stopwatch.GetTimestamp()-s4ClockStart)*1000m/System.Diagnostics.Stopwatch.Frequency));

        List<S4TerritoryActor> CaptureS4TerritoryActors()
        {
            double real=Time.realtimeSinceStartupAsDouble;
            var fleet=s3Realm?.Vehicles;
            return sessions.Values.Where(s=>s.State!=null&&s.Character!=Guid.Empty).OrderBy(s=>s.Character.ToString("N"),StringComparer.Ordinal).Select(s=>
            {
                var p=s.Player!=null?s.Player.transform.position:new Vector3(s.State.X,s.State.Y,s.State.Z);
                bool connected=!s.Closing&&!s.Detached&&s.Player!=null&&s.Player.IsSpawned&&s.Player.Avatar.Ready.Value&&
                    s.Authority!=null&&s.Authority.IsActive(real)&&game.Network.ConnectedClients.ContainsKey(s.Player.OwnerClientId);
                // Источник seat occupancy — общий durable fleet, включая BodyId; клиентский флаг не используется.
                bool seated=fleet!=null&&fleet.Vehicles.Any(v=>v.Seats.Any(seat=>seat.CharacterId==s.Character&&seat.BodyId==s.State.BodyId));
                return new S4TerritoryActor{CharacterId=s.Character,X=p.x,Y=p.y,Z=p.z,Connected=connected,
                    Alive=s.State.Vitals.Life!=S2LifeState.Dead&&s.State.Health>0,
                    Conscious=s.State.Vitals.Life==S2LifeState.Conscious&&!s.State.Vitals.Sleeping,InVehicle=seated};
            }).ToList();
        }

        // Вызывается серверным кадром и перед критичной границей; здесь нет I/O и мутаций persisted realm.
        void SampleS4TerritoryBoundary()
        {
            if(s4SamplingStopped||s3Realm==null)return;
            long now=S4Uptime;var actors=CaptureS4TerritoryActors();
            if(s4SampledThrough<0){s4SampledThrough=now;s4LastActors=actors;return;}
            if(now>s4SampledThrough)
            {
                if(s4Observations.Count>=S4MaximumBufferedObservations)
                {
                    // Не обрезать наблюдения ради размера. Штатная остановка должна сохранить этот хвост.
                    Debug.LogError("S4_TERRITORY_OBSERVATION_BACKLOG");s4SamplingStopped=true;_ = Shutdown();return;
                }
                s4Observations.Add(new S4TerritoryObservation{FromUptimeMilliseconds=s4SampledThrough,ToUptimeMilliseconds=now,Actors=s4LastActors});
                s4SampledThrough=now;
            }
            s4LastActors=actors;
            if(s3Ready&&!stopping&&S4CriticalBoundaryPending())KickS4CriticalCheckpoint();
        }

        // Только alarm: не меняет ownership/доход/канонический state и не публикует результат.
        // Позволяет немедленно поставить critical commit в lane, не ожидая 10s checkpoint.
        bool S4CriticalBoundaryPending()
        {
            var state=s3Realm.Territories;
            if(state.RunId!=s4TerritoryRun)return sessions.Values.Any(s=>s.State!=null);
            if(s4PredictedRevision!=s4CommitRevision)
            {
                s4PredictedRevision=s4CommitRevision;s4PredictedThrough=state.LastAdvanceUptimeMilliseconds;
                s4PredictedProgress.Clear();s4PredictedRemaining.Clear();
                foreach(var battle in state.Battles.Where(b=>b.Status==S4TerritoryBattleStatus.Running))
                {s4PredictedProgress[battle.Id]=battle.Progress;s4PredictedRemaining[battle.Id]=battle.RemainingMilliseconds;}
            }
            foreach(var frame in s4Observations.Where(f=>f.ToUptimeMilliseconds>s4PredictedThrough))
            {
                bool critical=false;
                long elapsed=frame.ToUptimeMilliseconds-Math.Max(frame.FromUptimeMilliseconds,s4PredictedThrough);
                foreach(var battle in state.Battles.Where(b=>b.Status==S4TerritoryBattleStatus.Running))
                {
                    var territory=state.Territories.Single(t=>t.Definition.Id==battle.TerritoryId);int difference=0;
                    foreach(var actor in frame.Actors.Where(a=>a.Connected&&a.Alive&&a.Conscious&&!a.InVehicle&&S4TerritoryRules.Contains(territory.Definition,a.X,a.Y,a.Z)))
                    {var side=S4BattleSide(s3Realm.Society,battle,actor.CharacterId);difference+=side==S4TerritorySide.Attacker?1:side==S4TerritorySide.Defender?-1:0;}
                    decimal rate=battle.ProgressPerDifferencePerSecond*Math.Min(Math.Abs(difference),battle.MaximumCountDifference);
                    s4PredictedProgress[battle.Id]=Math.Max(0,Math.Min(battle.MaximumProgress,s4PredictedProgress[battle.Id]+Math.Sign(difference)*rate*elapsed/1000m));
                    s4PredictedRemaining[battle.Id]=Math.Max(0,s4PredictedRemaining[battle.Id]-elapsed);
                    if(s4PredictedProgress[battle.Id]>=battle.MaximumProgress||s4PredictedRemaining[battle.Id]==0)critical=true;
                }
                s4PredictedThrough=frame.ToUptimeMilliseconds;
                if(critical)return true;
            }
            if(s4SampledThrough<S4TerritoryRules.PreparationMilliseconds)return false;
            if(state.Battles.Any(b=>b.Status==S4TerritoryBattleStatus.Suspended))return true;
            long now=checked(s4BootUnixMilliseconds+s4SampledThrough);
            foreach(var b in state.Battles.Where(b=>b.Status==S4TerritoryBattleStatus.Waiting&&b.ScheduledUnixMilliseconds<=now))
            {
                var t=state.Territories.Single(t=>t.Definition.Id==b.TerritoryId);
                if(t.RestUntilUnixMilliseconds>now||!S4TerritoryRules.IsAllowedStart(t.Definition,now))continue;
                if(state.Battles.Any(older=>older.Id!=b.Id&&older.Status==S4TerritoryBattleStatus.Waiting&&older.ScheduledUnixMilliseconds<=now&&
                    (older.DeclaredUnixMilliseconds<b.DeclaredUnixMilliseconds||older.DeclaredUnixMilliseconds==b.DeclaredUnixMilliseconds&&
                        string.CompareOrdinal(older.Id.ToString("N"),b.Id.ToString("N"))<0)&&
                    (older.TerritoryId==b.TerritoryId||older.AttackerGroupId==b.AttackerGroupId||older.DefenderGroupId==b.AttackerGroupId||
                        b.DefenderGroupId!=Guid.Empty&&(older.AttackerGroupId==b.DefenderGroupId||older.DefenderGroupId==b.DefenderGroupId))))continue;
                if(state.Battles.Any(other=>(other.Status==S4TerritoryBattleStatus.Running||other.Status==S4TerritoryBattleStatus.Suspended)&&
                    (other.TerritoryId==b.TerritoryId||other.AttackerGroupId==b.AttackerGroupId||other.DefenderGroupId==b.AttackerGroupId||
                    b.DefenderGroupId!=Guid.Empty&&(other.AttackerGroupId==b.DefenderGroupId||other.DefenderGroupId==b.DefenderGroupId))))continue;
                return true;
            }
            return false;
        }
        void KickS4CriticalCheckpoint()
        {if(s4CriticalPumpRunning||lifetime.IsCancellationRequested)return;s4CriticalPumpRunning=true;_ = RunS4CriticalCheckpoint();}
        async Task RunS4CriticalCheckpoint()
        {
            try{await s3Lane.WaitAsync(lifetime.Token);try{await CheckpointS4Territories(true);}finally{s3Lane.Release();}}
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S4_TERRITORY_CRITICAL_PENDING "+e.GetType().Name);}
            finally{s4CriticalPumpRunning=false;}
        }

        S4TerritoryContext S4Context(S3Work work,long uptime,IEnumerable<S4TerritoryObservation> observations=null)
        {
            var settings=SocietySettings(work.Realm,work.Characters);
            return new S4TerritoryContext{ServerId=worldId,RunId=s4TerritoryRun,SystemActorId=S4SystemActor,
                BootUnixMilliseconds=s4BootUnixMilliseconds,UptimeMilliseconds=uptime,Society=settings,
                CombatPeriodSeconds=StorageSettings(work.Realm,work.Characters).CombatPeriodSeconds,
                CurrentActors=CaptureS4TerritoryActors(),Observations=observations?.ToList()??new List<S4TerritoryObservation>(),
                Administrators=new HashSet<Guid>(work.Realm.Administration.Roles.Keys.Where(id=>S3Administration.Has(work.Realm.Administration,worldId,id,S3WorldPermission.World)))};
        }

        void StageS4TerritoryBoundary(S3Work work)
        {
            if(work.S4Context!=null)return;
            SampleS4TerritoryBoundary();long cut=s4SampledThrough;
            if(cut<0)throw new InvalidOperationException("S4_TERRITORY_CLOCK_NOT_STARTED");
            var territory=work.Realm.Territories;var settings=new S4TerritorySettings();
            if(territory.RunId!=s4TerritoryRun)
            {
                var begin=S4Context(work,cut);
                AddS4Result(work,S4TerritoryRules.Apply(territory,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                    S4SystemActor,S1InventoryCatalog.DeterministicId(s4TerritoryRun,"s4-begin-run"),
                    new S4TerritoryCommand{Action=S4TerritoryAction.BeginRun},begin,settings));
            }
            long from=territory.LastAdvanceUptimeMilliseconds;
            var frames=new List<S4TerritoryObservation>();
            foreach(var frame in s4Observations.Where(f=>f.ToUptimeMilliseconds>from&&f.FromUptimeMilliseconds<cut))
            {
                frames.Add(new S4TerritoryObservation{FromUptimeMilliseconds=Math.Max(from,frame.FromUptimeMilliseconds),
                    ToUptimeMilliseconds=Math.Min(cut,frame.ToUptimeMilliseconds),Actors=frame.Actors});
            }
            // После boot первый BeginRun сам фиксирует cut; после committed prefix никакой участок не пропускается.
            var context=S4Context(work,cut,frames);
            Guid advanceOperation=S1InventoryCatalog.DeterministicId(work.Operation,"s4-advance");
            bool hadAdvanceReceipt=territory.Receipts.Any(r=>r.OperationId==advanceOperation);
            AddS4Result(work,S4TerritoryRules.Apply(territory,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                S4SystemActor,advanceOperation,
                new S4TerritoryCommand{Action=S4TerritoryAction.Advance},context,settings));
            // Outer immutable WorldTransaction — durable receipt этого шага; второй cache на каждый hit/frame
            // раздувал бы aggregate до4MiB. Старые уже сохранённые receipts здесь не удаляются.
            if(!hadAdvanceReceipt)territory.Receipts.RemoveAll(r=>r.OperationId==advanceOperation);
            work.S4Context=context;work.S4AdvancedThrough=cut;
            ApplyS4TerritoryServices(work.Realm,work.Now);
        }

        static void AddS4Result(S3Work work,S4TerritoryResult result)
        {work.S4Notices.AddRange(result.Notices);}

        // Только после durable ACK: publish cloned state уже выполнен существующим CommitS3Work/EventCommit.
        void CompleteS4TerritoryCommit(S3Work work)
        {
            s4CommitRevision++;
            if(work.S4AdvancedThrough>=0)
            {
                long through=work.S4AdvancedThrough;
                s4Observations.RemoveAll(f=>f.ToUptimeMilliseconds<=through);
                if(s4Observations.Count>0&&s4Observations[0].FromUptimeMilliseconds<through)
                    s4Observations[0].FromUptimeMilliseconds=through;
                if(s4SampledThrough<through){s4SampledThrough=through;s4LastActors=CaptureS4TerritoryActors();}
            }
            foreach(var notice in work.S4Notices)
                foreach(var session in sessions.Values.Where(s=>!s.Closing&&!s.Detached&&s.Player!=null&&notice.OnlineRecipients.Contains(s.Character)))
                    SendS3(session,new JObject{["type"]="territory-notice",["notice"]=new JObject{
                        ["id"]=notice.Id.ToString("D"),["battle"]=notice.BattleId.ToString("D"),["territory"]=notice.TerritoryId.ToString("D"),
                        ["kind"]=notice.Kind,["message"]=notice.Message,["unixMs"]=notice.UnixMilliseconds}});
            KickS4AwardDelivery();
        }

        async Task<Guid> S4CommitCharacter()
        {
            var online=sessions.Values.FirstOrDefault(s=>s.State!=null&&!s.Closing&&!s.Busy&&!s.Freezing&&!HasQueuedCombat(s));
            if(online!=null)return online.Character;
            var page=await store.ReadCharactersPageAsync(worldId,null,1,lifetime.Token);
            return page.Count==0?Guid.Empty:page[0].CharacterId;
        }

        async Task RestoreS4Territories()
        {
            // До s3Ready. В пустом мире BeginRun отложится до первой штатно сохранённой учётной записи,
            // но BootUTC/RunId не меняются: 25 минут не начинаются заново с первым входом.
            SampleS4TerritoryBoundary();await s3Lane.WaitAsync(lifetime.Token);
            try{await CheckpointS4Territories(true);}finally{s3Lane.Release();}
        }

        // Caller уже владеет s3Lane. Только checkpoint/критичная операция, не physics frame.
        async Task CheckpointS4Territories(bool force=false)
        {
            SampleS4TerritoryBoundary();if(s4SampledThrough<0)return;
            if(!force&&Time.realtimeSinceStartupAsDouble<s4NextCheckpoint&&s3Realm.Territories.RunId==s4TerritoryRun)return;
            s4NextCheckpoint=Time.realtimeSinceStartupAsDouble+10;
            Guid actor=await S4CommitCharacter();if(actor==Guid.Empty)return;
            long cut=s4SampledThrough,from=s3Realm.Territories.LastAdvanceUptimeMilliseconds;
            Guid operation=S1InventoryCatalog.DeterministicId(s4TerritoryRun,"s4-checkpoint:"+from+":"+cut);
            string intent=S3Hash("S4_CHECKPOINT_1:"+operation.ToString("D"));
            if(await ReplayS4ServerOperation(actor,operation,intent,new[]{actor}))return;
            S3Work work=null;
            try
            {
                work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-territories"},new[]{actor});
                StageS4TerritoryBoundary(work);work.Message="Состояние территорий сохранено";await CommitS3Work(work,intent);
            }
            finally{UnlockS3Work(work);}
        }

        async Task<bool> ReplayS4ServerOperation(Guid actor,Guid operation,string intent,IEnumerable<Guid> characters)
        {
            var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);if(previous==null)return false;
            var receipt=JObject.Parse(System.Text.Encoding.UTF8.GetString(previous.Result));
            if(previous.ActorCharacterId!=actor||(string)receipt["kind"]!="S3_INTENT_1"||(string)receipt["intent"]!=intent)
                throw new InvalidOperationException("S4_SERVER_OPERATION_BINDING");
            S3Work locked=null;
            try
            {
                // Replay тоже не должен перезаписать чужой Busy/WIP сохранённым снимком.
                locked=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-replay"},characters);
                var restored=await ReloadS3EventCommit(characters);
                foreach(var pair in restored.Characters)
                {
                    var live=sessions.Values.FirstOrDefault(s=>s.Character==pair.Key&&s.State!=null);
                    if(live!=null)AcceptSurvivor(live,pair.Value,restored.Versions[pair.Key],live.Player?.Message.Value.ToString()??"");
                }
                s4CommitRevision++;
                if(s3Realm.Territories.RunId==s4TerritoryRun)
                    s4Observations.RemoveAll(f=>f.ToUptimeMilliseconds<=s3Realm.Territories.LastAdvanceUptimeMilliseconds);
            }
            finally{UnlockS3Work(locked);}
            return true;
        }

        void KickS4AwardDelivery()
        {
            if(s4AwardPumpRunning||lifetime.IsCancellationRequested||s3Realm?.Territories==null||
                !s3Realm.Territories.RewardRights.Any(r=>r.DeliveredUnixMilliseconds==0))return;
            s4AwardPumpRunning=true;_ = RunS4AwardDelivery();
        }
        async Task RunS4AwardDelivery()
        {
            try
            {
                while(!lifetime.IsCancellationRequested)
                {
                    await s3Lane.WaitAsync(lifetime.Token);
                    try
                    {
                        var rights=S4TerritoryRules.PendingAwardBatch(s3Realm.Territories).ToArray();if(rights.Length==0)return;
                        var characters=S4TerritoryRules.RequiredAwardCharacters(s3Realm.Territories,rights).ToArray();
                        if(characters.Length<1||characters.Length>WorldTransaction.MaximumCharacters)throw new InvalidOperationException("S4_AWARD_CHARACTER_BOUND");
                        Guid actor=characters[0]; // Реальный получатель — actor CharacterWrite, всего <=128, без 129-го служебного персонажа.
                        Guid operation=S4TerritoryRules.DeliveryBatchOperationId(worldId,rights);
                        string intent=S3Hash("S4_AWARD_BATCH_1:"+operation.ToString("D"));
                        if(await ReplayS4ServerOperation(actor,operation,intent,characters))continue;
                        S3Work work=null;
                        try
                        {
                            work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-awards"},characters);
                            // Получатели уже зафиксированы outcome commit; не продвигать новый бой в этом пакете.
                            var context=S4Context(work,Math.Max(work.Realm.Territories.LastAdvanceUptimeMilliseconds,s4SampledThrough));
                            var command=new S4TerritoryCommand{Action=S4TerritoryAction.DeliverAwards,AwardIds=rights.ToList()};
                            var toDeliver=work.Realm.Territories.RewardRights.Where(r=>rights.Contains(r.Id)&&r.DeliveredUnixMilliseconds==0).Select(r=>r.Id).ToArray();
                            var result=S4TerritoryRules.Apply(work.Realm.Territories,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,
                                work.Characters,S4SystemActor,operation,command,context,new S4TerritorySettings());
                            ApplyS4PersonalSpawnRights(work,toDeliver);
                            foreach(var id in characters)work.RequiredCharacterWrites.Add(id);
                            work.Message=result.Message;await CommitS3Work(work,intent);
                        }
                        finally{UnlockS3Work(work);}
                    }
                    finally{s3Lane.Release();}
                    await Task.Yield();
                }
            }
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S4_AWARD_DELIVERY_PENDING "+e.GetType().Name);}
            finally{s4AwardPumpRunning=false;}
            // Ошибка не погашает право. Следующая штатная maintenance снова вызывает Kick без login/menu.
        }

        async Task DrainS4TerritoriesForShutdown()
        {
            if(s3Realm?.Territories==null)return;
            SampleS4TerritoryBoundary();s4SamplingStopped=true;
            await s3Lane.WaitAsync(lifetime.Token);
            try{await CheckpointS4Territories(true);}finally{s3Lane.Release();}
        }

        bool ApplyS4TerritoryIntent(S3Work work,string action,JObject args)
        {
            if(!action.StartsWith("territory-",StringComparison.Ordinal))return false;
            var command=new S4TerritoryCommand();
            switch(action)
            {
                case "territory-declare": RequireS4Args(args,"territory","group","startUnixMs");command.Action=S4TerritoryAction.Declare;command.TerritoryId=S3Id(args,"territory");command.GroupId=S3Id(args,"group");command.ScheduledUnixMilliseconds=RequiredS4Long(args,"startUnixMs");break;
                case "territory-cancel": RequireS4Args(args,"battle");command.Action=S4TerritoryAction.Cancel;command.BattleId=S3Id(args,"battle");break;
                case "territory-ally-invite": RequireS4Args(args,"battle","side","group");command.Action=S4TerritoryAction.InviteAlly;command.BattleId=S3Id(args,"battle");command.Side=S3Enum<S4TerritorySide>(args,"side");command.TargetGroupId=S3Id(args,"group");break;
                case "territory-ally-confirm": RequireS4Args(args,"battle","group");command.Action=S4TerritoryAction.ConfirmAlly;command.BattleId=S3Id(args,"battle");command.GroupId=S3Id(args,"group");break;
                case "territory-ally-withdraw": RequireS4Args(args,"battle","group");command.Action=S4TerritoryAction.WithdrawAlly;command.BattleId=S3Id(args,"battle");command.GroupId=S3Id(args,"group");break;
                case "territory-renounce": RequireS4Args(args,"territory");command.Action=S4TerritoryAction.Abandon;command.TerritoryId=S3Id(args,"territory");break;
                case "territory-claim-items": RequireS4Args(args,"reward","item","quantity");command.Action=S4TerritoryAction.ClaimItems;command.RewardRightId=S3Id(args,"reward");command.Choices.Add(new S3RewardChoice{ItemRewardId=(string)args["item"],Quantity=checked((int)RequiredS4Long(args,"quantity"))});break;
                case "territory-define":
                    RequireS4Args(args,"definition","revision","reason");RequireS4WorldEdit(work,args);
                    if(!(args["definition"] is JObject definition))throw new InvalidOperationException("Требуется разметка территории");
                    command.Action=S4TerritoryAction.DefineTerritory;command.Definition=definition.ToObject<S4TerritoryDefinition>();break;
                case "territory-change-owner": RequireS4Args(args,"territory","owner","revision","reason");RequireS4WorldEdit(work,args);command.Action=S4TerritoryAction.ChangeOwner;command.TerritoryId=S3Id(args,"territory");command.TargetGroupId=S3Id(args,"owner",true);break;
                case "territory-group-limit": RequireS4Args(args,"group","limit","revision","reason");RequireS4WorldEdit(work,args);command.Action=S4TerritoryAction.SetGroupLimit;command.GroupId=S3Id(args,"group");command.Limit=checked((int)RequiredS4Long(args,"limit"));break;
                case "territory-main-trader": ApplyS4MainTraderAssignment(work,args);return true;
                default:throw new InvalidOperationException("Неизвестное действие территории");
            }
            StageS4TerritoryBoundary(work);
            var result=S4TerritoryRules.Apply(work.Realm.Territories,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                work.Actor,work.Operation,command,work.S4Context,new S4TerritorySettings());
            AddS4Result(work,result);work.Message=result.Message;work.Detail["territory"]=new JObject{["entity"]=result.EntityId.ToString("D")};
            if(action=="territory-define"||action=="territory-change-owner"||action=="territory-group-limit")
                RecordS4WorldEdit(work,args,action,JObject.FromObject(command));
            ApplyS4TerritoryServices(work.Realm,work.Now);return true;
        }

        static void RequireS4Args(JObject args,params string[] fields)
        {
            var allowed=new HashSet<string>(fields,StringComparer.Ordinal);
            if(args.Properties().Any(p=>!allowed.Contains(p.Name))||fields.Any(f=>args[f]==null))throw new InvalidOperationException("Недопустимые поля команды территории");
        }
        static long RequiredS4Long(JObject args,string name)
        {if(args[name]?.Type!=JTokenType.Integer)throw new InvalidOperationException("Требуется целое число: "+name);return (long)args[name];}
        static void RequireS4WorldEdit(S3Work work,JObject args)
        {
            if(!S3Administration.Has(work.Realm.Administration,work.Realm.Society.ServerId,work.Actor,S3WorldPermission.World)||
                RequiredS4Long(args,"revision")!=work.Realm.Administration.Revision||string.IsNullOrWhiteSpace((string)args["reason"])||((string)args["reason"]).Length>500)
                throw new InvalidOperationException("Нет актуального права/ревизии/причины изменения мира");
        }
        void RecordS4WorldEdit(S3Work work,JObject args,string action,JObject detail)
        {
            var admin=work.Realm.Administration;admin.Revision=checked(admin.Revision+1);
            var entry=new S3AuditEntry{Id=work.Operation,Actor=work.Actor,Subject=worldId,Unix=work.Now,Revision=admin.Revision,
                Action=action,Reason=(string)args["reason"],Before="",After=detail.ToString(Newtonsoft.Json.Formatting.None)};
            admin.RecentAudit.Add(entry);work.AdditionalEntities.Add(new EntityWrite(S1InventoryCatalog.DeterministicId(work.Operation,"audit"),"s3-audit",0,1,S3Bytes(entry)));
        }

        void StageS4TerritoryEvents(S3Work work,IEnumerable<S3AuthoritativeEvent> events)
        {
            StageS4TerritoryBoundary(work);
            foreach(var e in events??Array.Empty<S3AuthoritativeEvent>())
            {
                if(!e.Successful||e.Actor==Guid.Empty||e.TargetCharacter==Guid.Empty||e.Actor==e.TargetCharacter)continue;
                foreach(var b in work.Realm.Territories.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Running).ToArray())
                {
                    var source=work.S4Context.CurrentActors.SingleOrDefault(a=>a.CharacterId==e.Actor);
                    var target=work.S4Context.CurrentActors.SingleOrDefault(a=>a.CharacterId==e.TargetCharacter);
                    if(source==null||target==null||!source.Connected||!source.Alive||!source.Conscious||source.InVehicle||!target.Connected||
                        !S4TerritoryRules.Contains(work.Realm.Territories.Territories.Single(t=>t.Definition.Id==b.TerritoryId).Definition,source.X,source.Y,source.Z))continue;
                    var side=S4BattleSide(work.Realm.Society,b,e.Actor);var other=S4BattleSide(work.Realm.Society,b,e.TargetCharacter);
                    if(side==S4TerritorySide.None||other==S4TerritorySide.None)continue;
                    if(e.Kind==S3ProgressEventKind.Combat&&e.Hostile&&side!=other&&(e.DamageMilliHp>0||e.Killed))
                        ApplyS4Contribution(work,b,e,S4TerritoryContributionKind.Damage,e.DamageMilliHp,e.Killed);
                    if((e.Kind==S3ProgressEventKind.Heal||e.Kind==S3ProgressEventKind.StopBleeding||e.Kind==S3ProgressEventKind.Rescue)&&side==other)
                    {
                        if(e.HealedMilliHp>0)ApplyS4Contribution(work,b,e,S4TerritoryContributionKind.Heal,e.HealedMilliHp,false);
                        if(e.Kind==S3ProgressEventKind.Rescue)ApplyS4Contribution(work,b,e,S4TerritoryContributionKind.Rescue,0,false);
                    }
                }
            }
        }
        void ApplyS4Contribution(S3Work work,S4TerritoryBattle battle,S3AuthoritativeEvent e,S4TerritoryContributionKind kind,long hp,bool killed)
        {
            if(!work.AdditionalEntities.Any(entity=>entity.EntityId==S3EventReceiptId(e.Id)&&entity.Kind=="s3-event-receipt"))
                throw new InvalidOperationException("S4_PRIMARY_EVENT_RECEIPT_REQUIRED");
            Guid eventId=S1InventoryCatalog.DeterministicId(e.Id,"s4-contribution:"+battle.Id.ToString("N")+":"+kind);
            Guid operation=S1InventoryCatalog.DeterministicId(eventId,"s4-record");
            bool hadReceipt=work.Realm.Territories.Receipts.Any(r=>r.OperationId==operation);
            bool hadEvent=work.Realm.Territories.ContributionEvents.Any(r=>r.EventId==eventId);
            var command=new S4TerritoryCommand{Action=S4TerritoryAction.RecordContribution,BattleId=battle.Id,EventId=eventId,
                EventActorId=e.Actor,EventTargetId=e.TargetCharacter,ContributionKind=kind,MilliHp=hp,Killed=killed};
            AddS4Result(work,S4TerritoryRules.Apply(work.Realm.Territories,work.Realm.Society,work.Realm.Progress,work.Realm.Storage,work.Characters,
                S4SystemActor,operation,command,work.S4Context,new S4TerritorySettings()));
            // Штатные VerifyS3EventUnclaimedAsync + CAS0 s3-event-receipt уже защищают исходный e.Id;
            // оба применённых эффекта и этот receipt входят в один WorldTransaction.
            if(!hadReceipt)work.Realm.Territories.Receipts.RemoveAll(r=>r.OperationId==operation);
            if(!hadEvent)work.Realm.Territories.ContributionEvents.RemoveAll(r=>r.EventId==eventId);
        }
        static S4TerritorySide S4BattleSide(S3SocietyState society,S4TerritoryBattle battle,Guid actor)
        {
            var g=S3SocietyRules.Membership(society,actor);if(g==null)return S4TerritorySide.None;
            if(g.Id==battle.AttackerGroupId)return S4TerritorySide.Attacker;if(g.Id==battle.DefenderGroupId)return S4TerritorySide.Defender;
            var ally=battle.Alliances.SingleOrDefault(a=>a.GroupId==g.Id&&a.Confirmed);return ally==null?S4TerritorySide.None:ally.Side;
        }

        JObject ProjectS4Territories(Session actor)
        {
            var state=s3Realm.Territories;
            var context=new S4TerritoryContext{ServerId=worldId,CurrentActors=CaptureS4TerritoryActors()};
            var progress=new JArray();foreach(var b in state.Battles.Where(x=>x.Status==S4TerritoryBattleStatus.Running||x.Status==S4TerritoryBattleStatus.Suspended))
            {var value=S4TerritoryRules.VisibleProgress(state,s3Realm.Society,actor.Character,b.Id,context);if(value.HasValue)progress.Add(new JObject{["battle"]=b.Id.ToString("D"),["progress"]=value.Value,["maximum"]=b.MaximumProgress});}
            var own=state.RewardRights.Where(r=>r.CharacterId==actor.Character).OrderByDescending(r=>r.DeliveredUnixMilliseconds==0||r.Reward.Items.Any(i=>r.ItemsClaimed[i.Id]<i.Quantity))
                .ThenByDescending(r=>r.GrantedUnixMilliseconds).ThenBy(r=>r.Id.ToString("N"),StringComparer.Ordinal).ToArray();
            return new JObject{["territories"]=JArray.FromObject(S4TerritoryRules.PublicTerritories(state)),
                ["schedule"]=JArray.FromObject(S4TerritoryRules.PublicBattles(state,false,actor.S4ScheduleOffset,25)),
                ["history"]=JArray.FromObject(S4TerritoryRules.PublicBattles(state,true,actor.S4HistoryOffset,25)),
                ["progress"]=progress,["rewards"]=JArray.FromObject(own.Skip(actor.S4RewardsOffset).Take(25)),
                ["rewardsTotal"]=own.Length,["historyTotal"]=state.Battles.Count(b=>b.Status==S4TerritoryBattleStatus.Finished||b.Status==S4TerritoryBattleStatus.Canceled),
                ["preparationRemainingMs"]=Math.Max(0,S4TerritoryRules.PreparationMilliseconds-S4Uptime)};
        }
        static void BindS4TerritoryView(Session actor,JObject args)
        {
            if(args.Properties().Any(p=>p.Name!="historyOffset"&&p.Name!="scheduleOffset"&&p.Name!="rewardsOffset"))throw new InvalidOperationException("Недопустимые поля страницы территорий");
            int Offset(string key){if(args[key]==null)return 0;long value=RequiredS4Long(args,key);if(value<0||value>int.MaxValue)throw new InvalidOperationException("Недопустимая страница");return (int)value;}
            actor.S4HistoryOffset=Offset("historyOffset");actor.S4ScheduleOffset=Offset("scheduleOffset");actor.S4RewardsOffset=Offset("rewardsOffset");
        }
    }
}
