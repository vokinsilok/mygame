from pathlib import Path
import difflib, hashlib, json, uuid
root=Path('/Users/vokinsilok/DevGame'); packet=root/'work/s4-staged/WorldHost'; overlay=root/'work/s4-staged/composed/source-03/source-overlay'
base='apps/unity/DevGame/Assets/DevGame/S1/'
changes={}
def read(name):
 p=base+name
 return (overlay/p if (overlay/p).exists() else root/p).read_text()
def change(name, old, new):
 p=base+name; s=changes.get(p,read(name))
 if s.count(old)!=1: raise ValueError((name,old[:90],s.count(old)))
 changes[p]=s.replace(old,new)
change('Server/S3WorldServer.cs','            public S4VehicleState Vehicles;','            public S4VehicleState Vehicles;\n            public S4ZoneState Zone;\n            public S4ClimateState Climate;')
change('Server/S3WorldServer.cs','public object[] Documents()=>new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles};','public object[] Documents()=>Zone==null?new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles}:new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles,Zone,Climate};')
change('Server/S3WorldServer.cs','        static readonly string[] S3DocumentNames={"economy","auction","society","storage","progress","administration","spawn","territories","vehicles"};','        static readonly string[] S3BaseDocumentNames={"economy","auction","society","storage","progress","administration","spawn","territories","vehicles"};\n        static readonly string[] S4WorldDocumentNames={"economy","auction","society","storage","progress","administration","spawn","territories","vehicles","zone","climate"};\n        string[] S3DocumentNames=>S4WorldEnabled?S4WorldDocumentNames:S3BaseDocumentNames;')
change('Server/S3CommandsServer.cs','            if(realm.Economy.ServerId!=serverId','            if(S4WorldEnabled){realm.Climate=RestoreS4ClimateDocument(records[10]);realm.Zone=RestoreS4ZoneDocument(records[9],realm.Climate);}\n            if(realm.Economy.ServerId!=serverId')
change('Server/S1Dedicated.cs','                if (field == null) field = await store.EnsureResourceAsync(worldId, FieldKey, lifetime.Token);','                if (field == null) field = await store.EnsureResourceAsync(worldId, FieldKey, lifetime.Token);\n                await RestoreS4WorldHost();')
change('Server/S1Dedicated.cs','            SampleS4TerritoryBoundary();StepS4VehicleRuntime();','            SampleS4TerritoryBoundary();SetS4HostStreamingTargets();StepS4VehicleRuntime();')
change('Server/S1Dedicated.cs','            StepSurvival();','            StepSurvival();\n            StepS4WorldHost();')
change('Server/S1Dedicated.cs','            StepMutant();','            if(!S4WorldEnabled)StepMutant(); // S4 population имеет отдельный следующий cut; legacy actor не выдаётся за неё.')
change('Server/S1Dedicated.cs','                ExpeditionState current = s.State.Copy(); Capture(s, current);','                if(S4WorldEnabled&&(action==ExpeditionAction.RecoverArtifact||action==ExpeditionAction.CompleteQuest||action==ExpeditionAction.ToggleDetector))\n                    throw new InvalidOperationException("Используйте действия Зоны: добытый UID продаётся/сдаётся обычным путём без перезапуска поля");\n                ExpeditionState current = s.State.Copy(); Capture(s, current);')
change('Server/S1Dedicated.cs','            if(!await FlushS4VehiclesForShutdown())return;','            if(!await DrainS4WorldHost())return;\n            if(!await FlushS4VehiclesForShutdown())return;')
change('Server/S2SurvivalServer.cs','                float dt = (float)Math.Min(10, now - s.LastSimulation); s.LastSimulation = now;','                if(S4WorldEnabled)continue; // Единственный физиологический tick принадлежит S4 world/body commit.\n                float dt = (float)Math.Min(10, now - s.LastSimulation); s.LastSimulation = now;')
change('Server/S4DedicatedZoneAuthority.cs','s.Busy||s.Freezing||root.HasQueuedCombat(s)','s.Busy&&!root.s4WorldCaptureOwners.Contains(s)||s.Freezing||root.HasQueuedCombat(s)')
change('Server/S3WorldServer.cs','                    s3Queued++;_ = RunS3Request(session,operation,request);','                    s3Queued++;\n                    if(IsS4ZoneCommand((string)request["action"]))_ = RunS4ZoneRequest(session,operation,request);\n                    else _ = RunS3Request(session,operation,request);')
change('Server/S3EventsServer.cs','                StageS4TerritoryBoundary(work);','                StageS4WorldRaw(work,raw);\n                StageS4TerritoryBoundary(work);')
change('Server/S3EventsServer.cs','                    entities.Add(new EntityWrite(S3Entity(S3DocumentNames[i]),"s3-"+S3DocumentNames[i],s3Versions[S3DocumentNames[i]],1,S3Bytes(after[i])));','                    if(!entities.Any(e=>e.EntityId==S3Entity(S3DocumentNames[i])))entities.Add(new EntityWrite(S3Entity(S3DocumentNames[i]),"s3-"+S3DocumentNames[i],s3Versions[S3DocumentNames[i]],1,S3Bytes(after[i])));')
change('Runtime/S1Game.cs','        public void SetTargets(IReadOnlyList<Transform> targets) { }','        public bool S4WorldProfile=>Array.IndexOf(Environment.GetCommandLineArgs(),"--s4-world")>=0;\n        public void SetTargets(IReadOnlyList<Transform> targets) { if(S4WorldProfile)GetComponent<S4SurfaceStreaming>()?.SetTargets(targets); }')
change('Runtime/S1Game.cs','            if(Mathf.Abs(position.x)+radius<45','            if(S4WorldProfile){var rooms=GetComponent<S3WorldPresentation>();if(rooms!=null&&rooms.TryRoomGeometryReady(position,out bool roomReady))return roomReady&&rooms.IsRoomCollisionReady(position,radius);return GetComponent<S4SurfaceStreaming>()?.IsCollisionReady(position,radius)??false;}\n            if(Mathf.Abs(position.x)+radius<45')
# Ограниченный unsolicited frame остаётся в существующем проверенном server message channel.
change('Runtime/S3Hud.cs','                ReceiveS3OwnerProfile(incoming);','                if(S(incoming,"type")=="zone-state"){if(privateOwner!=null&&S(incoming,"clientContext")==clientProjectionContext)ResponseReceived?.Invoke((JObject)incoming.DeepClone());return;}\n                ReceiveS3OwnerProfile(incoming);')
# Доза меняет настоящий server locomotion через существующий Project, без client authority.
change('Runtime/S1Player.cs','            float injury = state.Vitals.LegMovementMultiplier();','            float injury = state.Vitals.LegMovementMultiplier();\n            if(Game!=null&&Game.S4WorldProfile&&Math.Max(state.Vitals.Radiation,state.Vitals.Psi)>=50)injury*=.85f;')
change('Server/S1Dedicated.cs','            if (s.Detector) state.ConsumeDetectorCharge','            if (s.Detector&&!S4WorldEnabled) state.ConsumeDetectorCharge')
change('Server/S1Dedicated.cs','            if (field == null || !game.Network.IsServer','            if (S4WorldEnabled || field == null || !game.Network.IsServer')
change('Server/S1Dedicated.cs','            // Поза и переключение S2 не являются этим durable Expedition intent.','            if(S4WorldEnabled&&kind==ExpeditionAction.ToggleDetector){Say(s,"Воспользуйтесь действиями Зоны");AckWeapon(s,id,true);return;}\n            // Поза и переключение S2 не являются этим durable Expedition intent.')
change('Server/S2SurvivalServer.cs','            if(s.Player!=null){s.Player.DetectorActive.Value=s.Detector;','            if(S4WorldEnabled)s.Detector=s.Detector&&s3Realm.Zone.Bodies.TryGetValue(state.BodyId,out var zoneBody)&&zoneBody.DetectorActive;\n            if(s.Player!=null){s.Player.DetectorActive.Value=s.Detector;')
change('Runtime/S1Game.cs','                if (Input.GetKeyDown(S2Controls.Current.Detector)) local.Request(ExpeditionAction.ToggleDetector, Vector3.zero);','                if (Input.GetKeyDown(S2Controls.Current.Detector)){if(S4WorldProfile)GetComponent<S4ZoneClient>()?.ToggleDetector();else local.Request(ExpeditionAction.ToggleDetector, Vector3.zero);}')
change('Runtime/S1Game.cs','gameObject.AddComponent<S3Hud>().Game=this;','gameObject.AddComponent<S3Hud>().Game=this;if(S4WorldProfile)gameObject.AddComponent<S4ZoneClient>().Game=this;')
change('Server/S4ZoneServerBridge.cs','var actor=Capture(current,actorId);var z=current.Copy();var b=','var actor=Capture(current,actorId,false);var z=current.Copy();var b=')
change('Runtime/S3WorldPresentation.cs','using System.Collections.Generic;','using System.Collections.Generic;\nusing System.Linq;')
change('Runtime/S3WorldPresentation.cs','            public int Level;','            public int Level;\n            public Guid Id;\n            public Collider[] RequiredColliders=Array.Empty<Collider>();')
change('Runtime/S3WorldPresentation.cs','        public bool IsRoomCollisionReady(Vector3 position,float radius)',"""        Guid s4RoomWorld;
        string s4RoomGeneration;
        public void ConfigureS4RoomScope(Guid worldId,string generation)
        {
            if(worldId==Guid.Empty||string.IsNullOrWhiteSpace(generation))throw new ArgumentException("S4_ROOM_SCOPE");
            if(s4RoomWorld!=Guid.Empty&&(s4RoomWorld!=worldId||s4RoomGeneration!=generation))throw new InvalidOperationException("S4_ROOM_SCOPE_CHANGED");
            s4RoomWorld=worldId;s4RoomGeneration=generation;
            foreach(var view in rooms.Values)BindS4RoomStructure(view);
        }
        void BindS4RoomStructure(RoomView room)
        {
            if(s4RoomWorld==Guid.Empty||room.Root==null)return;
            var marker=room.Root.GetComponent<S4ShelterStructure>()??room.Root.gameObject.AddComponent<S4ShelterStructure>();
            marker.StructureId=room.Id.ToString("N");marker.BindScope(s4RoomWorld,"bunker:"+room.Id.ToString("N"),s4RoomGeneration);
        }
        public bool IsRoomGeometryReady(Vector3 position)=>TryRoomGeometryReady(position,out bool ready)&&ready;
        public bool TryRoomGeometryReady(Vector3 position,out bool ready)
        {
            ready=false;
            if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z))return false;
            foreach(var room in rooms.Values)
            {
                Vector3 local=position-room.Origin;
                if(room.Level<1||Mathf.Abs(local.x)>=9||local.z<=-2||local.z>=8+3*(room.Level-1)||local.y<-.1f||local.y>=3.4f)continue;
                ready=s4RoomWorld!=Guid.Empty&&room.Root!=null&&room.Root.gameObject.activeInHierarchy&&room.RequiredColliders.Length>=2+4*room.Level&&
                    room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy);
                return true;
            }
            return false;
        }
        public bool IsRoomCollisionReady(Vector3 position,float radius)""")
