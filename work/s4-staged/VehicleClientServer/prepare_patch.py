from pathlib import Path
import difflib,json,hashlib
HERE=Path(__file__).resolve().parent
BASE=HERE.parent/'composed/source-03/source-overlay'
SERVER='apps/unity/DevGame/Assets/DevGame/S1/Server/'
RUNTIME='apps/unity/DevGame/Assets/DevGame/S1/Runtime/'
changes={}
def edit(path,old,new):
    before=changes.get(path,(BASE/path).read_text())
    if before.count(old)!=1: raise RuntimeError('nonunique patch context: '+path+' '+old[:100])
    changes[path]=before.replace(old,new,1)
edit(SERVER+'S4VehicleServerMotor.cs','        public Guid ControlGeneration=>controlGeneration;','''        public Guid ControlGeneration=>controlGeneration;
        public float ControlDeadmanSeconds=>profile.DeadmanSeconds;
        public float ControlInputIntervalSeconds=>profile.MinimumInputIntervalSeconds;
        public S4VehicleCategory ControlCategory=>profile.Category;
        // Просмотр не вызывает RefreshDriver/RevokeControl и не сбрасывает clock/sequence.
        public bool TryReadCurrentControl(Guid epoch,S4VehicleDriverIdentity identity,out Guid generation,out ulong sequence)
        {
            generation=Guid.Empty;sequence=0;double now=Time.realtimeSinceStartupAsDouble;
            if(!ServerBound||epoch!=runtimeEpoch||controlGeneration==Guid.Empty||identity==null||
                identity.CharacterId!=driverCharacter||identity.BodyId!=driverBody||identity.SessionId!=driverSession||identity.SenderClientId!=driverPeer||
                !Finite(now)||identity.LeaseExpiresMonotonicSeconds<=now||lastInputAt>=0&&now-lastInputAt>profile.DeadmanSeconds)return false;
            generation=controlGeneration;sequence=acceptedSequence;return true;
        }''')
edit(SERVER+'S4VehicleAuthorityServer.cs','''            live.GrantedGeneration=generation;
            var seat''','''            var seat''')
edit(SERVER+'S4VehicleAuthorityServer.cs','''            SendS3(driver,new JObject{["type"]="vehicle-control",["vehicle"]=vehicle.Id.ToString("D"),["epoch"]=s4VehicleEpoch.ToString("D"),
                ["generation"]=generation.ToString("D"),["sequence"]=live.Motor.LastAcceptedSequence});''','''            try
            {
                var grant=ProjectS4VehicleControl(driver,vehicle.Id,Guid.Empty);
                live.GrantedGeneration=generation;SendS3(driver,grant);
            }
            catch(InvalidOperationException){ } // Grant не выдаётся до совпадения seat/avatar/motor.''')
edit(SERVER+'S3WorldServer.cs','''            public S4VehicleCommitPlan S4Vehicles;''','''            public S4VehicleCommitPlan S4Vehicles;
            public S4VehicleQuote VehicleConfirmation;''')
edit(SERVER+'S3WorldServer.cs','''                if(action=="vehicle-cargo-view"){''','''                if(action=="vehicle-control-view"||action=="vehicle-inspect-view"||action=="vehicle-quote")
                {RunS4VehiclePrivateView(actor,operation,request);return;}
                if(action=="vehicle-cargo-view"){''')
edit(SERVER+'S3WorldServer.cs','''                var resolved=await ResolveS3Request(request);
                var affected''','''                // Исходный точный request hash/receipt проверен выше, ДО lookup/expiry token.
                S4VehicleQuote vehicleConfirmation=null;
                var vehicleRequest=request;
                if(action=="vehicle-confirm")vehicleRequest=ResolveS4VehicleConfirmation(actor,request,out vehicleConfirmation);
                var resolved=await ResolveS3Request(vehicleRequest);
                var affected''')
edit(SERVER+'S3WorldServer.cs','''                bool readOnly=await ApplyS3Command(work);''','''                work.VehicleConfirmation=vehicleConfirmation;
                bool readOnly=await ApplyS3Command(work);''')
