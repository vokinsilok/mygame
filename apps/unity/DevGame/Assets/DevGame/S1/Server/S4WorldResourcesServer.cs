using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text;
using DevGame.S2.Communication;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S4WorldResourceContent s4Resources;
        sealed class S4ResourceHold
        {
            public Session Session;public S1Player Player;public Guid Source,Body,Operation;public string Admission,Space;
            public ulong Injury;public float PartHealth;public Vector3 Position;public long Due;public bool Water;
        }
        readonly Dictionary<Guid,S4ResourceHold> s4ResourceWindows=new Dictionary<Guid,S4ResourceHold>();
        Guid S4ResourceRoot=>S1InventoryCatalog.DeterministicId(worldId,"s4-world-resource-stock");
        Guid S4ResourceActivation=>S1InventoryCatalog.DeterministicId(worldId,"s4-world-resource-content:"+s4Resources.Signature);
        long S4ResourceClock(S3Realm realm)=>realm.Zone?.RunningMilliseconds??throw new InvalidOperationException("Рабочее время мира ещё не подтверждено");
        static bool IsS4ResourceAction(string action)=>(action??"").StartsWith("resource-",StringComparison.Ordinal);
        static bool IsS4ResourceMutation(string action)=>action=="resource-window"||action=="resource-take"||action=="resource-water-complete";
        string S4ResourceAdmission(Session session)=>S2Communication.AdmissionScope((string)session.Ticket?["session_id"],(string)session.Ticket?["generation"]);
        void PrepareS4WorldResources(){if(S4WorldEnabled)s4Resources=new S4WorldResourceContent(S4Content);}
        void ResourceReady(Session session)
        {
            if(!S4WorldEnabled||s4Resources==null||!CurrentS3Admission(session)||session.Player==null||string.IsNullOrEmpty(S4ResourceAdmission(session))||session.Player.Avatar.VehicleSeated.Value||
                session.State.Vitals.Life!=S2LifeState.Conscious||session.State.Vitals.Sleeping||S4CharacterSpace(session.Character)!=S4InterestIndex.Surface)throw new InvalidOperationException("Источник доступен пешему персонажу на поверхности");
        }
        void NearS4Resource(Session s,S4WorldResourceDefinition d)
        {
            ResourceReady(s);
            if(Vector3.Distance(s.Player.transform.position,d.Position)>2.5f||!S4Content.CollisionReady(S4InterestIndex.Surface,d.Position,2)||
                !S4WorldResourceMarker.Present(d.Anchor,s4Resources.Signature,d.Position))throw new InvalidOperationException("Подойдите к видимому источнику");
            var eye=s.Player.Avatar.ServerEyePosition;var target=d.Position+Vector3.up*.5f;
            var delta=target-eye;
            if(delta.sqrMagnitude>1e-10f)
                foreach(var hit in S4PhysicsQuery.RaycastAll(S4PhysicsScene(S4InterestIndex.Surface),eye,delta.normalized,delta.magnitude,Physics.DefaultRaycastLayers))
                {
                    if(hit.collider.GetComponentInParent<S1Player>()==s.Player)continue;
                    if(d.Water&&S4WorldResourceMarker.OwnsObstacle(d.Anchor,s4Resources.Signature,d.Position,hit.collider))continue;
                    // Проверяется весь отрезок: насос не скрывает стену или другого игрока за ним.
                    throw new InvalidOperationException("Между персонажем и источником препятствие");
                }
        }
        bool S4ResourceHoldValid(Session s,S4ResourceHold h,bool holding)
        {
            if(h==null||h.Session!=s||h.Player!=s.Player||s.State?.BodyId!=h.Body||S4ResourceAdmission(s)!=h.Admission||s.ExternalDamageRevision!=h.Injury||s.State.Vitals.Parts.Sum()+.001f<h.PartHealth||
                S4CharacterSpace(s.Character)!=h.Space||holding&&Vector3.Distance(h.Position,s.Player.transform.position)>.15f)return false;
            try{NearS4Resource(s,s4Resources.Find(h.Source));return true;}catch(InvalidOperationException){return false;}
        }
        void RequireS4ResourceFence(S4ResourceHold h)
        {if(!S4ResourceHoldValid(h.Session,h,false))throw new InvalidOperationException("Обыск прерван движением, ранением или сменой входа");}
        void StepS4ResourceWindows()
        {foreach(var pair in s4ResourceWindows.ToArray())if(!S4ResourceHoldValid(pair.Value.Session,pair.Value,false))s4ResourceWindows.Remove(pair.Key);}
        bool CancelS4ResourceJob(Session s,S2ActionJob job)
        {if(job.Resource==null)return false;s4ResourceWindows.Remove(s.Character);Say(s,"Действие у источника прервано");return true;}
        async Task FinishS4ResourceJob(Session s,S2ActionJob job)
        {
            var h=job.Resource;
            if(!S4ResourceHoldValid(s,h,true)||S4ResourceClock(s3Realm)<h.Due){Say(s,"Действие у источника прервано");return;}
            s4ResourceWindows[s.Character]=h;
            if(!h.Water){Say(s,"Обыск завершён. Можно осмотреть общий запас");return;}
            var op=S1InventoryCatalog.DeterministicId(h.Operation,"s4-water-complete");
            s3Queued++;S3TimingQueue();await RunS3Request(s,op,new JObject{["server"]=serverId,["operation"]=op.ToString("D"),["action"]="resource-water-complete",["args"]=new JObject{["source"]=h.Source.ToString("D")}});
        }
        S4WorldResourceState ReadS4Resource(WorldEntityRecord row)
        {
            if(row==null)throw new InvalidOperationException("Источники карты ещё не приняты администратором");
            if(row.Kind!="world-resource-stock"||row.FormatVersion!=1||row.Tombstone||row.Payload.Length>1024*1024)throw new InvalidOperationException("S4_RESOURCE_ROOT_FORMAT");
            var state=JsonConvert.DeserializeObject<S4WorldResourceState>(Encoding.UTF8.GetString(row.Payload));S4WorldResourceRules.Validate(state,s4Resources);return state;
        }
        void WriteS4Resource(S3Work work,S4WorldResourceState state,WorldEntityRecord before)
        {
            var bytes=S3Bytes(state);if(bytes.Length>1024*1024)throw new InvalidOperationException("S4_RESOURCE_STOCK_BUDGET");
            work.S4ResourceMutation=true;work.AdditionalEntities.Add(new EntityWrite(S4ResourceRoot,"world-resource-stock",before?.Version??0,1,bytes));
        }
        async Task AdoptS4WorldResources(S3Work work,JObject args)
        {
            var existing=await store.ReadEntityAsync(worldId,S4ResourceRoot,lifetime.Token);
            if(existing!=null){ReadS4Resource(existing);work.Message+="; общие источники сохранены без сброса";return;}
            if(await store.ReadEntityAsync(worldId,S4ResourceActivation,lifetime.Token)!=null)throw new InvalidOperationException("S4_RESOURCE_RECEIPT_WITHOUT_ROOT_RECOVERY_REQUIRED");
            var state=S4WorldResourceRules.Create(s4Resources,S4ResourceClock(work.Realm),work.Operation);WriteS4Resource(work,state,null);
            work.AdditionalEntities.Add(new EntityWrite(S4ResourceActivation,"world-resource-content",0,1,S3Bytes(new{world=worldId,signature=s4Resources.Signature,operation=work.Operation,actor=work.Actor,reason=(string)args["reason"],factory=state.FactoryOperation})));
            if(s4Services.Matches(s3Realm.Administration.WorldContent))RecordS4WorldEdit(work,args,"admin-world-content-adopt-resources",new JObject{["resources"]=51,["signature"]=s4Resources.Signature});
            work.Message+="; приняты48общих ящиков и3водных насоса";
        }
        JObject ResourceNearby(Session s)
        {
            ResourceReady(s);var rows=new JArray();var point=s.Player.transform.position;
            foreach(var d in s4Resources.Sources.Where(d=>Vector3.Distance(point,d.Position)<=24&&S4WorldResourceMarker.Present(d.Anchor,s4Resources.Signature,d.Position)).OrderBy(d=>Vector3.SqrMagnitude(point-d.Position)))
                rows.Add(new JObject{["id"]=d.Id.ToString("D"),["name"]=d.Name,["water"]=d.Water,["distance"]=Math.Round(Vector3.Distance(point,d.Position),1),["near"]=Vector3.Distance(point,d.Position)<=2.5f});
            string[] names={"Ткань","Металлолом","Инструменты для ремонта","Источник воды","Пища"};
            for(int i=0;i<GatherPositions.Length;i++)if(Vector3.Distance(point,GatherPositions[i])<=24)
                rows.Add(new JObject{["id"]=S1InventoryCatalog.DeterministicId(worldId,"s2-source-"+i).ToString("D"),["name"]=names[i],["legacy"]=true,["distance"]=Math.Round(Vector3.Distance(point,GatherPositions[i]),1),["near"]=Vector3.Distance(point,GatherPositions[i])<=2.5f});
            return new JObject{["kind"]="nearby",["sources"]=rows};
        }
        S4ResourceHold ResourceWindow(Session s,Guid source)
        {
            if(!s4ResourceWindows.TryGetValue(s.Character,out var h)||h.Source!=source||!S4ResourceHoldValid(s,h,false)||S4ResourceClock(s3Realm)<h.Due)throw new InvalidOperationException("Сначала завершите обыск источника");return h;
        }
        void BeginS4Resource(S3Work work,Guid source)
        {
            var s=work.Sessions.Single(s=>s.Character==work.Actor);ResourceReady(s);
            if(s.Pending!=null||s.State.Craft!=null||s.SurvivalJob!=null)throw new InvalidOperationException("Сначала завершите текущее действие");
            for(int i=0;i<GatherPositions.Length;i++)if(source==S1InventoryCatalog.DeterministicId(worldId,"s2-source-"+i))
            {if(Vector3.Distance(s.Player.transform.position,GatherPositions[i])>2.5f)throw new InvalidOperationException("Подойдите к источнику");BeginSurvivalJob(s,new S2ActionJob{Operation=S1InventoryCatalog.DeterministicId(work.Operation,"legacy-gather-complete"),Request=work.Operation,Action=S2Action.Gather,Target=(ulong)i,Result=S1InventoryCatalog.DeterministicId(work.Operation,"result"),Position=s.Player.transform.position,ExternalDamageRevision=s.ExternalDamageRevision});work.Message="Сбор начат";return;}
            var d=s4Resources.Find(source);NearS4Resource(s,d);
            var h=new S4ResourceHold{Session=s,Player=s.Player,Source=source,Body=s.State.BodyId,Operation=work.Operation,Admission=S4ResourceAdmission(s),Space=S4InterestIndex.Surface,Injury=s.ExternalDamageRevision,Position=s.Player.transform.position,PartHealth=s.State.Vitals.Parts.Sum(),Water=d.Water};
            double duration=d.Water?S4WorldResourceRules.WaterSeconds:S4WorldResourceRules.SearchDelaySeconds+S4WorldResourceRules.SearchSeconds*(double)S3ProgressRules.ActionTimeMultiplier(work.Realm.Progress,s.State,S3Skill.Gathering);
            h.Due=checked(S4ResourceClock(work.Realm)+(long)Math.Ceiling(duration*1000));s4ResourceWindows.Remove(s.Character);
            s.SurvivalJob=new S2ActionJob{Action=S2Action.Gather,Operation=work.Operation,Request=work.Operation,Position=h.Position,ExternalDamageRevision=h.Injury,Resource=h};
            s.Player.ActionDuration.Value=(float)duration;s.Player.ActionEnds.Value=(float)(game.Network.ServerTime.Time+duration);work.Message=d.Water?"Собираем воду":"Обыск начат. Оставайтесь рядом";
        }
        JObject ResourceView(Session s,S4WorldResourceDefinition d,S4WorldResourceState state)
        {
            if(s.SurvivalJob?.Resource is S4ResourceHold pending&&pending.Source==d.Id)
                return new JObject{["kind"]="holding",["source"]=d.Id.ToString("D"),["name"]=d.Name,["remaining_ms"]=Math.Max(0,pending.Due-S4ResourceClock(s3Realm))};
            var h=ResourceWindow(s,d.Id);var stock=state.Sources.Single(v=>v.Id==d.Id);var rows=new JArray();
            if(!h.Water)foreach(var item in stock.Items)rows.Add(new JObject{["id"]=item.Id.ToString("D"),["name"]=S4WorldResourceRules.ItemName(item.Template),["quantity"]=item.Quantity,["contaminated"]=item.Contaminated});
            return new JObject{["kind"]="stock",["source"]=d.Id.ToString("D"),["name"]=d.Name,["revision"]=stock.Revision,["items"]=rows,["water"]=h.Water};
        }
        async Task<bool?> ApplyS4ResourceIntent(S3Work work,string action,JObject args)
        {
            if(!IsS4ResourceAction(action))return null;
            var s=work.Sessions.Single(s=>s.Character==work.Actor);ResourceReady(s);
            if(action=="resource-nearby"){RequireS4Args(args);work.Detail["resources"]=ResourceNearby(s);return true;}
            if(action=="resource-cancel"){RequireS4Args(args);if(s.SurvivalJob?.Resource!=null){s.SurvivalJob=null;s.Player.ActionEnds.Value=0;}s4ResourceWindows.Remove(s.Character);work.Detail["resources"]=ResourceNearby(s);return true;}
            Guid source=S3Id(args,"source");
            if(action=="resource-open")
            {
                RequireS4Args(args,"source");
                if(s.SurvivalJob?.Resource?.Operation==work.Operation){if(s.SurvivalJob.Resource.Source!=source)throw new InvalidOperationException("Идентификатор уже принадлежит другому источнику");work.Detail["resources"]=new JObject{["kind"]="holding",["source"]=source.ToString("D"),["remaining_ms"]=Math.Max(0,s.SurvivalJob.Resource.Due-S4ResourceClock(work.Realm))};return true;}
                if(s4ResourceWindows.TryGetValue(s.Character,out var completed)&&completed.Operation==work.Operation)
                {if(completed.Source!=source||!S4ResourceHoldValid(s,completed,false))throw new InvalidOperationException("Действие прервано. Начните новый обыск");work.Detail["resources"]=new JObject{["kind"]="opened",["source"]=source.ToString("D"),["water"]=completed.Water};return true;}
                // Не разрешать новый51source до explicit factory. Пятьlegacy UID не переназначаются.
                bool legacy=Enumerable.Range(0,5).Any(i=>source==S1InventoryCatalog.DeterministicId(worldId,"s2-source-"+i));
                if(!legacy){if(!s4Services.Matches(work.Realm.Administration.WorldContent))throw new InvalidOperationException("Пакет карты ещё не принят");ReadS4Resource(await store.ReadEntityAsync(worldId,S4ResourceRoot,lifetime.Token));}
                BeginS4Resource(work,source);work.Detail["resources"]=new JObject{["kind"]="holding",["source"]=source.ToString("D"),["legacy"]=legacy,["remaining_ms"]=s.SurvivalJob?.Resource==null?0:Math.Max(0,s.SurvivalJob.Resource.Due-S4ResourceClock(work.Realm))};return true;
            }
            if(action!="resource-window"&&action!="resource-take"&&action!="resource-water-complete")throw new InvalidOperationException("Неизвестное действие источника");
            var d=s4Resources.Find(source);NearS4Resource(s,d);
            if(s.State.Craft!=null||s.Pending!=null||s.SurvivalJob!=null&&s.SurvivalJob.Resource==null)throw new InvalidOperationException("Сначала завершите текущее действие");
            var window=s.SurvivalJob?.Resource;
            if(window==null)window=ResourceWindow(s,source);
            if(window.Source!=source||!S4ResourceHoldValid(s,window,false))throw new InvalidOperationException("Обыск прерван");
            work.S4ResourceFence=window;
            var row=await store.ReadEntityAsync(worldId,S4ResourceRoot,lifetime.Token);var state=ReadS4Resource(row);bool changed=S4WorldResourceRules.Advance(state,s4Resources,S4ResourceClock(work.Realm));
            if(action=="resource-window")RequireS4Args(args,"source");
            else
            {
                var h=ResourceWindow(s,source);work.S4ResourceFence=h;
                if(action=="resource-water-complete")
                {RequireS4Args(args,"source");if(!h.Water||work.Operation!=S1InventoryCatalog.DeterministicId(h.Operation,"s4-water-complete"))throw new InvalidOperationException("Сбор воды прерван");}
                else{RequireS4Args(args,"source","revision","item");if(args["revision"]?.Type!=JTokenType.Integer)throw new InvalidOperationException("Обновите версию источника");if(h.Water)throw new InvalidOperationException("Вода собирается отдельным действием");}
                var stock=state.Sources.Single(v=>v.Id==source);var item=h.Water?stock.Items.FirstOrDefault()?.Id??Guid.Empty:S3Id(args,"item");
                long revision=h.Water?stock.Revision:(long?)args["revision"]??-1;
                var next=S4WorldResourceRules.Take(state,s4Resources,source,revision,item,work.Characters[work.Actor]);
                next.AwardGeneralXp(5);next.AddSkillXp(S3Skill.Gathering,5);work.Characters[work.Actor]=next;work.RequiredCharacterWrites.Add(work.Actor);changed=true;
                var gathered=next.Items.Single(i=>i.Id==item);var evt=ResultEvent(work.Operation,next,S3ProgressEventKind.Gather,S3Skill.Gathering,gathered.Quantity,"gather");
                evt.ItemId=item;evt.ItemTemplate=gathered.Template;evt.LocationId=d.Place;
                await VerifyS3EventUnclaimedAsync(evt.Id);AddS3EventReceipt(work,evt);StageS4TerritoryEvents(work,new[]{evt});
                ApplyProgress(work,S3ProgressRules.ApplyEvent(work.Realm.Progress,work.Characters,work.Actor,S1InventoryCatalog.DeterministicId(evt.Id,"progress"),work.Now,evt,ProgressAccess(work.Realm,work.Actor,work.Characters),ProgressSettings(work.Realm)));
                work.Message=h.Water?"Вода собрана. Перед питьём обработайте её":"Предметы перенесены из общего запаса";
            }
            work.Detail["resources"]=ResourceView(s,d,state);
            if(changed){WriteS4Resource(work,state,row);return false;}return true;
        }
        void QuarantineS4WorldResources()
        {
            s4WorldEditQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var s in sessions.Values){s.Authority?.Revoke();if(s.Player!=null)s.Player.Avatar.StopServerSimulation();}
            game.Status="S4_WORLD_RESOURCE_RECOVERY_REQUIRED";Debug.LogError("S4_WORLD_RESOURCE_RECOVERY_REQUIRED: immutable request retained; no reset/refund");
        }
    }
}
