"""Source-only: reconstruct pinned parent proposals in RAM, write only this package's diff/pins."""
from pathlib import Path
import difflib
import hashlib
import json
import re

ROOT=Path('/Users/vokinsilok/DevGame')
OUT=ROOT/'work/s4-staged/VehicleAuthority'
PARENT=ROOT/'work/s4-staged/WorldIntegration'
BASE='apps/unity/DevGame/Assets/DevGame/S1/'
sha=lambda value:hashlib.sha256(value.encode('utf-8')).hexdigest()
parent_pins=json.loads((PARENT/'PATCH_BASELINES.json').read_text())['targets']
proposed={}
patch=(PARENT/'integration.patch').read_text().splitlines(keepends=True)
index=0
while index<len(patch):
    if not patch[index].startswith('--- '):index+=1;continue
    relative=patch[index+1][4:].strip()
    if relative.startswith('b/'):relative=relative[2:]
    original=(ROOT/relative).read_text()
    if sha(original)!=parent_pins[relative]['sha256']:raise RuntimeError('Parent original pin changed: '+relative)
    lines=original.splitlines(keepends=True);result=[];cursor=0;index+=2
    while index<len(patch) and not patch[index].startswith('--- '):
        if not patch[index].startswith('@@ '):index+=1;continue
        match=re.match(r'@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@',patch[index])
        start=int(match.group(1))-1;result.extend(lines[cursor:start]);cursor=start;index+=1
        while index<len(patch) and patch[index][:1] in (' ','+','-') and not patch[index].startswith('--- '):
            line=patch[index];kind=line[0];value=line[1:]
            if kind in (' ','-'):
                if cursor>=len(lines) or lines[cursor]!=value:raise RuntimeError('Parent patch context changed: '+relative)
                cursor+=1
            if kind in (' ','+'):result.append(value)
            index+=1
    result.extend(lines[cursor:]);value=''.join(result)
    if sha(value)!=parent_pins[relative]['proposed_sha256']:raise RuntimeError('Parent proposed pin mismatch: '+relative)
    proposed[relative]=value

changes={}
def replace(relative,before,after):
    path=BASE+relative
    if path not in changes:
        value=proposed.get(path,(ROOT/path).read_text());changes[path]=[value,value]
    value=changes[path][1]
    if value.count(before)!=1:raise RuntimeError('Nonunique source anchor: '+relative+': '+before[:80])
    changes[path][1]=value.replace(before,after,1)

replace('Runtime/S1Game.cs','            Network.AddNetworkPrefab(playerPrefab);',
'''            Network.AddNetworkPrefab(playerPrefab);
            var vehicleContent=GetComponent<S4VehicleContent>()??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED");
            vehicleContent.RegisterPrefabs(Network,S4VehicleSettings.Initial(Guid.Empty));''')
replace('Server/S1Dedicated.cs','            response.Approved = false; response.CreatePlayerObject = false; response.Reason = "S1_ADMISSION_REJECTED";',
'''            response.Approved = false; response.CreatePlayerObject = false; response.Reason = "S1_ADMISSION_REJECTED";
            if(s4VehicleBooting||!s4VehiclesActivated)return;''')
replace('Server/S1Dedicated.cs','                InstallS3Messages();','                ActivateS4Vehicles();\n                InstallS3Messages();')
replace('Server/S1Dedicated.cs','''            if (game == null || !game.Network.IsServer || stopping) return;
            SampleS4TerritoryBoundary();''','''            if (game == null || !game.Network.IsServer || stopping) return;
            SampleS4TerritoryBoundary();StepS4VehicleRuntime();''')
replace('Server/S1Dedicated.cs','            if(s.Player!=null&&s.State!=null){s.Detached=true;s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+120;}',
'            MarkS4VehicleClosing(s);\n            if(s.Player!=null&&s.State!=null){s.Detached=true;s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+120;}')
replace('Server/S1Dedicated.cs','''        async Task Shutdown()
        {
            stopping = true;SampleS4TerritoryBoundary();s4SamplingStopped=true;''','''        async Task Shutdown()
        {
            PrepareS4VehicleShutdown();
            stopping = true;SampleS4TerritoryBoundary();s4SamplingStopped=true;
            if(!await FlushS4VehiclesForShutdown())return;''')

replace('Server/S3WorldServer.cs','            public string Message="Сохранено";','            public S4VehicleCommitPlan S4Vehicles;\n            public string Message="Сохранено";')
replace('Server/S3WorldServer.cs','            await RestoreS4Territories();','''            await RestoreS4Territories();
            await RestoreS4Vehicles(game.GetComponent<S4VehicleContent>()??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED"),
                game.GetComponent<S4SurfaceStreaming>()??throw new InvalidOperationException("S4_VEHICLE_STREAMING_REQUIRED"));''')