# Share the exact parser and real context with views/quotes. Actual reservations stay at ApplyIntent.
edit(SERVER+'S4VehicleIntentsServer.cs','''            var fields=new HashSet<string>''','''            var command=ParseS4VehicleCommand(args);
            if(S4VehicleRequiresQuote(command)&&work.VehicleConfirmation==null)throw new InvalidOperationException("Сначала получите смету и отдельно подтвердите действие");
            var context=BuildS4VehicleContext(work,command,true,out var liveSession,out var identity);
            var actor=work.Characters[work.Actor];var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==command.VehicleId);
            long simulation=context.SimulationMilliseconds;var p=liveSession.Player.transform.position;
            if(work.VehicleConfirmation!=null)ValidateS4VehicleConfirmation(work,command,context,liveSession);
            var result=S4VehicleRules.ApplyIntent(work.Realm.Vehicles,work.Realm.Society,work.Characters,work.Operation,command,context,s4VehicleSettings,SocietySettings(work.Realm,work.Characters));
            if(command.Action==S4VehicleAction.Exit)
            {
                var exit=context.ExitPose;work.S4Vehicles.Exits.Add(new S4VehicleExit{Character=work.Actor,Body=actor.BodyId,Vehicle=vehicle.Id,
                    Position=new Vector3(exit.X,exit.Y,exit.Z),Yaw=exit.Yaw});
            }
            if(command.Action==S4VehicleAction.Enter)
            {
                liveSession.Player.Avatar.ServerMovementAllowed=false;work.RequiredCharacterWrites.Add(work.Actor);
            }
            if(command.Action==S4VehicleAction.Issue)work.S4Vehicles.ExplicitRestores.Add(vehicle.Id);
            if(result.WorkId==work.Operation)
            {
                var pending=work.Realm.Vehicles.Work.Single(w=>w.Id==result.WorkId);
                if(!s4VehicleWork.TryGetValue(pending.Id,out var continuity))
                {
                    continuity=new S4VehicleWorkContinuity{Id=pending.Id,Actor=work.Actor,Body=actor.BodyId,Session=identity.SessionId,Peer=identity.SenderClientId,
                        Vehicle=vehicle.Id,Tool=pending.ToolId,Since=pending.StartedSimulationMilliseconds,LastSample=pending.StartedSimulationMilliseconds,
                        ActorPosition=p,VehiclePosition=new Vector3(vehicle.Pose.X,vehicle.Pose.Y,vehicle.Pose.Z),LockRevision=vehicle.LockRevision,
                        DamageRevision=liveSession.ExternalDamageRevision,Roll=S4VehicleRollOnce(work.Operation),Location=vehicle.Location,
                        NeedsTechnician=pending.Kind!=S4VehicleWorkKind.Hack};s4VehicleWork.Add(pending.Id,continuity);
                }
            }
            work.Message=result.Message;work.Detail["vehicle"]=new JObject{["id"]=vehicle.Id.ToString("D"),["work"]=result.WorkId.ToString("D"),["success"]=result.Success};
            return true;
        }
        static S4VehicleCommand ParseS4VehicleCommand(JObject args)
        {
            var fields=new HashSet<string>''')
edit(SERVER+'S4VehicleIntentsServer.cs','''            var command=new S4VehicleCommand{''','''            var command=new S4VehicleCommand{''')
edit(SERVER+'S4VehicleIntentsServer.cs','''            var actor=work.Characters[work.Actor];var liveSession=work.Sessions.SingleOrDefault(s=>s.Character==work.Actor);
            if(liveSession?.Player==null||!TryS4LiveIdentity(liveSession.Player.OwnerClientId,out var identity,out var current)||!ReferenceEquals(current,liveSession)||identity.BodyId!=actor.BodyId)''','''        }
        S4VehicleContext BuildS4VehicleContext(S3Work work,S4VehicleCommand command,bool reserve,out Session liveSession,out S4VehicleDriverIdentity identity)
        {
            var actor=work.Characters[work.Actor];liveSession=work.Sessions.SingleOrDefault(s=>s.Character==work.Actor);
            if(liveSession?.Player==null||!TryS4LiveIdentity(liveSession.Player.OwnerClientId,out identity,out var current)||!ReferenceEquals(current,liveSession)||identity.BodyId!=actor.BodyId)''')
