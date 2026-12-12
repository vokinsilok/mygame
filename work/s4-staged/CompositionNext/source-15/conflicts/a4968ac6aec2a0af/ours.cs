using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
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
            public Guid Epoch=Guid.NewGuid(),Carcass;
            public double Until;
            public readonly Dictionary<Guid,string> Requests=new Dictionary<Guid,string>();
        }
        readonly Dictionary<Session,S4PopulationHold> s4PopulationHolds=new Dictionary<Session,S4PopulationHold>();
        JObject S4PopulationQueueReply(Guid request,string reason)=>new JObject{["operation"]=request.ToString("D"),["type"]="population-command",["accepted"]=false,["replayed"]=false,["status"]="retry",["retryable"]=true,["error"]=reason};
        static bool IsS4PopulationCommand(string action)=>action=="population-harvest-begin"||action=="population-harvest-hold"||action=="population-harvest-cancel"||action=="population-harvest-complete";
        PopulationCarver ReadS4PopulationCarver(Guid character)
        {
            var s=sessions.Values.SingleOrDefault(x=>x.Character==character);
            if(s?.State==null||s.Player==null||S4CharacterSpace(character)!=S4InterestIndex.Surface||!s4PopulationHolds.TryGetValue(s,out var hold))return null;
            var knife=s.State.Items.SingleOrDefault(i=>i.Id==s.State.HandsId&&i.Template==S1ItemTemplate.Knife&&i.H>0&&i.ParentId==Guid.Empty);
            return new PopulationCarver{Character=character,Body=s.State.BodyId,Session=hold.Epoch,Tool=knife?.Id??Guid.Empty,Position=S4PopulationContent.Point(s.Player.transform.position),InjuryRevision=s.ExternalDamageRevision,
                ConnectedAuthority=CurrentS3Admission(s)&&s.Player.Avatar.HasServerAuthority()&&!s.Freezing,Conscious=s.State.Vitals.Life==S2LifeState.Conscious&&!s.State.Vitals.Sleeping,
                ActionRate=Math.Max(s.State.Vitals.Radiation,s.State.Vitals.Psi)>=50?.85f:1,
                HoldingSuitableTool=knife!=null&&s.SurvivalJob==null&&s.Pending==null&&s.State.Craft==null,HoldingAction=Time.realtimeSinceStartupAsDouble<=hold.Until};
        }
        async Task RunS4PopulationRequest(Session session,Guid request,JObject message)
        {
            bool entered=false,ownsBusy=false,accepted=false,replayed=false;string error=null,status="";Guid carcass=Guid.Empty;
            var player=session.Player;var authority=session.Authority;ulong client=player==null?ulong.MaxValue:player.OwnerClientId;
            try
            {
                await s4WorldGate.WaitAsync(lifetime.Token);entered=true;
                if(!S4WorldEnabled||!s4PopulationActive||s4PopulationFailed||!IntentSessionActive(session,player,client,authority))return;
                string action=(string)message["action"];var args=message["args"] as JObject??throw new InvalidOperationException("S4_POPULATION_ARGS");
                if(!IsS4PopulationCommand(action)||args.Properties().Any(p=>p.Name!="carcass")||!Guid.TryParse((string)args["carcass"],out carcass)||carcass==Guid.Empty)throw new InvalidOperationException("S4_POPULATION_INTENT");
                string binding=JsonConvert.SerializeObject(new{version=1,kind="s4-population",actor=session.Character,request,action,carcass});
                Guid operation=PopulationIds.Derive(worldId,"population-command:"+session.Character.ToString("D")+":"+request.ToString("D"));
                // Hold — только heartbeat текущего session/body/claim, без I/O на каждом simulation frame.
                if(action=="population-harvest-hold")
                {
                    if(!s4PopulationHolds.TryGetValue(session,out var hold)||hold.Carcass!=carcass)throw new InvalidOperationException("S4_POPULATION_HOLD_WITHOUT_BEGIN");
                    if(hold.Until<Time.realtimeSinceStartupAsDouble){s4PopulationHolds.Remove(session);throw new InvalidOperationException("S4_POPULATION_HOLD_INTERRUPTED");}
                    if(hold.Requests.TryGetValue(request,out var old)&&old!=binding)throw new InvalidOperationException("S4_POPULATION_REQUEST_REUSED");
                    if(hold.Requests.Count>=512&&!hold.Requests.ContainsKey(request))hold.Requests.Remove(hold.Requests.Keys.First());
                    hold.Requests[request]=binding;hold.Until=Time.realtimeSinceStartupAsDouble+1;
                    var source=s4Population.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);
                    if(source?.Carcass.Carving==null||source.Carcass.Carving.Session!=hold.Epoch||!PopulationSimulation.Continuous(source,source.Carcass.Carving,ReadS4PopulationCarver(session.Character),s4PopulationWorld))throw new InvalidOperationException("S4_POPULATION_HOLD_INTERRUPTED");
                    accepted=true;status=source.Carcass.Carving.Ready?"ready":"carving";return;
                }
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                if(!IntentSessionActive(session,player,client,authority))return;
                if(prior!=null)
                {if(prior.ActorCharacterId!=session.Character||Encoding.UTF8.GetString(prior.Result)!=binding)throw new InvalidOperationException("S4_POPULATION_REQUEST_REUSED");accepted=true;replayed=true;status="replayed";return;}
                if(session.Busy||HasQueuedCombat(session)||session.Freezing||!S4SimulatedBody(session))throw new InvalidOperationException("Мир занят. Повторите действие");
                var before=session.State.Copy();Capture(session,before);long version=session.Version;var position=player.transform.position;Guid body=before.BodyId;
                if(before.Vitals.Life!=S2LifeState.Conscious||before.Vitals.Sleeping)throw new InvalidOperationException("Персонаж сейчас не может действовать");
                session.Busy=true;ownsBusy=true;s4WorldCaptureOwners.Add(session);RefreshS4PopulationScene();
                PopulationState next;var character=before;var events=new List<S3AuthoritativeEvent>();
                if(action=="population-harvest-begin")
                {
                    if(s4PopulationHolds.TryGetValue(session,out var previous)&&!s4Population.Agents.Any(a=>a.Carcass?.Carving?.Actor==session.Character&&a.Carcass.Carving.Session==previous.Epoch))s4PopulationHolds.Remove(session);
                    if(s4PopulationHolds.TryGetValue(session,out previous)&&previous.Carcass!=carcass)throw new InvalidOperationException("Сначала прекратите текущую разделку");
                    if(!s4PopulationHolds.TryGetValue(session,out var hold)){hold=new S4PopulationHold{Carcass=carcass};s4PopulationHolds.Add(session,hold);}
                    hold.Until=Time.realtimeSinceStartupAsDouble+1;
                    next=s4PopulationSimulation.ProposeBeginCarving(s4Population,carcass,operation,session.Character,s4PopulationWorld);status="carving";
                }
                else if(action=="population-harvest-cancel")
                {
                    next=s4Population.Copy();var source=next.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass)??throw new InvalidOperationException("Труп не найден");
                    var job=source.Carcass.Carving;
                    if(job!=null&&(job.Actor!=session.Character||job.Body!=body||!s4PopulationHolds.TryGetValue(session,out var hold)||job.Session!=hold.Epoch))throw new InvalidOperationException("Это действие другого персонажа");
                    source.Carcass.Carving=null;next.Revision=checked(next.Revision+1);status="cancelled";
                }
                else
                {
                    // Выбор выхода полностью серверный: parts64..79 и contaminated meat исходного каталога.
                    var proposal=ZoneS2PopulationBridge.ProposeHarvest(s4Population,before,carcass,s4PopulationWorld,s4PopulationProfiles);next=proposal.Population;character=proposal.Character;
                    var outputs=character.Items.Where(i=>!before.Items.Any(old=>old.Id==i.Id)).ToArray();
                    foreach(var item in outputs)
                    {var e=ResultEvent(PopulationIds.Derive(operation,"output:"+item.Id.ToString("D")),character,S3ProgressEventKind.Gather,S3Skill.Gathering,item.Quantity,"population-harvest");e.ItemId=item.Id;e.ItemTemplate=item.Template;e.AwardSimpleActionXp=false;events.Add(e);}
                    if(events.Count>0)events[0].AwardSimpleActionXp=true;status="complete";
                }
                var result=await CommitS4PopulationState(next,session.Character,version,character,operation,Encoding.UTF8.GetBytes(binding),events,
                    guard:()=>IntentSessionActive(session,player,client,authority)&&session.State.BodyId==body&&session.Version==version&&(player.transform.position-position).sqrMagnitude<=.0225f&&
                        (action!="population-harvest-complete"||CanCompleteS4PopulationHarvest(session,carcass))&&
                        (action!="population-harvest-begin"||CanBeginS4PopulationHarvest(next,session,carcass)));
                AcceptSurvivor(session,result.Characters[session.Character],result.Versions[session.Character],status=="complete"?"Разделка сохранена":"Действие сохранено");
                if(action!="population-harvest-begin")s4PopulationHolds.Remove(session);accepted=true;replayed=result.Replayed;ProjectS4Population();
            }
            catch(DBConcurrencyException){error="Объект изменился. Повторите действие с тем же идентификатором";await ReloadS4Population();}
            catch(InvalidOperationException e){error=e.Message;}
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S4_POPULATION_COMMAND_UNCONFIRMED "+e.GetType().Name);error="Операция не подтверждена. Повторите с тем же идентификатором";}
            finally
            {
                if(ownsBusy){s4WorldCaptureOwners.Remove(session);session.Busy=false;}
                if(IntentSessionActive(session,player,client,authority))
                {var source=s4Population?.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);var own=source?.Carcass.Carving?.Actor==session.Character?source.Carcass.Carving:null;
                    SendS3(session,new JObject{["operation"]=request.ToString("D"),["type"]="population-command",["accepted"]=accepted,["replayed"]=replayed,["status"]=status,["carcass"]=carcass.ToString("D"),["progress"]=own?.Progress??0,["required"]=source==null?0:s4PopulationProfiles[source.Profile].CarvingSeconds,["error"]=error==null?JValue.CreateNull():new JValue(error)});}
                if(entered)s4WorldGate.Release();s3Queued--;
            }
        }
        bool CanBeginS4PopulationHarvest(PopulationState next,Session session,Guid carcass)
        {var source=next.Agents.Single(a=>a.Carcass?.Id==carcass);return PopulationSimulation.Continuous(source,source.Carcass.Carving,ReadS4PopulationCarver(session.Character),s4PopulationWorld);}
        bool CanCompleteS4PopulationHarvest(Session session,Guid carcass)
        {var source=s4Population.Agents.SingleOrDefault(a=>a.Carcass?.Id==carcass);var job=source?.Carcass.Carving;return job!=null&&job.Ready&&job.Actor==session.Character&&PopulationSimulation.Continuous(source,job,ReadS4PopulationCarver(session.Character),s4PopulationWorld);}
    }
}
