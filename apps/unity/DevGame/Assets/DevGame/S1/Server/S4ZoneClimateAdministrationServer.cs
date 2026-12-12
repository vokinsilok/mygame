using System;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        bool s4WorldEditRunning,s4WorldEditQuarantined;
        double s4WorldEditBegan;
        // Update watchdog: при UNKNOWN не выпускаем старые тела/настройки обратно в gameplay.
        void WatchS4WorldEdit()
        {
            if(!s4WorldEditRunning||s4WorldEditQuarantined||Time.realtimeSinceStartupAsDouble-s4WorldEditBegan<=10)return;
            s4WorldEditQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var session in sessions.Values){session.Authority?.Revoke();if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}
            game.Status="S4_ADMIN_COMMIT_RECOVERY_REQUIRED";
            Debug.LogError("S4_ADMIN_COMMIT_RECOVERY_REQUIRED: immutable request retained; restart must read durable profile before admission");
        }
        bool IsS4WorldEdit(string action)=>IsS4ResourceMutation(action)||action=="admin-world-content-adopt"||action=="admin-change"||action=="admin-world-profile"||action=="admin-zone"||action=="admin-climate"||action=="admin-zone-calendar"||action=="vehicle-buy-confirm"||action=="admin-vehicle-content-activate";

        // Порядок как у host: world gate -> старый durable cut -> S3 lane -> clone -> ACK.
        // Запечатанный frame держит gate до финала/карантина. Его immutable plan не отменяется и не пересобирается.
        async Task RunS4WorldEdit(Session actor,Guid operation,JObject request,S4VehicleRequestFence vehicleFence=null)
        {
            bool entered=false,watching=false;
            try
            {
                if(!CurrentS3Admission(actor))throw new InvalidOperationException("Нет локального права управления миром");
                // Подтверждённый receipt разрешает узнать исход той же операции и после смены revision/роли.
                if(await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token)!=null)
                {await RunS3Request(actor,operation,request,vehicleFence,true);return;}
                bool purchase=(string)request["action"]=="vehicle-buy-confirm";
                var permission=(string)request["action"]=="admin-vehicle-content-activate"?S3WorldPermission.Content:S3WorldPermission.World;
                if((string)request["action"]=="admin-change")
                {var key=(string)S3Args(request)["key"];var definition=S3Administration.Definitions.SingleOrDefault(d=>d.Key==key);if(definition==null)throw new InvalidOperationException("Нет локального права на неизвестную настройку");permission=definition.Permission;}
                if(!purchase&&!IsS4ResourceMutation((string)request["action"])&&!S3Administration.Has(s3Realm.Administration,worldId,actor.Character,permission))throw new InvalidOperationException("Нет локального права управления миром");
                entered=await s4WorldGate.WaitAsync(TimeSpan.FromSeconds(10),lifetime.Token);
                if(!entered)throw new InvalidOperationException("Мир завершает устойчивый шаг. Повторите ту же операцию");
                if(s4WorldFailed||stopping||s4ZoneBridge==null)throw new InvalidOperationException("Мир ещё не готов к операции");
                s4WorldEditBegan=Time.realtimeSinceStartupAsDouble;s4WorldEditRunning=true;watching=true;
                double cut=s4WorldEditBegan;
                // Нулевой ms не требует нового frame; Busy/combat никогда не выбрасываются из старого cut.
                if(cut-s4ClockAnchor>=.001)await RunS4WorldTick(cut,true);
                if(s4WorldFailed||stopping||cut-s4ClockAnchor>=.001)throw new InvalidOperationException("Старый мировой шаг ещё не подтверждён. Повторите ту же операцию");
                await RunS3Request(actor,operation,request,vehicleFence,true); // Этот вызов владеет s3Queued decrement.
                return;
            }
            catch(OperationCanceledException){}
            catch(InvalidOperationException error){SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]=error.Message},error.Message.StartsWith("Нет локального",StringComparison.Ordinal)?"Rejected":"RetrySameOperation"));}
            catch(Exception error){Debug.LogWarning("S4_ADMIN_BOUNDARY_PENDING "+error.GetType().Name);SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Изменение не подтверждено. Повторите ту же операцию"},"RetrySameOperation"));}
            finally{if(!s4WorldEditQuarantined){if(watching)s4WorldEditRunning=false;if(entered)s4WorldGate.Release();}}
            s3Queued--;
        }
        JObject S4WorldEditReply(JObject request,Guid operation,JObject reply,string outcome,S3Work work=null)
        {
            if(S4WorldEnabled&&IsS4WorldEdit((string)request["action"]))
            {
                if(work?.S4MenuDurableAcknowledged==true){outcome="Accepted";reply["error"]="";reply["message"]=work.Message;}
                if(outcome=="Accepted")reply["error"]="";
                reply["worldEdit"]=new JObject{["operation"]=operation.ToString("D"),["action"]=(string)request["action"],["outcome"]=outcome};
            }
            return reply;
        }
        void RefreshS4ZoneClimateConfiguration(S3Work work,S4PublishedProfile candidate)
        {
            if(!S4WorldEnabled)return;
            // Snapshot строится из клона. Старый опубликованный профиль остаётся до durable ACK.
            work.Realm.Zone=S4ZoneClimateConfiguration.Reconfigure(work.Realm.Zone,candidate.Zone());
            work.Realm.Climate=S4ClimateRules.Reconfigure(work.Realm.Climate,s4ClimateSettings,candidate.Climate());
            foreach(var character in work.Characters.Values)S4ZoneArtifactRules.Bind(character,candidate.Zone());
        }
        void PublishS4ZoneClimateAfterAck()
        {
            if(!S4WorldEnabled||s3Realm?.Zone==null)return;
            var committed=S4Profile(s3Realm);var settings=committed.Zone();
            // В том числе надетые/неактивные экземпляры в уже живущем runtime. UID, charge и здоровье не меняются.
            foreach(var session in sessions.Values.Where(s=>s.State!=null))S4ZoneArtifactRules.Bind(session.State,settings);
        }
        bool ApplyS4ZoneClimateOperator(S3Work work,string action,JObject args)
        {
            if(action!="admin-world-profile"&&action!="admin-zone"&&action!="admin-climate"&&action!="admin-zone-calendar")return false;
            if(!S4WorldEnabled)throw new InvalidOperationException("Управление Зоной доступно в мире S4");
            var before=ProjectS4ZoneClimateOperator(work.Realm);string reason;
            if(action=="admin-world-profile")
            {
                reason=RequireS3DataEditor(work,args,S3WorldPermission.World,new[]{"values","revision","reason"});
                var values=args["values"] as JObject;if(values==null||values.Count<1||values.Count>32)throw new InvalidOperationException("Укажите от 1 до 32 связанных параметров");
                var candidate=work.Realm.Administration.Copy();var old=new JObject();
                foreach(var property in values.Properties())
                {
                    var definition=S4ZoneClimateConfiguration.Definitions.SingleOrDefault(d=>d.Key==property.Name)??throw new InvalidOperationException("Неизвестный параметр Зоны/климата");
                    if(property.Value.Type!=JTokenType.Integer&&property.Value.Type!=JTokenType.Float)throw new InvalidOperationException("Параметр должен быть числом");
                    decimal value=(decimal)property.Value;
                    if(value<definition.Minimum||value>definition.Maximum||definition.Integer&&decimal.Truncate(value)!=value)throw new InvalidOperationException("Значение вне границ: "+definition.Name);
                    old[property.Name]=S3Administration.Value(candidate,property.Name);candidate.Values[property.Name]=value;
                }
                if(old.ToString()==values.ToString())throw new InvalidOperationException("Значения не изменились");
                S4ZoneClimateConfiguration.Validate(candidate);work.Realm.Administration=candidate;
                RecordS3DataEdit(work,"Связанные параметры Зоны/климата",reason,old,(JObject)values.DeepClone());
                RefreshS3LiveConfiguration(work);work.Message="Связанные параметры применены одной ревизией; остатки фаз и выданные дозы сохранены";return true;
            }
            if(action=="admin-zone")
            {
                reason=RequireS3DataEditor(work,args,S3WorldPermission.World,new[]{"command","revision","reason"});
                var command=S4OperatorEnum<S4ZoneOperatorAction>(args,"command");ApplyS4ZoneOperator(work,command,work.Operation,"admin",0);
                work.Message=command==S4ZoneOperatorAction.Reform?"Одноразовое переформирование сохранено; существующие вещи оставлены":"Событие поставлено в общую очередь с предупреждением";
            }
            else if(action=="admin-climate")
            {
                reason=RequireS3DataEditor(work,args,S3WorldPermission.World,new[]{"command","weather","hour","revision","reason"});
                var command=S4OperatorEnum<S4ClimateOperatorAction>(args,"command");var settings=S4Profile(work.Realm).Climate();
                if(command==S4ClimateOperatorAction.Weather)
                    work.Realm.Climate=S4ClimateRules.SetWeather(work.Realm.Climate,S4OperatorEnum<S4Weather>(args,"weather"),settings);
                else
                {if(args["hour"].Type!=JTokenType.Integer&&args["hour"].Type!=JTokenType.Float)throw new InvalidOperationException("Укажите час 0…24");work.Realm.Climate=S4ClimateRules.SetTime(work.Realm.Climate,(double)args["hour"],settings);}
                work.Message=command==S4ClimateOperatorAction.Weather?"Плавный переход погоды сохранён":"Время суток сохранено; календарные сроки не изменены";
            }
            else
            {
                reason=RequireS3DataEditor(work,args,S3WorldPermission.World,new[]{"command","event","id","at","revision","reason"});
                var command=S4OperatorEnum<S4CalendarOperatorAction>(args,"command");var calendar=work.Realm.Administration.ZoneCalendar;
                if(command==S4CalendarOperatorAction.Add)
                {
                    if(args["at"].Type!=JTokenType.Integer)throw new InvalidOperationException("Укажите календарный срок");long at=(long)args["at"];
                    if(at<=work.Now||at>checked(work.Now+2678400)||calendar.Count>=64)throw new InvalidOperationException("Событие должно быть в следующих 31 сутках; предел календаря 64 записи");
                    calendar.Add(new S4ZoneCalendarEntry{Id=work.Operation,Action=S4OperatorEnum<S4ZoneOperatorAction>(args,"event"),UnixSeconds=at});work.Message="Одноразовое календарное событие сохранено";
                }
                else
                {var id=S3Id(args,"id");var entry=calendar.SingleOrDefault(e=>e.Id==id)??throw new InvalidOperationException("Запись календаря не найдена");calendar.Remove(entry);work.Message="Ожидающее событие удалено; уже выданные результаты сохранены";}
            }
            S4ZoneClimateConfiguration.Validate(work.Realm.Administration);work.Realm.Zone.Validate();
            RecordS3DataEdit(work,action,reason,before,ProjectS4ZoneClimateOperator(work.Realm));return true;
        }
        static T S4OperatorEnum<T>(JObject args,string key) where T:struct
        {if(args[key]?.Type!=JTokenType.String||!Enum.TryParse<T>((string)args[key],out var result)||!Enum.IsDefined(typeof(T),result))throw new InvalidOperationException("Выберите допустимое действие: "+key);return result;}
        void ApplyS4ZoneOperator(S3Work work,S4ZoneOperatorAction action,Guid eventId,string source,long notBefore)
        {
            if(action==S4ZoneOperatorAction.Reform)work.Realm.Zone=S4ZoneEventRules.Reform(work.Realm.Zone,eventId,true);
            else work.Realm.Zone=S4ZoneEventRules.Queue(work.Realm.Zone,eventId,action==S4ZoneOperatorAction.Emission?S4ZoneEventKind.Emission:S4ZoneEventKind.PsiStorm,source,notBefore,true);
        }
        async Task DispatchS4ZoneCalendar()
        {
            if(!S4WorldEnabled||s4WorldFailed||s3Realm?.Zone==null)return;
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();var entry=s3Realm.Administration.ZoneCalendar.Where(e=>!e.Completed&&e.UnixSeconds<=now).OrderBy(e=>e.UnixSeconds).ThenBy(e=>e.Id).FirstOrDefault();if(entry==null)return;
            Guid operation=S1InventoryCatalog.DeterministicId(entry.Id,"s4-zone-calendar-fire");S3Work work=null;
            try
            {
                // s3Lane уже принадлежит общему календарю; тот же coordinator, clone, receipt и WorldTransaction.
                work=await LockS3Work(s4WorldCoordinator,operation,new JObject{["action"]="calendar-zone"},new[]{s4WorldCoordinator});
                var occurrence=work.Realm.Administration.ZoneCalendar.Single(e=>e.Id==entry.Id);
                if(occurrence.Completed)throw new InvalidOperationException("S4_CALENDAR_ALREADY_COMMITTED");
                ApplyS4ZoneOperator(work,occurrence.Action,occurrence.Id,"calendar",occurrence.UnixSeconds);occurrence.Completed=true;
                RecordS3DataEdit(work,"Календарное событие Зоны","Наступил сохранённый календарный срок",new JObject{["id"]=occurrence.Id.ToString("D"),["at"]=occurrence.UnixSeconds},new JObject{["completed"]=true,["event"]=occurrence.Action.ToString()});
                work.Message="Календарное событие Зоны устойчиво принято";await CommitS3Work(work,"s4-calendar:"+entry.Id.ToString("N"));
            }
            finally{UnlockS3Work(work);}
        }
        JObject ProjectS4ZoneClimateOperator(S3Realm realm)
        {
            if(realm?.Zone==null||realm.Climate==null)return new JObject();
            var climate=S4ClimateRules.Sample(realm.Climate,S4Profile(realm).Climate(),0,0,0);var z=realm.Zone;
            return new JObject{["revision"]=realm.Administration.Revision,["hour"]=climate.Hour,["weather"]=climate.Weather.ToString(),["running"]=z.RunningMilliseconds,
                ["active"]=z.Active==null?JValue.CreateNull():new JObject{["EventId"]=z.Active.EventId.ToString("D"),["Kind"]=z.Active.Kind.ToString(),["Phase"]=z.Active.Phase.ToString(),["remaining"]=Math.Max(0,z.Active.PhaseEndsMilliseconds-z.RunningMilliseconds)},
                ["queue"]=new JArray(z.Queue.OrderBy(e=>e.Sequence).Select(e=>new JObject{["id"]=e.EventId.ToString("D"),["event"]=e.Kind.ToString(),["at"]=e.NotBeforeUnixSeconds})),
                ["calendar"]=new JArray(realm.Administration.ZoneCalendar.OrderBy(e=>e.UnixSeconds).Select(e=>new JObject{["id"]=e.Id.ToString("D"),["event"]=e.Action.ToString(),["at"]=e.UnixSeconds,["completed"]=e.Completed})),
                ["profile"]=new JObject(S4ZoneClimateConfiguration.Definitions.Select(d=>new JProperty(d.Key,S3Administration.Value(realm.Administration,d.Key))))};
        }
    }
}