edit(SERVER+'S4VehicleIntentsServer.cs','''            StageS4VehicleBoundary(work,vehicle.Id);''','''            if(reserve)StageS4VehicleBoundary(work,vehicle.Id);''')
edit(SERVER+'S4VehicleIntentsServer.cs','''            if(command.Action==S4VehicleAction.Exit)
            {
                context.ExitPose=ReserveS4VehicleExit''','''            if(command.Action==S4VehicleAction.Exit&&reserve)
            {
                context.ExitPose=ReserveS4VehicleExit''')
edit(SERVER+'S4VehicleIntentsServer.cs','''{context.Reservation=ReserveS4VehicleIssue(work,vehicle,command.StationId);''','''{context.Reservation=ReserveS4VehicleIssue(work,vehicle,command.StationId,reserve);''')
edit(SERVER+'S4VehicleIntentsServer.cs','''                RestoreSlots=(args["restoreSlots"] as JArray)?.Select(x=>(string)x).ToList()??new List<string>()};''','''                RestoreSlots=(args["restoreSlots"] as JArray)?.Select(x=>(string)x).ToList()??new List<string>()};
            ValidateS4VehicleCommandFields(args,command);return command;''')
# Remove the original mutation tail from the extracted context builder (the tail above is the real path).
p=SERVER+'S4VehicleIntentsServer.cs'
s=changes[p]
a=s.index('            var result=S4VehicleRules.ApplyIntent',s.index('        S4VehicleContext BuildS4VehicleContext'))
b=s.index('        HashSet<Guid> S4VehicleReservedItems',a)
changes[p]=s[:a]+'''            return context;
        }
'''+s[b:]
edit(p,'''S4VehicleSpaceReservation ReserveS4VehicleIssue(S3Work work,S4Vehicle vehicle,string stationId)''','''S4VehicleSpaceReservation ReserveS4VehicleIssue(S3Work work,S4Vehicle vehicle,string stationId,bool reserve=true)''')
edit(p,'''                var reservation=new GameObject("Резерв выдачи транспорта S4");reservation.transform.SetPositionAndRotation(center,Quaternion.Euler(0,station.Position.Yaw,0));
                var box=reservation.AddComponent<BoxCollider>();box.size=content.IssueHalfExtents*2;work.Reservations.Add(reservation);Physics.SyncTransforms();''','''                if(reserve)
                {
                    var reservation=new GameObject("Резерв выдачи транспорта S4");reservation.transform.SetPositionAndRotation(center,Quaternion.Euler(0,station.Position.Yaw,0));
                    var box=reservation.AddComponent<BoxCollider>();box.size=content.IssueHalfExtents*2;work.Reservations.Add(reservation);Physics.SyncTransforms();
                }''')
edit(RUNTIME+'S4VehicleWorkRules.cs','''                    long price=restore&&work.Payment==S4VehiclePayment.Materials?0:resources.Money;
                    if(restore&&work.Payment!=S4VehiclePayment.Materials)price=checked(resources.Money-settings.Recipes.Single(x=>x.Kind==S4VehiclePartKind.Body).Money+(Model(settings,vehicle.ModelId).PurchasePrice+1L)/2);''','''                    long price=WorkPrice(vehicle,work,resources.Money,settings);''')
