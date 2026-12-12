using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using DevGame.S2.Communication;
using System.Text;
using System.Threading.Tasks;
using DevGame.World.Server;
using Unity.Collections;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        static readonly Guid s3QaSurvivalTraceActor=ReadS3QaSurvivalTraceActor();
        static readonly Guid s3QaSurvivalTraceOperation=ReadS3QaSurvivalTraceOperation();
        static Guid ReadS3QaSurvivalTraceActor()=>Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR"),"D",out var actor)?actor:Guid.Empty;
        static int s3QaSurvivalTraceRows;
        static Guid ReadS3QaSurvivalTraceOperation()
        {
            if(s3QaSurvivalTraceActor==Guid.Empty||Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")!="1"||Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE")!="devgame-s3-qa-v1"
                ||Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_NAME")!="t3-load-meshy-r1"
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_ID"),"N",out var run)||run==Guid.Empty
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SERVER_ID"),"D",out var server)||server==Guid.Empty||server.ToString("D")=="75e6925e-44e7-4786-9a25-6cb21ff6f904"
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION"),"D",out var operation)||operation==Guid.Empty)return Guid.Empty;
            return operation;
        }
        public void ObserveSurvivalRpc(string phase,S1Player player,string operation,int action,ulong sender)=>TraceSurvivalQa(phase,player,operation,action,sender);
        public static void TraceSurvivalQa(string phase,S1Player player,string operation,int action,ulong sender=ulong.MaxValue,string sourceOperation="")
        {
            try {
            if(s3QaSurvivalTraceOperation==Guid.Empty||s3QaSurvivalTraceRows>=256||operation!=s3QaSurvivalTraceOperation.ToString("D")
                ||action!=(int)S2Action.Hands&&action!=(int)S2Action.Use)return;
            var dedicated=player==null||player.Game==null?null:player.Game.Dedicated as S1Dedicated;Session session=null;
            if(dedicated!=null)dedicated.sessions.TryGetValue(player.OwnerClientId,out session);
            if(session!=null&&session.Character!=s3QaSurvivalTraceActor)return;
            double now=Time.realtimeSinceStartupAsDouble;s3QaSurvivalTraceRows++;
            Debug.Log("S3_QA_SURVIVAL_TRACE "+new JObject{
                ["phase"]=phase,["watched_operation"]=operation,["source_operation"]=sourceOperation.Length==0?JValue.CreateNull():new JValue(sourceOperation),["owner_client_id"]=player==null?JValue.CreateNull():new JValue(player.OwnerClientId),["action"]=action,["realtime_seconds"]=now,["frame"]=Time.frameCount,["row"]=s3QaSurvivalTraceRows,
                ["player_server"]=player!=null&&player.IsServer,["game_present"]=player!=null&&player.Game!=null,
                ["sender_matches"]=sender==ulong.MaxValue||player==null?JValue.CreateNull():new JValue(sender==player.OwnerClientId),
                ["avatar_ready"]=player!=null&&player.Avatar!=null&&player.Avatar.Ready.Value,["session_present"]=session!=null,
                ["busy"]=session!=null&&session.Busy,["closing"]=session!=null&&session.Closing,["detached"]=session!=null&&session.Detached,
                ["queued_combat"]=session!=null&&dedicated.HasQueuedCombat(session),["next_intent_remaining_ms"]=session==null?0:Math.Max(0,session.NextIntent-now)*1000,["next_s3_message_remaining_ms"]=session==null?0:Math.Max(0,session.NextS3Message-now)*1000,
                ["job_present"]=session?.SurvivalJob!=null,["job_matches"]=session?.SurvivalJob!=null&&session.SurvivalJob.Request==s3QaSurvivalTraceOperation,
                ["ack_matches"]=player!=null&&player.LastActionOperation.Value.ToString()==operation,["ack_result"]=player==null?0:player.LastActionResult.Value
            }.ToString(Newtonsoft.Json.Formatting.None));
            }catch(Exception){ } // QA observation must never change action/authority/job/ACK behavior.
        }
        public static void TraceSurvivalCooldownQa(S1Player player,string sourceOperation,bool view)
        {
            if(s3QaSurvivalTraceOperation!=Guid.Empty)TraceSurvivalQa(view?"cooldown-s3-view":"cooldown-s3-other",player,s3QaSurvivalTraceOperation.ToString("D"),(int)S2Action.Hands,sourceOperation:sourceOperation);
        }
        sealed class S2ActionJob
        {
            public Guid Operation, Item, Result, Request;
            public S2Action Action;
            public ulong Target;
            public S2BodyPart Part;
            public double Due;
            public Vector3 Position;
            public ulong ExternalDamageRevision;
            public bool AllowsWalking;
            public Guid FieldMetal, FieldRifle, BunkerEquipment, BunkerId;
            public S2RepairPlan RepairPlan;
            public S2RecipePlan RecipePlan;
            public S4ResourceHold Resource;
        }
        static readonly Vector3 WorkbenchPosition = new Vector3(-4, .03f, 8);
        static readonly Vector3[] GatherPositions = { new Vector3(-8, .03f, -12), new Vector3(8, .03f, -15), new Vector3(11, .03f, -18), new Vector3(-5, .03f, 28), new Vector3(15, .03f, -12) };
        readonly Dictionary<Guid, WorldEntityRecord> corpses = new Dictionary<Guid, WorldEntityRecord>();
        readonly HashSet<Guid> busyEntities = new HashSet<Guid>();
        void StepSurvival()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            ProjectCorpses();StepS4ResourceWindows();
            if(now>=nextStockCheckpoint&&!flushingStocks){nextStockCheckpoint=now+10;_ = CheckpointStocks();}
            if(now>=nextCorpseExpiry){nextCorpseExpiry=now+1;_ = ExpireCorpses();}
            foreach (var s in sessions.Values.ToArray()) {
                if(s.Detached&&now>=s.VulnerableUntil){if(!s.Busy&&!HasQueuedCombat(s)&&!s.Freezing)_=FreezeDetached(s);continue;}
                if (s.State == null || s.Busy || HasQueuedCombat(s) || (s.Closing&&!s.Detached) || s.Player == null) continue;
                if (s.SurvivalJob != null) {
                    var job = s.SurvivalJob;
                    bool cancelled = (job.AllowsWalking ? s.Player.Avatar.ServerHorizontalSpeed > 1.6f || s.Player.Avatar.ServerIsSprinting : Vector3.Distance(job.Position, s.Player.transform.position) > .15f) || s.ExternalDamageRevision != job.ExternalDamageRevision || s.State.Vitals.Life != S2LifeState.Conscious;
                    if(job.Resource!=null&&!S4ResourceHoldValid(s,job.Resource,true))cancelled=true;
                    if(job.RepairPlan!=null&&(!S3RepairTableAvailable(s,job,false)||now>s.WorkbenchWindowUntil))cancelled=true;
                    if ((job.Action == S2Action.Aid || job.Action == S2Action.Revive || job.Action == S2Action.LootUnconscious || (job.Action == S2Action.StationTreatment && job.Target != ulong.MaxValue)) && (!sessions.TryGetValue(job.Target, out var target) || (target.Closing&&!target.Detached) || target.Player == null || S4WorldEnabled&&S4CharacterSpace(target.Character)!=S4CharacterSpace(s.Character) || Vector3.Distance(target.Player.transform.position, s.Player.transform.position) > 2.5f)) cancelled = true;
                    if (cancelled) { TraceSurvivalQa("job-cancelled",s.Player,job.Request.ToString("D"),(int)job.Action); s.SurvivalJob = null; s.Player.ActionEnds.Value = 0; if(!CancelS4ResourceJob(s,job))_ = CancelSurvivalJob(s,job); continue; }
                    else if (job.Resource!=null?S4ResourceClock(s3Realm)>=job.Resource.Due:now >= job.Due) { TraceSurvivalQa("job-due",s.Player,job.Request.ToString("D"),(int)job.Action); s.SurvivalJob = null; s.Player.ActionEnds.Value = 0; _ = FinishSurvival(s, job); continue; }
                }
                if (now - s.LastSimulation < 1 || s.State.Vitals.Life == S2LifeState.Dead) continue;
                if(S4WorldEnabled)continue; // Единственный физиологический tick принадлежит S4 world/body commit.
                float dt = (float)Math.Min(10, now - s.LastSimulation); s.LastSimulation = now;
                try {
                    var next = S2Rules.ProposeTick(s.State, dt, new S2Environment { AmbientTemperature = s.Player.Avatar.ServerSwimming ? 6 : 15, Sprinting = s.Player.Avatar.ServerIsSprinting, Swimming = s.Player.Avatar.ServerSwimming, Submerged = s.Player.Avatar.ServerHeadSubmerged, HeavyLoad = s.State.Overweight });
                    if (next.RadioActive) { float tx=Math.Min(dt,s.RadioTxPending);next.ConsumeRadioCharge(dt-tx);next.ConsumeRadioCharge(tx,true);s.RadioTxPending-=tx; } else s.RadioTxPending=0;
                    if (next.Vitals.Life == S2LifeState.Dead) { _ = RegisterDeath(s, next, Guid.NewGuid()); continue; }
                    s.State = next; s.SimulationDirty = true; s.Player.Project(next, s.Player.Message.Value.ToString());
                    if (now >= s.NextSimulationSave) { s.NextSimulationSave = now + 5; _ = SavePose(s.Player.OwnerClientId, s); }
                } catch (Exception exception) { Debug.LogError("S2_SIMULATION_FAILED " + exception.GetType().Name); Close(s.Player.OwnerClientId, s); }
            }
        }
        async Task CheckpointStocks(){try{await FlushStocks();}catch(Exception exception){Debug.LogWarning("S2_STOCK_CHECKPOINT_PENDING "+exception.GetType().Name);}}
        async Task CancelSurvivalJob(Session s,S2ActionJob job=null)
        {
            s.Busy = true;
            try {
                if(s.State.Craft==null){await ReleaseS3JobReservation(s,job);Say(s,"Действие прервано");return;}
                await WriteSurvivor(s,S2Rules.CancelCraft(s.State,s.State.Craft.Id),Guid.NewGuid(),"Изготовление отменено; материалы сохранены",job);
            }
            catch (Exception) { Close(s.Player.OwnerClientId, s); }
            finally { s.Busy = false; }
        }
        public void SurvivalIntent(S1Player player, string operation, int action, string item, ulong target, int bodyPart)
        {
            TraceSurvivalQa("intent-entry",player,operation,action);
            if (!sessions.TryGetValue(player.OwnerClientId, out var s) || s.Closing || s.State == null || !Guid.TryParse(operation, out var op) || !Guid.TryParse(item, out var uid) || !Enum.IsDefined(typeof(S2Action), action) || (bodyPart<0||bodyPart>(int)S2BodyPart.RightLeg) || s.Authority == null || !s.Authority.IsActive(Time.realtimeSinceStartupAsDouble)) return;
            var kind = (S2Action)action;
            // Сохранённый результат обыска читается до изменяемых ограничений входа, управления и пространства.
            if(kind==S2Action.LootCorpse){
                if(s.Busy||HasQueuedCombat(s)||op==Guid.Empty||Time.realtimeSinceStartupAsDouble<s.NextIntent)return;
                s.NextIntent=Time.realtimeSinceStartupAsDouble+.12;
                _=FinishSurvival(s,new S2ActionJob{Operation=op,Request=op,Action=kind,Item=uid,Target=target,Part=(S2BodyPart)bodyPart,Result=S1InventoryCatalog.DeterministicId(op,"result"),Position=player.transform.position,ExternalDamageRevision=s.ExternalDamageRevision});return;
            }
            if(S4WorldEnabled&&(kind==S2Action.ChooseArrival||kind==S2Action.Respawn)){Say(s,"Выберите точку через штатное меню входа мира");return;}
            if(player.S3ControlBlocked.Value){TraceSurvivalQa("intent-control-blocked",player,operation,action);return;}
            if(kind==S2Action.Purchase){Say(s,"Откройте Мир / RP → Торговля: для новой цены нужно подтверждение");return;}
            if(s.SurvivalJob!=null&&s.SurvivalJob.Request==op){if(!SameIntent(s.SurvivalJob,kind,uid,target,(S2BodyPart)bodyPart)){Say(s,"Идентификатор действия уже относится к другому намерению");AckS3UiAction(s,op,kind,true);}return;}
            if(kind==S2Action.WorkbenchWindow){
                if(target==0){s.WorkbenchWindowUntil=0;if(s.SurvivalJob?.RepairPlan!=null){var cancelled=s.SurvivalJob;s.SurvivalJob=null;player.ActionEnds.Value=0;_ = CancelSurvivalJob(s,cancelled);}}
                else if(target==1)s.WorkbenchWindowUntil=Time.realtimeSinceStartupAsDouble+1.5;
                return;
            }
            if(s.Busy||HasQueuedCombat(s)||op==Guid.Empty||Time.realtimeSinceStartupAsDouble<s.NextIntent){TraceSurvivalQa("intent-not-admitted",player,operation,action);return;}
            s.NextIntent = Time.realtimeSinceStartupAsDouble + .12;
            // Only the two-stage bandage recipe needs terminal resolution before mutable station checks.
            // Matching live retries were handled synchronously above and remain pending.
            if(kind==S2Action.CraftBandage){
                var craft=new S2ActionJob{Operation=op,Request=op,Action=kind,Item=uid,Target=target,Part=(S2BodyPart)bodyPart,
                    Result=S1InventoryCatalog.DeterministicId(op,"result"),Position=player.transform.position,ExternalDamageRevision=s.ExternalDamageRevision};
                _=StartSurvivalCraft(s,craft);return;
            }
            if(s.Player.ArrivalSelectionAllowed.Value&&kind!=S2Action.ChooseArrival){Say(s,"Выберите продолжение или доступную точку входа");return;}
            if(kind==S2Action.Melee){QueueMelee(s,op);return;}
            if(s.Pending!=null)CancelExpeditionPending(s,"Действие прервано сменой действия");
            if (s.SurvivalJob != null && s.SurvivalJob.Request == op) { if (!SameIntent(s.SurvivalJob, kind, uid, target, (S2BodyPart)bodyPart)) Say(s,"S2_OPERATION_PAYLOAD_CHANGED"); return; }
            if (s.SurvivalJob != null) { var cancelled=s.SurvivalJob;s.SurvivalJob = null; s.Player.ActionEnds.Value = 0; _ = CancelSurvivalJob(s,cancelled); return; }
            var job = new S2ActionJob { Operation = op, Request = op, Action = kind, Item = uid, Target = target, Part = (S2BodyPart)bodyPart, Result = S1InventoryCatalog.DeterministicId(op,"result"), Position = player.transform.position, ExternalDamageRevision = s.ExternalDamageRevision };
            if(kind==S2Action.Use||kind==S2Action.Aid){_ = ResolveItemSurvivalIntent(s,job);return;}
            BeginSurvivalJob(s,job);
        }
        async Task ResolveItemSurvivalIntent(Session s,S2ActionJob job)
        {
            var player=s.Player;var authority=s.Authority;ulong client=player==null?ulong.MaxValue:player.OwnerClientId;
            var pending=s.Pending;var survival=s.SurvivalJob;var body=s.State.BodyId;bool begin=false;
            s.Busy=true;
            try{
                if(!IntentSessionActive(s,player,client,authority))return;
                TraceSurvivalQa("item-replay-lookup",player,job.Request.ToString("D"),(int)job.Action);
                var previous=await store.LoadWorldOperationAsync(worldId,job.Operation,lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(previous!=null){
                    string message=ValidateSurvivalReceipt(previous,s,job);
                    TraceSurvivalQa("item-replay-found",player,job.Request.ToString("D"),(int)job.Action);
                    Say(s,message);AckS3UiAction(s,job.Request,job.Action,false);return;
                }
                if(!ReferenceEquals(s.Pending,pending)||!ReferenceEquals(s.SurvivalJob,survival)||s.State.BodyId!=body)
                    throw new InvalidOperationException("Действие изменилось во время проверки");
                begin=true;
            }catch(InvalidOperationException error){if(IntentSessionActive(s,player,client,authority)){Say(s,error.Message);AckS3UiAction(s,job.Request,job.Action,true);}}
            catch(Exception){if(IntentSessionActive(s,player,client,authority))Close(client,s);}
            finally{s.Busy=false;}
            if(!begin||!IntentSessionActive(s,player,client,authority))return;
            // Для нового действия повторно проверяются гейты, которые могли измениться во время чтения.
            if(s.Busy||HasQueuedCombat(s)||player.S3ControlBlocked.Value||player.ArrivalSelectionAllowed.Value){TraceSurvivalQa("item-admission-changed",player,job.Request.ToString("D"),(int)job.Action);return;}
            BeginSurvivalJob(s,job);
        }
        void BeginSurvivalJob(Session s,S2ActionJob job)
        {
            var player=s.Player;var kind=job.Action;var uid=job.Item;var target=job.Target;var op=job.Request;string operation=op.ToString("D");
            try {
                double duration = 0;
                var selected = s.State.Items.FirstOrDefault(i => i.Id == uid);
                switch (kind) {
                    case S2Action.Hands: duration = S2Catalog.HandsSeconds; break;
                    case S2Action.Use: case S2Action.Aid:
                        if (selected == null) throw new InvalidOperationException("Выберите предмет");
                        duration = selected.Template == S1ItemTemplate.Food || selected.Template == S1ItemTemplate.Water ? S2Catalog.FoodSeconds : selected.Template == S1ItemTemplate.Bandage ? S2Catalog.BandageSeconds : selected.Template == S1ItemTemplate.Medkit ? S2Catalog.MedkitSeconds : S2MedicalCatalog.Duration(selected.Template, s.State.Skills.MedicineXp); break;
                    case S2Action.ProfessionalRepair: case S2Action.CraftMedkit: case S2Action.ProcessNutrition: case S2Action.Repair:
                        duration=PrepareWorkshopJob(s,job);if(job.RecipePlan!=null){_ = ReserveRecipe(s,job);return;}if((job.Action==S2Action.ProfessionalRepair||job.Action==S2Action.ProcessNutrition)&&job.BunkerId!=Guid.Empty){_ = ReservePaidRepair(s,job,duration);return;}break;
                    case S2Action.LootUnconscious: duration = 5; break;
                    case S2Action.Revive: duration = S2MedicalCatalog.ReviveSeconds; break;
                    case S2Action.Gather:
                        if (target >= (ulong)GatherPositions.Length || Vector3.Distance(player.transform.position, GatherPositions[target]) > 2.5f) throw new InvalidOperationException("Подойдите к источнику материалов");
                        duration = 5*(double)S3ProgressRules.ActionTimeMultiplier(s3Realm.Progress,s.State,S3Skill.Gathering); break;
                    case S2Action.StationTreatment:
                        if (S2WorldLayout.WorkbenchDistance(player.transform.position) > 2.5f) throw new InvalidOperationException("Нужно оборудованное место");
                        duration = S2MedicalCatalog.StationDuration(s.State.Skills.MedicineXp); break;
                }
                job.AllowsWalking=kind==S2Action.Use&&selected!=null&&(selected.Template==S1ItemTemplate.Food||selected.Template==S1ItemTemplate.Water);
                if ((kind == S2Action.Aid || kind == S2Action.Revive || kind == S2Action.LootUnconscious) && (!sessions.TryGetValue(target, out var patient) || patient == s || patient.Player == null || (patient.Closing&&!patient.Detached) || S4WorldEnabled&&S4CharacterSpace(s.Character)!=S4CharacterSpace(patient.Character) || Vector3.Distance(player.transform.position, patient.Player.transform.position) > 2.5f)) throw new InvalidOperationException("Подойдите к другому персонажу");
                if (duration <= 0) { _ = FinishSurvival(s, job); return; }
                job.Due = Time.realtimeSinceStartupAsDouble + duration; s.SurvivalJob = job;TraceSurvivalQa("job-started",player,operation,(int)kind);
                player.ActionDuration.Value = (float)duration; player.ActionEnds.Value = (float)(game.Network.ServerTime.Time + duration); Say(s, "Действие: " + duration.ToString("F1") + " с");
            } catch (InvalidOperationException exception) { Say(s, exception.Message);AckS3UiAction(s,op,kind,true); }
        }
        async Task StartSurvivalCraft(Session s, S2ActionJob job)
        {
            var player=s.Player;var authority=s.Authority;ulong client=player==null?ulong.MaxValue:player.OwnerClientId;
            var pending=s.Pending;var survival=s.SurvivalJob;var body=s.State.BodyId;bool busyTransferred=false;
            s.Busy = true;
            try {
                if(!IntentSessionActive(s,player,client,authority))return;
                Guid completion=S1InventoryCatalog.DeterministicId(job.Request,"complete");
                var terminal=await store.LoadWorldOperationAsync(worldId,completion,lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(terminal!=null){Say(s,ValidateBandageCompletion(terminal,s,job));AckS3UiAction(s,job.Request,job.Action,false);return;}
                var old = await store.LoadWorldOperationAsync(worldId, job.Operation, lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(s.SurvivalJob!=null&&s.SurvivalJob.Request==job.Request){
                    if(!SameIntent(s.SurvivalJob,job.Action,job.Item,job.Target,job.Part))throw new InvalidOperationException("S2_OPERATION_PAYLOAD_CHANGED");
                    return; // A live matching job is pending, never reservation-success.
                }
                if(old!=null){ValidateSurvivalReceipt(old,s,job);throw new InvalidOperationException("Изготовление прервано или не завершено; начните новое действие");}
                if(!ReferenceEquals(s.Pending,pending)||!ReferenceEquals(s.SurvivalJob,survival)||s.State.BodyId!=body)
                    throw new InvalidOperationException("Действие изменилось во время проверки");
                if(player.ArrivalSelectionAllowed.Value)throw new InvalidOperationException("Выберите продолжение или доступную точку входа");
                if(s.Pending!=null)CancelExpeditionPending(s,"Действие прервано сменой действия");
                if(s.SurvivalJob!=null){
                    var cancelled=s.SurvivalJob;s.SurvivalJob=null;player.ActionEnds.Value=0;busyTransferred=true;_ =CancelSurvivalJob(s,cancelled);return;
                }
                if(HasQueuedCombat(s)||Vector3.Distance(job.Position,player.transform.position)>.15f||s.ExternalDamageRevision!=job.ExternalDamageRevision)
                    throw new InvalidOperationException("Действие прервано движением или ранением");
                if(!S3RepairTableAvailable(s,job,true))throw new InvalidOperationException("Нужен доступный верстак");
                await WriteSurvivor(s, S2Rules.StartCraftBandage(s.State, job.Operation, job.Item, job.Result), job.Operation, "Материалы закреплены; изготовление бинта",job);
                // Disconnect owns its cancellation path. Never recreate a job after its captured session ended.
                if(!IntentSessionActive(s,player,client,authority))return;
                if(s.State.BodyId!=body||s.State.Craft?.Id!=job.Request||s.Pending!=null||s.SurvivalJob!=null||HasQueuedCombat(s)||
                    Vector3.Distance(job.Position,player.transform.position)>.15f||s.ExternalDamageRevision!=job.ExternalDamageRevision||
                    s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping){
                    AckS3UiAction(s,job.Request,job.Action,true);
                    if(s.State.Craft?.Id==job.Request){busyTransferred=true;_ =CancelSurvivalJob(s,job);}return;
                }
                job.Operation = completion;
                double duration = S2Catalog.CraftDuration(s.State.Skills.CraftingXp); job.Due = Time.realtimeSinceStartupAsDouble + duration; s.SurvivalJob = job;
                s.Player.ActionDuration.Value = (float)duration; s.Player.ActionEnds.Value = (float)(game.Network.ServerTime.Time + duration);
            } catch (InvalidOperationException exception) { if(IntentSessionActive(s,player,client,authority)){Say(s,exception.Message);AckS3UiAction(s,job.Request,job.Action,true);} }
            catch (Exception) { if(IntentSessionActive(s,player,client,authority))Close(client,s); }
            finally { if(!busyTransferred)s.Busy = false; }
        }
        static string ValidateBandageCompletion(WorldTransactionResult receipt,Session s,S2ActionJob job)
        {
            string message=ValidateSurvivalReceipt(receipt,s,job);
            Guid completion=S1InventoryCatalog.DeterministicId(job.Request,"complete");
            Guid resultEvent=S1InventoryCatalog.DeterministicId(completion,"s3-result");
            Guid eventReceipt=S1InventoryCatalog.DeterministicId(resultEvent,"s3-event-receipt");
            // C* must be an actual Craft terminal transaction, not a C* UUID used as another reservation.
            // Pre-S3 terminal receipts have the existing terminal message but no S3 event entity.
            // The result item may already have been consumed/transferred; inventory presence is irrelevant.
            if(job.Action!=S2Action.CraftBandage||message!="Бинт изготовлен"&&!receipt.Entities.Any(e=>e.Id==eventReceipt&&e.Version==1))
                throw new InvalidOperationException("S2_CRAFT_COMPLETION_RECEIPT_REQUIRED");
            return message;
        }
        async Task FinishSurvival(Session s, S2ActionJob job)
        {
            if(job.Resource!=null){await FinishS4ResourceJob(s,job);return;}
            TraceSurvivalQa("finish-entry",s.Player,job.Request.ToString("D"),(int)job.Action);
            if (s.Busy || s.Closing) {TraceSurvivalQa("finish-not-admitted",s.Player,job.Request.ToString("D"),(int)job.Action);return;}
            s.Busy = true; Session patient = null;
            long beforeVersion=s.Version;bool uiRejected=false,uiReplayed=false;
            try {
                // Повторения intent не запускают доменные эффекты повторно.
                var old = await store.LoadWorldOperationAsync(worldId, job.Operation, lifetime.Token);
                if (old != null) { Say(s,ValidateSurvivalReceipt(old,s,job));uiReplayed=true;return; }
                if(job.Action==S2Action.LootCorpse)RequireNewCorpseLootIntent(s);
                ExpeditionState next = s.State.Copy(); Capture(s, next); string message = "Сохранено";
                switch (job.Action) {
                    case S2Action.AcceptMission: case S2Action.CompleteMission:
                        if(S2WorldLayout.TraderDistance(s.Player.transform.position)>2.5f)throw new InvalidOperationException("Подойдите к оператору");
                        next=job.Action==S2Action.AcceptMission?S2Rules.ProposeAcceptSurvivalQuest(next,out message):S2Rules.ProposeCompleteSurvivalQuest(next,job.Item,out message);break;
                    case S2Action.Equip: next=S2Rules.ProposeEquip(next,job.Item,job.Target!=0);message="Экипировка изменена";break;
                    case S2Action.Hands: next = S2Rules.ProposeHands(next, job.Item); message = "Предмет выбран в руки"; break;
                    case S2Action.Use: next = S2Rules.ProposeUse(next, job.Item, job.Part, out message); break;
                    case S2Action.Sleep:
                        if (s.Player.Avatar.InDanger.Value || S2WorldLayout.TraderDistance(s.Player.transform.position) > 8&&!S3SleepRoomAvailable(s)) throw new InvalidOperationException("Для сна нужно безопасное место на заставе или доступная комната");
                        next = S2Rules.ProposeSleep(next); break;
                    case S2Action.Wake: if(job.Target!=ulong.MaxValue)goto case S2Action.Aid; next = S2Rules.ProposeWake(next); break;
                    case S2Action.CancelCraft: next = S2Rules.CancelCraft(next, next.Craft?.Id ?? Guid.Empty); break;
                    case S2Action.CraftBandage:
                        if (!S3RepairTableAvailable(s,job,false)) throw new InvalidOperationException("Рабочее место стало недоступно");
                        next = S2Rules.CompleteCraft(next, next.Craft?.Id ?? Guid.Empty); message = "Бинт изготовлен"; break;
                    case S2Action.Repair:
                        next=S2Rules.ProposeFieldRepair(next,job.FieldRifle,job.Item,job.FieldMetal);message="Полевой ремонт выполнен";break;
                    case S2Action.ProfessionalRepair:
                        if(Time.realtimeSinceStartupAsDouble>s.WorkbenchWindowUntil||!S3RepairTableAvailable(s,job,false))throw new InvalidOperationException("Рабочее место или открытое окно недоступны");
                        next=S2Rules.CompleteProfessionalRepair(next,job.RepairPlan);message="Профессиональный ремонт завершён; материалы и плата сохранены вместе";break;
                    case S2Action.CraftMedkit:next=FinishRecipe(s,job,next);message="Меднабор изготовлен";break;
                    case S2Action.ProcessNutrition:
                        if(!S3RepairTableAvailable(s,job,false))throw new InvalidOperationException("Нужно доступное место обработки");
                        next=S2Rules.ProposeProcessNutrition(next,job.Item,new S2MedicalContext{StationValidated=true});message="Пища или вода обработана";break;
                    case S2Action.ChooseArrival:
                        var arrival=ArrivalPosition(s,job.Target);next.X=arrival.x;next.Y=arrival.y;next.Z=arrival.z;message="Место входа выбрано; состояние персонажа сохранено";break;
                    case S2Action.Purchase:
                        if (S2WorldLayout.TraderDistance(s.Player.transform.position) > 2.5f || job.Target > byte.MaxValue) throw new InvalidOperationException("Подойдите к торговцу");
                        await PurchaseSurvival(s,job,next);return;
                    case S2Action.LootCorpse: await LootCorpse(s,job,next); return;
                    case S2Action.Gather: await GatherSurvival(s, job, next); return;
                    case S2Action.Respawn:
                        // Базовый запасной лагерь дальше300м от первого участка. Геометрию создаёт сцена S2.
                        var utc=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        var centers=s.State.NlrZones.Where(z=>utc<z.ExpiresUnixSeconds).Select(z=>new Vector3(z.X,z.Y,z.Z)).ToList();
                        if(s.State.Death!=null)centers.Add(new Vector3(s.State.Death.X,s.State.Death.Y,s.State.Death.Z));
                        var candidates=new[]{game.spawnA.position,new Vector3(0,.2f,380)};
                        var safe=candidates.Where(p=>centers.All(c=>Vector3.Distance(c,p)>=310)).ToArray();
                        if(safe.Length==0)throw new InvalidOperationException("Безопасная точка возрождения временно недоступна");
                        Vector3 spawn=job.Target==ulong.MaxValue?safe[0]:job.Target<(ulong)candidates.Length?candidates[job.Target]:throw new InvalidOperationException("Неизвестная точка возрождения");
                        if(!safe.Contains(spawn))throw new InvalidOperationException("Выбранная точка находится в запретной зоне после смерти");
                        next = S2LifeRules.ProposeRespawn(next, job.Result, DateTimeOffset.UtcNow, spawn.x, spawn.y, spawn.z); message = "Новое тело создано; прежние вещи остались на теле"; break;
                    case S2Action.GiveUp:
                        if (next.Vitals.Life != S2LifeState.Unconscious || next.Vitals.UnconsciousSeconds < 180) throw new InvalidOperationException("Отказ от спасения доступен после180с без сознания");
                        next = S2Rules.ProposeDamage(next, S2BodyPart.Head, 500); await RegisterDeathLocked(s, next, job.Operation,job); return;
                    case S2Action.Aid: case S2Action.Revive: case S2Action.LootUnconscious: case S2Action.StationTreatment:
                        if (job.Action == S2Action.StationTreatment && job.Target == ulong.MaxValue) patient = s;
                        else if (!sessions.TryGetValue(job.Target, out patient) || patient.Busy || HasQueuedCombat(patient) || (patient.Closing&&!patient.Detached) || patient.Player == null || S4WorldEnabled&&S4CharacterSpace(patient.Character)!=S4CharacterSpace(s.Character) || Vector3.Distance(patient.Player.transform.position, s.Player.transform.position) > 2.5f) throw new InvalidOperationException("Персонаж недоступен");
                        if (patient != s) patient.Busy = true;
                        var target = patient == s ? next : patient.State.Copy(); if (patient != s) Capture(patient, target);
                        S2AidProposal pair;
                        if (job.Action == S2Action.Wake) pair = S2Rules.ProposeWakeOther(next,target);
                        else if (job.Action == S2Action.Revive) pair = S2Rules.ProposeRevive(next,target,job.Item,out message);
                        else if (job.Action == S2Action.LootUnconscious) {
                            if(job.Item==Guid.Empty){
                                if(target.Vitals.Life!=S2LifeState.Unconscious||next.Vitals.Life!=S2LifeState.Conscious)throw new InvalidOperationException("Обыск доступен только у бессознательного");
                                SendItemInspection(s,"unconscious",target.Items,job.Target);return;
                            }
                            pair = S2LifeRules.ProposeLootUnconscious(target,next,job.Item);
                        }
                        else if (job.Action == S2Action.StationTreatment) {
                            if (S2WorldLayout.WorkbenchDistance(s.Player.transform.position)>2.5f) throw new InvalidOperationException("Нужен медицинский пост");
                            pair = S2Rules.ProposeStationTreatment(next,target,job.Item,job.Part,new S2MedicalContext{StationValidated=true,QualifiedNpc=patient==s&&job.Target==ulong.MaxValue&&S2WorldLayout.WorkbenchDistance(s.Player.transform.position)<=2&&S2WorldLayout.TraderDistance(s.Player.transform.position)<=6},out message);
                        } else pair = S2Rules.ProposeAid(next,target,job.Item,job.Part,out message);
                        var actorAfter = job.Action == S2Action.LootUnconscious ? pair.Target : pair.Actor;
                        var targetAfter = job.Action == S2Action.LootUnconscious ? pair.Actor : pair.Target;
                        var writes = new List<CharacterWrite>{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,actorAfter.Encode())};
                        if (patient != s) writes.Add(new CharacterWrite(patient.Character,patient.Version,ExpeditionState.Format,targetAfter.Encode()));
                        WorldResourceMutation transfer=null;
                        if(job.Action==S2Action.LootUnconscious){var resource=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);if(resource!=null&&resource.State==WorldResourceState.Owned&&resource.OwnerCharacterId==patient.Character&&actorAfter.Items.Any(i=>i.Id==resource.ItemId))transfer=WorldResourceMutation.TransferOwnership(FieldKey,resource.Generation,resource.ItemId,patient.Character,s.Character);}
                        var evt=SurvivalResultEvent(next,actorAfter,job,target,targetAfter);
                        var posts=new Dictionary<Guid,ExpeditionState>{{s.Character,actorAfter}};if(patient!=s)posts.Add(patient.Character,targetAfter);
                        var result=await CommitS3EventsAsync(new WorldTransaction(worldId,s.Character,job.Operation,writes,Array.Empty<EntityWrite>(),SurvivalReceipt(job,message),transfer),posts,
                            evt==null?Array.Empty<S3AuthoritativeEvent>():new[]{evt},evt==null?null:new Dictionary<Guid,ExpeditionState>{{s.Character,next}});
                        actorAfter=result.Characters[s.Character];AcceptSurvivor(s,actorAfter,result.Versions[s.Character],message);
                        if (patient!=s) AcceptSurvivor(patient,result.Characters[patient.Character],result.Versions[patient.Character],"Состояние изменено взаимодействием"); return;
                    case S2Action.Radio: next = S2Rules.ProposeRadio(next,!next.RadioActive,(int)job.Target); break;
                    default: throw new InvalidOperationException("Действие пока недоступно");
                }
                TraceSurvivalQa("finish-write-start",s.Player,job.Request.ToString("D"),(int)job.Action);
                next=await WriteSurvivor(s,next,job.Operation,message,job);
                try
                {
                    TraceSurvivalQa("finish-write-complete",s.Player,job.Request.ToString("D"),(int)job.Action);
                    if(job.Action==S2Action.ChooseArrival){
                        arrivalChosenThisRun.Add(s.Character);s.Player.ArrivalSelectionAllowed.Value=false;
                        s.Player.Project(next,message);
                        if(job.Target!=0)s.Player.Avatar.SetServerState(new Vector3(next.X,next.Y,next.Z),next.Health);
                    }
                    if (job.Action == S2Action.Respawn) { arrivalChosenThisRun.Add(s.Character); s.Player.Avatar.SetServerState(new Vector3(next.X,next.Y,next.Z),next.Health); }
                }
                catch(Exception error){QuarantineS3Acknowledgement(job.Operation,error);throw new S3CommittedRecoveryRequired(job.Operation,s.Acknowledged?.Replayed??false,error);}
            } catch(S3CommittedRecoveryRequired exception)
            {QuarantineS3Acknowledgement(exception.Operation,exception);uiRejected=false;Debug.LogError("S2_ACTION_COMMITTED_RECOVERY_REQUIRED");}
            catch (InvalidOperationException exception) { Say(s,exception.Message);uiRejected=true; }
            catch (System.Data.DBConcurrencyException) { Say(s,"Предмет или состояние уже изменились; повторите действие");uiRejected=true; }
            catch (Exception exception) { Debug.LogError("S2_ACTION_FAILED " + exception.GetType().Name); Close(s.Player.OwnerClientId,s); }
            finally {
                if(uiRejected||uiReplayed||s.Version>beforeVersion){TraceSurvivalQa("ack-before",s.Player,job.Request.ToString("D"),(int)job.Action);AckS3UiAction(s,job.Request==Guid.Empty?job.Operation:job.Request,job.Action,uiRejected);TraceSurvivalQa("ack-after",s.Player,job.Request.ToString("D"),(int)job.Action);}
                if(!s3AcknowledgementQuarantined)
                {
                    try{await ReleaseS3JobReservation(s,job);}catch(Exception error){Debug.LogError("S3_RESERVATION_RELEASE_PENDING "+error.GetType().Name);Close(s.Player==null?ulong.MaxValue:s.Player.OwnerClientId,s);}
                    s.Busy=false;if(patient!=null&&patient!=s)patient.Busy=false;
                }
            }
        }
        void AcceptSurvivor(Session s, ExpeditionState state, long version, string message)
        {
            if(s3AcknowledgementQuarantined)throw new S3CommittedRecoveryRequired(s.Acknowledged?.Operation??Guid.Empty,s.Acknowledged?.Replayed??false,new InvalidOperationException("S3_ACK_QUARANTINED"));
            if(s.Acknowledged!=null&&version<=s.Acknowledged.Version)
            {
                try
                {
                    IsS3AcknowledgedAcceptance(s,state,version);
                    if(S4WorldEnabled&&s3Realm?.Zone!=null)S4ZoneArtifactRules.Bind(state,s3Realm.Zone.LiveSettings);
                    SampleS4TerritoryBoundary();
                    if(s.Player!=null){s.Player.DetectorActive.Value=s.Detector;s.Player.Project(state,message);}
                }
                catch(Exception error){QuarantineS3Acknowledgement(s.Acknowledged.Operation,error);throw new S3CommittedRecoveryRequired(s.Acknowledged.Operation,s.Acknowledged.Replayed,error);}
                return;
            }
            s.Acknowledged=null;
            if(S4WorldEnabled&&s3Realm?.Zone!=null)S4ZoneArtifactRules.Bind(state,s3Realm.Zone.LiveSettings);
            SampleS4TerritoryBoundary();s.State=state;SampleS4TerritoryBoundary();s.Version=version;s.SimulationDirty=false;s.NextSnapshot=0;s.DetectorChargedAt=s.CapturedAt;
            s.Detector=state.HandsId!=Guid.Empty&&state.HandsId==state.DetectorId&&state.DetectorChargeSeconds>0;
            if(S4WorldEnabled)s.Detector=s.Detector&&s3Realm.Zone.Bodies.TryGetValue(state.BodyId,out var zoneBody)&&zoneBody.DetectorActive;
            if(s.Player!=null){s.Player.DetectorActive.Value=s.Detector;s.Player.Project(state,message);}
        }
        async Task<ExpeditionState> WriteSurvivor(Session s, ExpeditionState state, Guid operation, string message, S2ActionJob job=null,S3AuthoritativeEvent extraEvent=null)
        {
            var result=await CommitSurvivalResult(s,state,operation,message,job,extraEvent:extraEvent);
            var committed=result.Characters[s.Character];AcceptSurvivor(s,committed,result.Versions[s.Character],message);return committed;
        }
        static void Say(Session s,string text){if(s.Player!=null)s.Player.Message.Value=new FixedString512Bytes(text);}
        // Только непосредственная травма: обычные тики голода/жажды сюда не входят.
        static bool HasExternalInjury(ExpeditionState before, ExpeditionState after)
        {
            var a=before.Vitals;var b=after.Vitals;
            return b.Parts.Where((hp,i)=>hp<a.Parts[i]).Any() || b.Pain>a.Pain || b.Shock>a.Shock ||
                b.Bleeding.Where((level,i)=>level>a.Bleeding[i]).Any() || b.Life!=a.Life;
        }
        async Task DamageSurvivor(Session s,float amount)
        {
            if(s.Busy||HasQueuedCombat(s)||(s.Closing&&!s.Detached)||s.State.Vitals.Life==S2LifeState.Dead)return;s.Busy=true;
            try {
                var current=s.State.Copy();Capture(s,current);var next=S2Rules.ProposeDamage(current,S2BodyPart.LeftLeg,amount,1);float damage=Math.Max(0,current.Vitals.Parts.Sum()-next.Vitals.Parts.Sum());Guid operation=Guid.NewGuid();S3AuthoritativeEvent evt=null;
                if(damage>0){MarkS3Combat(next,DateTimeOffset.UtcNow.ToUnixTimeSeconds());evt=ResultEvent(operation,next,S3ProgressEventKind.WorldAction,S3Skill.None,Math.Max(1,(int)Math.Ceiling(damage)),"mutant-damage-taken");}
                bool interrupts=HasExternalInjury(current,next);
                if(next.Vitals.Life==S2LifeState.Dead)await RegisterDeathLocked(s,next,operation,events:evt==null?null:new[]{evt});
                else await WriteSurvivor(s,next,operation,"Получено ранение ноги; проверьте кровотечение",extraEvent:evt);
                if(interrupts)s.ExternalDamageRevision++;
            }
            catch(Exception){Close(s.Player.OwnerClientId,s);}finally{s.Busy=false;}
        }
        async Task RegisterDeath(Session s,ExpeditionState candidate,Guid operation)
        {if(s.Busy||HasQueuedCombat(s)||(s.Closing&&!s.Detached))return;s.Busy=true;try{await RegisterDeathLocked(s,candidate,operation);}catch(Exception){Close(s.Player.OwnerClientId,s);}finally{s.Busy=false;}}
        async Task RegisterDeathLocked(Session s,ExpeditionState candidate,Guid operation,S2ActionJob job=null,IList<S3AuthoritativeEvent> events=null,
            IEnumerable<EntityWrite> additionalEntities=null,byte[] resultReceipt=null,DateTimeOffset? deathUtc=null,bool capturePose=true)
        {
            if(capturePose)Capture(s,candidate);
            var proposal=S2LifeRules.ProposeDeath(candidate,operation,S1InventoryCatalog.DeterministicId(operation,"corpse"),deathUtc??DateTimeOffset.UtcNow);
            var entities=new[]{new EntityWrite(proposal.Corpse.Id,"corpse",0,S2Corpse.Format,proposal.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(proposal.Corpse.ExpiresUnixSeconds))}.Concat(additionalEntities??Array.Empty<EntityWrite>());
            var receipt=resultReceipt??(job==null?Encoding.UTF8.GetBytes("S2_DEATH_REGISTERED"):SurvivalReceipt(job,"Персонаж погиб"));
            var raw=new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,proposal.Character.Encode())},entities,receipt);
            var interrupted=s.SurvivalJob;
            if(!s3Ready){raw=await PrepareRestoreCorpseScope(raw,proposal.Character);var saved=await CommitWorldDurableAsync(raw,lifetime.Token);AcceptSurvivor(s,proposal.Character,saved.Characters[0].Version,"Персонаж погиб; вещи остались на теле. Возрождение через180с");}
            else{
                var result=await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{s.Character,proposal.Character}},events??Array.Empty<S3AuthoritativeEvent>(),null,
                    interrupted!=null&&interrupted.BunkerId!=Guid.Empty?(Action<S3Realm>)(r=>EditS3JobReservation(r,interrupted,false)):null);
                AcceptSurvivor(s,result.Characters[s.Character],result.Versions[s.Character],"Персонаж погиб; вещи остались на теле. Возрождение через180с");
            }
            var record=await store.ReadEntityAsync(worldId,proposal.Corpse.Id,lifetime.Token);corpses[record.EntityId]=record;s.SurvivalJob=null;s.Pending=null;
        }
        async Task GatherSurvival(Session s,S2ActionJob job,ExpeditionState current)
        {
            if(job.Target>=(ulong)GatherPositions.Length||Vector3.Distance(s.Player.transform.position,GatherPositions[job.Target])>2.5f)throw new InvalidOperationException("Источник недоступен");
            Guid source=S1InventoryCatalog.DeterministicId(worldId,"s2-source-"+job.Target);
            if(!busyEntities.Add(source))throw new InvalidOperationException("Источник занят");
            try {
                var existing=await store.ReadEntityAsync(worldId,source,lifetime.Token);var stock=ReadStock(source,existing,5);
                if(stock.Count<=0)throw new InvalidOperationException("Источник исчерпан; восстановление через30 рабочих минут");
                var type=job.Target==0?S1ItemTemplate.Cloth:job.Target==1?S1ItemTemplate.Metal:job.Target==2?S1ItemTemplate.RepairKit:job.Target==3?S1ItemTemplate.Water:S1ItemTemplate.Food;
                var next=job.Target>=3?S2Rules.ProposeGatherNutrition(current,type,job.Result,1,true):S2Rules.ProposeGather(current,type,job.Result,job.Target==2?1:2);
                next.AwardGeneralXp(5);next.AddSkillXp(S3Skill.Gathering,5);
                var item=next.Items.Single(i=>i.Id==job.Result);var evt=ResultEvent(job.Operation,next,S3ProgressEventKind.Gather,S3Skill.Gathering,item.Quantity,"gather");evt.ItemId=item.Id;evt.ItemTemplate=item.Template;
                var result=await CommitS3EventsAsync(new WorldTransaction(worldId,s.Character,job.Operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},new[]{new EntityWrite(source,"harvest",existing?.Version??0,2,StockPayload(stock.Count-1,stock.Elapsed))},SurvivalReceipt(job,"Материалы собраны; источник уменьшился")),new Dictionary<Guid,ExpeditionState>{{s.Character,next}},new[]{evt});
                next=result.Characters[s.Character];stockAnchors[source]=Time.realtimeSinceStartupAsDouble;AcceptSurvivor(s,next,result.Versions[s.Character],"Материалы собраны; источник уменьшился");
            }finally{busyEntities.Remove(source);}
        }
    }
}