replace('Server/S3WorldServer.cs','                if(action=="view"){BindS3ClientProjection(actor,request);SendS3(actor,ProjectS3(actor,operation));return;}',
'''                if(action=="vehicle-cargo-view"){
                    if(!CurrentS3Admission(actor))return;
                    SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["type"]="vehicle-cargo",["detail"]=ProjectS4VehicleCargo(actor,S3Id(S3Args(request),"vehicle"))});return;
                }
                if(action=="view"){BindS3ClientProjection(actor,request);SendS3(actor,ProjectS3(actor,operation));return;}''')
replace('Server/S3WorldServer.cs','                work=await LockS3Work(actor.Character,operation,resolved,affected);','                PrepareS4VehicleRequest(resolved);\n                work=await LockS3Work(actor.Character,operation,resolved,affected);')
replace('Server/S3WorldServer.cs','            var work=new S3Work{Actor=actor,Operation=operation,Request=request,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy()};',
'            CaptureS4VehiclesBeforeWork(ids);\n            var work=new S3Work{Actor=actor,Operation=operation,Request=request,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy()};')
replace('Server/S3WorldServer.cs','foreach(var id in work.OfflineLocks)stockActorLocks.Remove(id);}',
'foreach(var id in work.OfflineLocks)stockActorLocks.Remove(id);AbortS4VehicleWork(work);ProjectS4VehicleSeatsAfterUnlock(work);}')
replace('Server/S3WorldServer.cs','            S4TerritoryRules.Validate(work.Realm.Territories,work.Realm.Society);',
'            ValidateS4VehicleCommit(work);\n            S4TerritoryRules.Validate(work.Realm.Territories,work.Realm.Society);')
replace('Server/S3WorldServer.cs','            foreach(var saved in result.Characters){var live=work.Sessions.FirstOrDefault(s=>s.Character==saved.Id);if(live==null)continue;',
'            CompleteS4VehicleCommit(work);\n            foreach(var saved in result.Characters){var live=work.Sessions.FirstOrDefault(s=>s.Character==saved.Id);if(live==null)continue;')
replace('Server/S3WorldServer.cs','''        }
        void SendS3(Session session,JObject message)''','''            await RefreshS4VehicleCorpsesAfterAck(work);
        }
        void SendS3(Session session,JObject message)''')

replace('Server/S3CommandsServer.cs','            yield return actor;var args=S3Args(request);string action=(string)request["action"];',
'            yield return actor;foreach(var id in S4VehicleAffectedCharacters(actor,request))yield return id;var args=S3Args(request);string action=(string)request["action"];')
replace('Server/S3CommandsServer.cs','            if(ApplyS4TerritoryIntent(work,action,args)){foreach(var value in work.Characters.Values)value.Validate();return false;}',
'            if(ApplyS4TerritoryIntent(work,action,args)){foreach(var value in work.Characters.Values)value.Validate();return false;}\n            if(ApplyS4VehicleIntent(work,action,args))return false;')

replace('Server/S3EventsServer.cs','''            await s3Lane.WaitAsync(lifetime.Token);
            try{''','''            await s3Lane.WaitAsync(lifetime.Token);
            S3Work work=null;
            try{''')
replace('Server/S3EventsServer.cs','                var work=new S3Work{Actor=raw.ActorCharacterId,Operation=raw.OperationId,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy(),Characters=poststates.ToDictionary(p=>p.Key,p=>p.Value.Copy())};',
'                work=new S3Work{Actor=raw.ActorCharacterId,Operation=raw.OperationId,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy(),Characters=poststates.ToDictionary(p=>p.Key,p=>p.Value.Copy())};')
replace('Server/S3EventsServer.cs','                await PrepareS3History(work,raw.Entities.Count);','                raw=PrepareS4VehicleEventCommit(work,raw);\n                await PrepareS3History(work,raw.Entities.Count);')
replace('Server/S3EventsServer.cs','                CompleteS4TerritoryCommit(work);','                CompleteS4VehicleCommit(work);\n                CompleteS4TerritoryCommit(work);')
replace('Server/S3EventsServer.cs','            }finally{s3Lane.Release();}','            }finally{AbortS4VehicleWork(work);s3Lane.Release();}')
replace('Server/S3EventsServer.cs','''            s3Realm=realm;for(int i=0;i<S3DocumentNames.Length;i++)s3Versions[S3DocumentNames[i]]=records[i]?.Version??0;
            return result;''','''            s3Realm=realm;for(int i=0;i<S3DocumentNames.Length;i++)s3Versions[S3DocumentNames[i]]=records[i]?.Version??0;
            CompleteS4VehicleReload(result.Characters);return result;''')

targets=[];diff=[]
for path,(before,after) in sorted(changes.items()):
    targets.append({'path':path,'baseline_sha256':sha(before),'proposed_sha256':sha(after)})
    diff.extend(difflib.unified_diff(before.splitlines(keepends=True),after.splitlines(keepends=True),fromfile='a/'+path,tofile='b/'+path))
(OUT/'integration.patch').write_text(''.join(diff))
(OUT/'COMPOSE_BASELINES.json').write_text(json.dumps({'parent':'WorldIntegration','applied':False,'targets':targets},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'source_only':True,'active_applied':False,'patch_targets':len(targets),'patch_sha256':sha(''.join(diff))},ensure_ascii=False))