edit(SERVER+'S3WorldServer.cs','            public S4VehicleQuote VehicleConfirmation;','            public S4VehicleQuote VehicleConfirmation;\n            public S4VehicleRequestFence VehicleRequestFence;')
edit(SERVER+'S3WorldServer.cs','                    s3Queued++;_ = RunS3Request(session,operation,request);','                    var vehicleFence=CaptureS4VehicleRequestFence(session,request);\n                    s3Queued++;_ = RunS3Request(session,operation,request,vehicleFence);')
edit(SERVER+'S3WorldServer.cs','        async Task RunS3Request(Session actor,Guid operation,JObject request)','        async Task RunS3Request(Session actor,Guid operation,JObject request,S4VehicleRequestFence vehicleFence)')
edit(SERVER+'S3WorldServer.cs','                {RunS4VehiclePrivateView(actor,operation,request);return;}','                {RequireS4VehicleRequestFence(actor,vehicleFence);RunS4VehiclePrivateView(actor,operation,request);return;}')
edit(SERVER+'S3WorldServer.cs','                    SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["type"]="vehicle-cargo",["detail"]=ProjectS4VehicleCargo(actor,S3Id(S3Args(request),"vehicle"))});return;','                    RequireS4VehicleRequestFence(actor,vehicleFence);\n                    SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["type"]="vehicle-cargo",["detail"]=ProjectS4VehicleCargo(actor,S3Id(S3Args(request),"vehicle"))});return;')
edit(SERVER+'S3WorldServer.cs','                S4VehicleQuote vehicleConfirmation=null;','                if(vehicleFence!=null)RequireS4VehicleRequestFence(actor,vehicleFence);\n                S4VehicleQuote vehicleConfirmation=null;')
edit(SERVER+'S3WorldServer.cs','                work.VehicleConfirmation=vehicleConfirmation;','                work.VehicleConfirmation=vehicleConfirmation;work.VehicleRequestFence=vehicleFence;\n                if(vehicleFence!=null)RequireS4VehicleRequestFence(actor,vehicleFence);')
edit(SERVER+'S3WorldServer.cs','            var result=await CommitWorldDurableAsync(request,lifetime.Token);','            if(work.VehicleRequestFence!=null)RequireS4VehicleRequestFence(work.Sessions.Single(s=>s.Character==work.Actor),work.VehicleRequestFence);\n            var result=await CommitWorldDurableAsync(request,lifetime.Token);')
edit(SERVER+'S3WorldServer.cs','                }catch(Exception){\n                    if(operation!=Guid.Empty&&IsS4MenuCommand((string)request?["action"]))','                }catch(Exception e){\n                    if(operation!=Guid.Empty&&IsS4VehicleRequestAction((string)request?["action"]))\n                        SendS3(session,new JObject{["operation"]=operation.ToString("D"),["error"]=e is InvalidOperationException?HumanS4VehicleReason(e.Message):"Недопустимая команда транспорта"});\n                    else if(operation!=Guid.Empty&&IsS4MenuCommand((string)request?["action"]))')
edit(SERVER+'S4VehicleIntentsServer.cs',
    'command,context,s4VehicleSettings,SocietySettings(work.Realm,work.Characters));',
    'command,context,S4VehicleRequestSettings(work),SocietySettings(work.Realm,work.Characters));')
edit(SERVER+'S4VehicleIntentsServer.cs',
    '            var content=s4VehicleContent.Resolve(vehicle.ModelId);content.Validate(s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId));\n            var category=s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId).Category;\n            var station=s4VehicleSettings.Stations.SingleOrDefault(s=>s.Id==stationId)',
    '            var settings=S4VehicleRequestSettings(work);\n            var content=s4VehicleContent.Resolve(vehicle.ModelId);content.Validate(settings.Models.Single(m=>m.Id==vehicle.ModelId));\n            var category=settings.Models.Single(m=>m.Id==vehicle.ModelId).Category;\n            var station=settings.Stations.SingleOrDefault(s=>s.Id==stationId)')
edit(SERVER+'S3WorldServer.cs','            public S4VehicleQuote VehicleConfirmation;','            public S4VehicleQuote VehicleConfirmation;\n            public S4VehicleSettings VehicleRequestSettings;')
rows=[];patch=[]
sha=lambda b:hashlib.sha256(b).hexdigest()
for path,after in sorted(changes.items()):
    before=(BASE/path).read_bytes();out=HERE/'proposed'/path;out.parent.mkdir(parents=True,exist_ok=True);out.write_text(after)
    rows.append({'target':path,'parent':'S4_SOURCE_03','before_sha256':sha(before),'after_sha256':sha(out.read_bytes())})
    patch.extend(difflib.unified_diff(before.decode().splitlines(True),after.splitlines(True),fromfile='a/'+path,tofile='b/'+path))
(HERE/'integration.patch').write_text(''.join(patch))
(HERE/'COMPOSE_BASELINES.json').write_text(json.dumps({'parent':'S4_SOURCE_03','base_root':str(BASE.relative_to(HERE.parent.parent.parent)),'targets':rows},ensure_ascii=False,indent=2)+'\n')
