using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.World.Population;
using DevGame.S1.Zone;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4PopulationHold
        {
            public Guid Epoch=Guid.NewGuid(),Carcass,Body,Job;
            public double Until,LastInput,NextHeartbeat;
            public bool BeginPending,Released;
        }
        readonly Dictionary<Session,S4PopulationHold> s4PopulationHolds=new Dictionary<Session,S4PopulationHold>();
        JObject S4PopulationQueueReply(Session session,Guid request,string reason)=>S4PopulationReply(session,request,session.State?.BodyId??Guid.Empty,session.Player?.NetworkObjectId??0,
            S4PopulationAdmission(session),Guid.Empty,"",false,false,true,"",reason);
        static bool IsS4PopulationCommand(string action)=>action=="population-harvest-begin"||action=="population-harvest-hold"||action=="population-harvest-cancel"||action=="population-harvest-complete";
        static Guid S4PopulationCarcass(JObject message)
        {
            var args=message["args"] as JObject??throw new InvalidOperationException("S4_POPULATION_ARGS");
            if(args.Count!=1||args.Properties().Any(p=>p.Name!="carcass")||!Guid.TryParse((string)args["carcass"],out var carcass)||carcass==Guid.Empty)
                throw new InvalidOperationException("S4_POPULATION_INTENT");
            return carcass;
        }
        PopulationCarver ReadS4PopulationCarver(Guid character)
        {
            var s=sessions.Values.SingleOrDefault(x=>x.Character==character);
<<<<<<< work/s4-staged/CompositionNext/source-15/conflicts/a4968ac6aec2a0af/ours.cs
            if(s?.State==null||s.Player==null||S4CharacterSpace(character)!=S4InterestIndex.Surface||!s4PopulationHolds.TryGetValue(s,out var hold))return null;
=======
            if(s?.State==null||s.Player==null||!s4PopulationHolds.TryGetValue(s,out var hold)||hold.Body!=s.State.BodyId)return null;
>>>>>>> work/s4-staged/CompositionNext/source-15/conflicts/a4968ac6aec2a0af/theirs.cs
            var knife=s.State.Items.SingleOrDefault(i=>i.Id==s.State.HandsId&&i.Template==S1ItemTemplate.Knife&&i.H>0&&i.ParentId==Guid.Empty);
            return new PopulationCarver{Character=character,Body=s.State.BodyId,Session=hold.Epoch,Tool=knife?.Id??Guid.Empty,Position=S4PopulationContent.Point(s.Player.transform.position),InjuryRevision=s.ExternalDamageRevision,
                ConnectedAuthority=CurrentS3Admission(s)&&s.Player.Avatar.HasServerAuthority()&&!s.Freezing,Conscious=s.State.Vitals.Life==S2LifeState.Conscious&&!s.State.Vitals.Sleeping,
                ActionRate=Math.Max(s.State.Vitals.Radiation,s.State.Vitals.Psi)>=50?.85f:1,
                HoldingSuitableTool=knife!=null&&s.SurvivalJob==null&&s.Pending==null&&s.State.Craft==null,
                HoldingAction=!hold.Released&&Time.realtimeSinceStartupAsDouble<=hold.Until};
        }
        // Узкий ephemeral путь до world gate: heartbeat продолжает подтверждать реальный input во время DB ACK.
        // Нет нового RPC, SQL, world mutation, очереди или фонового продления после отпускания.
        void ReceiveS4PopulationHold(Session session,Guid request,JObject message)
        {
            if(!S4WorldEnabled||!s4PopulationActive||s4PopulationFailed||!CurrentS3Admission(session)||session.Player==null)return;
            Guid carcass;try{carcass=S4PopulationCarcass(message);}catch(InvalidOperationException){return;}
            if(!s4PopulationHolds.TryGetValue(session,out var hold)||hold.Carcass!=carcass||hold.Body!=session.State.BodyId||hold.Released)return;
            double now=Time.realtimeSinceStartupAsDouble;
            if(now<hold.NextHeartbeat)return;hold.NextHeartbeat=now+.2;
            string status="interrupted",error=null;bool accepted=false;
            if(now<=hold.Until&&session.State.Vitals.Life==S2LifeState.Conscious&&!session.State.Vitals.Sleeping&&!session.Freezing&&session.Player.Avatar.HasServerAuthority())
            {
                hold.LastInput=now;hold.Until=now+1;
                var source=s4Population?.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);var job=source?.Carcass.Carving;
                if(hold.BeginPending){accepted=true;status="beginning";}
                else if(job!=null&&job.Session==hold.Epoch&&PopulationSimulation.Continuous(source,job,ReadS4PopulationCarver(session.Character),s4PopulationWorld))
                {accepted=true;status=job.Ready?"ready":"carving";}
                else {hold.Released=true;error="Разделка прервана. Отпустите клавишу взаимодействия.";}
            }
            else {hold.Released=true;error="Удержание прервано. Отпустите клавишу взаимодействия.";}
            SendS3(session,S4PopulationReply(session,request,hold.Body,session.Player.NetworkObjectId,S4PopulationAdmission(session),carcass,"population-harvest-hold",accepted,false,false,status,error));
        }
        JObject S4PopulationReply(Session session,Guid request,Guid body,ulong avatar,string admission,Guid carcass,string action,bool accepted,bool replayed,bool retry,string status,string error)
        {
            var source=s4Population?.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);var job=source?.Carcass.Carving;
            s4PopulationHolds.TryGetValue(session,out var hold);
            bool own=job!=null&&job.Actor==session.Character&&job.Body==body&&hold!=null&&job.Session==hold.Epoch;
            return new JObject{["operation"]=request.ToString("D"),["type"]="population-command",["accepted"]=accepted,["replayed"]=replayed,
                ["outcome"]=accepted?"committed":retry?"retry":"rejected",["retryable"]=!accepted&&retry,["command"]=action,["status"]=status,["durable"]=action!="population-harvest-hold",
                ["body"]=body.ToString("D"),["admission"]=admission,["avatar"]=avatar,["carcass"]=carcass.ToString("D"),
                ["job"]=own?job.Operation.ToString("D"):hold!=null&&hold.Body==body&&hold.Carcass==carcass&&hold.Job!=Guid.Empty?hold.Job.ToString("D"):"",["progress"]=own?job.Progress:0,["required"]=source==null?0:s4PopulationProfiles[source.Profile].CarvingSeconds,
                ["error"]=error==null?JValue.CreateNull():new JValue(error)};
        }
        async Task RunS4PopulationRequest(Session session,Guid request,JObject message)
        {
            // Всё, что определяет прежний input owner/body, захватывается ДО первого await.
            var player=session.Player;var authority=session.Authority;Guid queuedBody=session.State?.BodyId??Guid.Empty;
            ulong client=player==null?ulong.MaxValue:player.OwnerClientId,avatar=player?.NetworkObjectId??0;string admission=S4PopulationAdmission(session);
            bool entered=false,ownsBusy=false,accepted=false,replayed=false,receiptChecked=false,commitEntered=false,retry=false;
            string error=null,status="",action=(string)message["action"],intentAdmission=(string)message["populationAdmission"];Guid carcass=Guid.Empty,intentBody=Guid.Empty;S4PopulationHold beginHold=null;
            try
            {
                if(!IsS4PopulationCommand(action)||action=="population-harvest-hold")throw new InvalidOperationException("S4_POPULATION_INTENT");
                carcass=S4PopulationCarcass(message);
                if(!Guid.TryParse((string)message["populationBody"],out intentBody)||intentBody==Guid.Empty||string.IsNullOrEmpty(intentAdmission)||intentAdmission.Length>120)throw new InvalidOperationException("S4_POPULATION_OWNER_BINDING");
                // Только ephemeral input reservation; durable replay по-прежнему раньше mutable body gates.
                if(action=="population-harvest-begin"&&CurrentS3Admission(session)&&queuedBody==intentBody&&admission==intentAdmission&&queuedBody!=Guid.Empty&&!s4PopulationHolds.ContainsKey(session))
                {double now=Time.realtimeSinceStartupAsDouble;beginHold=new S4PopulationHold{Body=queuedBody,Carcass=carcass,Until=now+1,LastInput=now,BeginPending=true};s4PopulationHolds.Add(session,beginHold);}
                else if(action=="population-harvest-begin"&&intentBody==queuedBody&&intentAdmission==admission&&s4PopulationHolds.TryGetValue(session,out var existing)&&existing.Body==queuedBody&&existing.Carcass==carcass)beginHold=existing;
                else if(action=="population-harvest-cancel"&&intentBody==queuedBody&&intentAdmission==admission&&s4PopulationHolds.TryGetValue(session,out var stoppingHold)&&stoppingHold.Body==queuedBody&&stoppingHold.Carcass==carcass)stoppingHold.Released=true;
                await s4WorldGate.WaitAsync(lifetime.Token);entered=true;
                if(!S4WorldEnabled||!s4PopulationActive||s4PopulationFailed||!IntentSessionActive(session,player,client,authority))return;
                string binding=JsonConvert.SerializeObject(new{version=2,kind="s4-population",actor=session.Character,request,action,carcass,intentBody,intentAdmission});
                Guid operation=PopulationIds.Derive(worldId,"population-command:"+session.Character.ToString("D")+":"+request.ToString("D"));
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);receiptChecked=true;
                if(!IntentSessionActive(session,player,client,authority))return;
                if(prior!=null)
                {
                    if(prior.ActorCharacterId!=session.Character||Encoding.UTF8.GetString(prior.Result)!=binding)throw new InvalidOperationException("S4_POPULATION_REQUEST_REUSED");
                    accepted=true;replayed=true;
                    var old=s4Population.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass)?.Carcass.Carving;
                    status=action=="population-harvest-complete"?"complete":action=="population-harvest-cancel"?"cancelled":
                        old!=null&&old.Body==queuedBody&&beginHold!=null&&old.Session==beginHold.Epoch?(old.Ready?"ready":"carving"):"interrupted";
                    return;
                }
                if(S4PopulationAdmission(session)!=admission)throw new InvalidOperationException("Допуск изменился; проверьте состояние");
                if(intentBody!=queuedBody||intentAdmission!=admission)throw new InvalidOperationException("Сессия или тело прежнего действия изменились. Старое намерение не применено");
                if(queuedBody==Guid.Empty||session.State?.BodyId!=queuedBody)throw new InvalidOperationException("Тело персонажа изменилось; проверьте состояние");
                if(session.Busy||HasQueuedCombat(session)||session.Freezing||!S4SimulatedBody(session))throw new InvalidOperationException("Мир занят. Повторите действие");
                var before=session.State.Copy();Capture(session,before);long version=session.Version;var position=player.transform.position;Guid body=before.BodyId;
                if(before.Vitals.Life!=S2LifeState.Conscious||before.Vitals.Sleeping)throw new InvalidOperationException("Персонаж сейчас не может действовать");
                session.Busy=true;ownsBusy=true;s4WorldCaptureOwners.Add(session);RefreshS4PopulationScene();
                PopulationState next;var character=before;var events=new List<S3AuthoritativeEvent>();
                if(action=="population-harvest-begin")
                {
                    if(beginHold==null||beginHold.Released||beginHold.Body!=body||!s4PopulationHolds.TryGetValue(session,out var current)||!ReferenceEquals(beginHold,current))throw new InvalidOperationException("Разделка прервана. Отпустите клавишу взаимодействия.");
                    next=s4PopulationSimulation.ProposeBeginCarving(s4Population,carcass,operation,session.Character,s4PopulationWorld);beginHold.Job=operation;status="carving";
                }
                else if(action=="population-harvest-cancel")
                {
                    next=s4Population.Copy();var source=next.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass)??throw new InvalidOperationException("Труп не найден");var job=source.Carcass.Carving;
                    if(job!=null&&(job.Actor!=session.Character||job.Body!=body||!s4PopulationHolds.TryGetValue(session,out var hold)||job.Session!=hold.Epoch))throw new InvalidOperationException("Это действие другого персонажа");
                    source.Carcass.Carving=null;next.Revision=checked(next.Revision+1);status="cancelled";
                }
                else
                {
                    var proposal=ZoneS2PopulationBridge.ProposeHarvest(s4Population,before,carcass,s4PopulationWorld,s4PopulationProfiles);next=proposal.Population;character=proposal.Character;
                    foreach(var item in character.Items.Where(i=>!before.Items.Any(old=>old.Id==i.Id)))
                    {var e=ResultEvent(PopulationIds.Derive(operation,"output:"+item.Id.ToString("D")),character,S3ProgressEventKind.Gather,S3Skill.Gathering,item.Quantity,"population-harvest");e.ItemId=item.Id;e.ItemTemplate=item.Template;e.AwardSimpleActionXp=false;events.Add(e);}
                    if(events.Count>0)events[0].AwardSimpleActionXp=true;status="complete";
                }
                commitEntered=true;
                var result=await CommitS4PopulationState(next,session.Character,version,character,operation,Encoding.UTF8.GetBytes(binding),events,
                    guard:()=>IntentSessionActive(session,player,client,authority)&&S4PopulationAdmission(session)==admission&&session.State.BodyId==body&&session.Version==version&&(player.transform.position-position).sqrMagnitude<=.0225f&&
                        (action!="population-harvest-complete"||CanCompleteS4PopulationHarvest(session,carcass))&&(action!="population-harvest-begin"||CanBeginS4PopulationHarvest(next,session,carcass)));
                accepted=true;replayed=result.Replayed; // ACK boundary ДО любого fallible owner/world projection.
                if(action=="population-harvest-begin"&&beginHold!=null)
                {
                    beginHold.BeginPending=false;double ack=Time.realtimeSinceStartupAsDouble;
                    // Реальный ACK начинает короткий grace только при непрерывном живом input.
                    if(!beginHold.Released&&ack-beginHold.LastInput<=1&&IntentSessionActive(session,player,client,authority)&&session.State.BodyId==queuedBody)beginHold.Until=ack+1;
                }
                else s4PopulationHolds.Remove(session);
                AcceptSurvivor(session,result.Characters[session.Character],result.Versions[session.Character],status=="complete"?"Разделка сохранена":"Действие сохранено");
                ProjectS4Population();
            }
            catch(DBConcurrencyException){retry=true;error="Объект изменился. Повторите действие с тем же идентификатором";await ReloadS4Population();}
            catch(InvalidOperationException e){error=e.Message;retry=commitEntered||!receiptChecked||e.Message=="Мир занят. Повторите действие";}
            catch(OperationCanceledException){retry=true;}
            catch(Exception e){retry=true;Debug.LogWarning("S4_POPULATION_COMMAND_UNCONFIRMED "+e.GetType().Name);error="Операция не подтверждена. Повторите с тем же идентификатором";}
            finally
            {
                if(beginHold!=null&&accepted)beginHold.BeginPending=false;
                if(beginHold!=null&&!accepted&&!retry&&s4PopulationHolds.TryGetValue(session,out var current)&&ReferenceEquals(current,beginHold))s4PopulationHolds.Remove(session);
                if(ownsBusy){s4WorldCaptureOwners.Remove(session);session.Busy=false;}
                try
                {
                    if(IntentSessionActive(session,player,client,authority))SendS3(session,S4PopulationReply(session,request,queuedBody,avatar,admission,carcass,action,accepted,replayed,retry,status,error));
                }
                finally{if(entered)s4WorldGate.Release();s3Queued--;}
            }
        }
        bool CanBeginS4PopulationHarvest(PopulationState next,Session session,Guid carcass)
        {var source=next.Agents.Single(a=>a.Carcass?.Id==carcass);return PopulationSimulation.Continuous(source,source.Carcass.Carving,ReadS4PopulationCarver(session.Character),s4PopulationWorld);}
        bool CanCompleteS4PopulationHarvest(Session session,Guid carcass)
        {var source=s4Population.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);var job=source?.Carcass.Carving;return job!=null&&job.Ready&&job.Actor==session.Character&&PopulationSimulation.Continuous(source,job,ReadS4PopulationCarver(session.Character),s4PopulationWorld);}
    }
}