change('Runtime/S3WorldPresentation.cs','                    view.EndWall.localPosition = new Vector3(0, 1.7f, to + .1f);','                    view.EndWall.localPosition = new Vector3(0, 1.7f, to + .1f);\n                    view.RequiredColliders=view.Root.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled&&!c.isTrigger).ToArray();')
change('Runtime/S3WorldPresentation.cs','                }\n            }\n        }\n\n        public void ApplyEquipment','                }\n                BindS4RoomStructure(view);\n            }\n        }\n\n        public void ApplyEquipment')
change('Runtime/S3WorldPresentation.cs','return new RoomView { Root = root, EndWall = end, Origin = origin };','return new RoomView { Id=bunker.Id, Root = root, EndWall = end, Origin = origin };')
change('Server/S3CalendarServer.cs','            s3Presentation.ApplyRooms(realm.Storage.Bunkers);','            if(S4WorldEnabled)s3Presentation.ConfigureS4RoomScope(worldId,s4WorldBoot.ToString("N"));\n            s3Presentation.ApplyRooms(realm.Storage.Bunkers);')
patch=[];targets=[]
for path,after in changes.items():
 before=(overlay/path if (overlay/path).exists() else root/path).read_text()
 out=packet/'proposed'/path;out.parent.mkdir(parents=True,exist_ok=True);out.write_text(after)
 patch+=difflib.unified_diff(before.splitlines(keepends=True),after.splitlines(keepends=True),fromfile='a/'+path,tofile='b/'+path)
 targets.append({'path':path,'baseline_sha256':hashlib.sha256(before.encode()).hexdigest(),'proposed_sha256':hashlib.sha256(after.encode()).hexdigest(),'baseline_source':'S4_SOURCE_03' if (overlay/path).exists() else 'source03_unchanged_active','proposed_file':str(out.relative_to(root))})
(packet/'unifiedintegration.patch').write_text(''.join(patch))
(packet/'COMPOSE_BASELINES.json').write_text(json.dumps({'parent':'S4_SOURCE_03','patch':'unifiedintegration.patch','targets':targets},ensure_ascii=False,indent=2)+'\n')
for p in (packet/'source').rglob('*.cs'):
 rel=p.relative_to(packet/'source').as_posix();meta=p.with_name(p.name+'.meta')
 if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame:world-host:'+rel).hex+'\n')
print('Prepared',len(targets),'addressed proposal targets; active/overlay untouched.')
