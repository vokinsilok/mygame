"""Только читает active baselines; пишет reviewable patch и pins внутри своего пакета."""
from pathlib import Path
import difflib
import hashlib
import json

ROOT = Path('/Users/vokinsilok/DevGame')
OUT = ROOT / 'work/s4-staged/WorldIntegration'
BASE = 'apps/unity/DevGame/Assets/DevGame/S1/'
changes = {}

def replace(relative, before, after):
    path = BASE + relative
    if path not in changes:
        original = (ROOT / path).read_bytes().decode('utf-8')
        changes[path] = [original, original]
    current = changes[path][1]
    if current.count(before) != 1:
        raise RuntimeError(f'Baseline anchor is not unique: {relative}: {before[:110]!r}')
    changes[path][1] = current.replace(before, after, 1)

replace('Server/S3WorldServer.cs', '            public S3SpawnState Spawn;',
        '            public S3SpawnState Spawn;\n            public S4TerritoryState Territories;\n            public S4VehicleState Vehicles;')
replace('Server/S3WorldServer.cs', 'new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn}',
        'new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles}')
replace('Server/S3WorldServer.cs', '{"economy","auction","society","storage","progress","administration","spawn"}',
        '{"economy","auction","society","storage","progress","administration","spawn","territories","vehicles"}')
replace('Server/S3WorldServer.cs', '            public string Message="Сохранено";',
        '            public S4TerritoryContext S4Context;\n            public long S4AdvancedThrough=-1;\n            public List<S4TerritoryNotice> S4Notices=new List<S4TerritoryNotice>();\n            public string Message="Сохранено";')
replace('Server/S3WorldServer.cs', '            await RestoreS3Deadlines();',
        '            await RestoreS3Deadlines();\n            await RestoreS4Territories();')
replace('Server/S3WorldServer.cs', '                if(action=="view"){BindS3ClientProjection(actor,request);SendS3(actor,ProjectS3(actor,operation));return;}',
        '                if(action=="view"){BindS3ClientProjection(actor,request);SendS3(actor,ProjectS3(actor,operation));return;}\n                if(action=="territory-view"){BindS4TerritoryView(actor,S3Args(request));SendS3(actor,ProjectS3(actor,operation));return;}')
replace('Server/S3WorldServer.cs', '            ApplyS3CompletionSpawnRights(work);',
        '            S4TerritoryRules.Validate(work.Realm.Territories,work.Realm.Society);\n            ApplyS3CompletionSpawnRights(work);')
replace('Server/S3WorldServer.cs', '            SyncS3CommunicationMemberships();',
        '            SyncS3CommunicationMemberships();\n            CompleteS4TerritoryCommit(work);')

replace('Server/S3CommandsServer.cs', 'Spawn=S3Decode<S3SpawnState>(records[6])??S3SpawnRules.CreateState(worldId)};',
        'Spawn=S3Decode<S3SpawnState>(records[6])??S3SpawnRules.CreateState(worldId),\n                Territories=S3Decode<S4TerritoryState>(records[7])??S4TerritoryRules.CreateState(worldId),Vehicles=S3Decode<S4VehicleState>(records[8])??S4VehicleRules.Create(worldId,s4TerritoryRun)};')
replace('Server/S3CommandsServer.cs', 'realm.Spawn.ServerId!=worldId)throw new InvalidOperationException("S3_WORLD_NAMESPACE")',
        'realm.Spawn.ServerId!=worldId||realm.Territories.ServerId!=worldId||realm.Vehicles.ServerId!=worldId)throw new InvalidOperationException("S3_WORLD_NAMESPACE")')
replace('Server/S3CommandsServer.cs', 'ValidateS3LiveConfiguration(realm);return realm;',
        'ValidateS3LiveConfiguration(realm);S4TerritoryRules.Validate(realm.Territories,realm.Society);return realm;')
replace('Server/S3CommandsServer.cs', '            return new S3TradeAccess{Allowed=allowed,AccessRevision=',
        '            return ApplyS4TerritoryTradeAccess(work,trader,new S3TradeAccess{Allowed=allowed,AccessRevision=')
replace('Server/S3CommandsServer.cs', 'TreasuryBalance=(int)Math.Min(int.MaxValue,group?.TreasuryBalance??0)};',
        'TreasuryBalance=(int)Math.Min(int.MaxValue,group?.TreasuryBalance??0)});')
replace('Server/S3CommandsServer.cs', '            if(action=="admin-reveal"){await ApplyS3AnonymousReveal(work,args);return false;}',
        '            StageS4TerritoryBoundary(work);\n            if(action=="admin-reveal"){await ApplyS3AnonymousReveal(work,args);return false;}')
replace('Server/S3CommandsServer.cs', '            var progressAccess=ProgressAccess(realm,work.Actor,work.Characters);var society=SocietySettings(realm,work.Characters);',
        '            if(ApplyS4TerritoryIntent(work,action,args)){foreach(var value in work.Characters.Values)value.Validate();return false;}\n            var progressAccess=ProgressAccess(realm,work.Actor,work.Characters);var society=SocietySettings(realm,work.Characters);')

replace('Server/S3CalendarServer.cs', 'await CheckpointS3PlayedTime();',
        'await CheckpointS3PlayedTime();await CheckpointS4Territories();KickS4AwardDelivery();')

replace('Server/S3EventsServer.cs', '                edit?.Invoke(work.Realm);',
        '                StageS4TerritoryBoundary(work);\n                edit?.Invoke(work.Realm);')
replace('Server/S3EventsServer.cs', '                    await VerifyS3EventUnclaimedAsync(e.Id);AddS3EventReceipt(work,e);',
        '                    await VerifyS3EventUnclaimedAsync(e.Id);AddS3EventReceipt(work,e);\n                    StageS4TerritoryEvents(work,new[]{e});')
replace('Server/S3EventsServer.cs', '                return new S3EventCommitResult{Replayed=committed.Replayed,CommitAttempted=true,Characters=work.Characters,Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version)};',
        '                CompleteS4TerritoryCommit(work);\n                return new S3EventCommitResult{Replayed=committed.Replayed,CommitAttempted=true,Characters=work.Characters,Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version)};')
replace('Server/S3EventsServer.cs', 'e.TargetCharacter=next.CharacterId;var group=',
        'e.HealedMilliHp=(long)Math.Round(Math.Max(0,next.Vitals.Parts.Sum()-old.Vitals.Parts.Sum())*1000d,MidpointRounding.AwayFromZero);e.TargetCharacter=next.CharacterId;var group=')

replace('Server/S3ProjectionServer.cs', '                reply["dataEditors"]=ProjectS3DataEditors(actor);',
        '                reply["territory"]=ProjectS4Territories(actor);\n                reply["dataEditors"]=ProjectS3DataEditors(actor);')
replace('Server/S3ProjectionServer.cs', 't.Id==S3MainTrader||t.Id==S3BackupTrader||S3TraderVisible(',
        't.Id==S3MainTrader||t.Id==S3BackupTrader||S4TerritoryTraderVisible(realm,t,actor.Character)||S3TraderVisible(')

replace('Server/S3SpawnServer.cs', 'settings=ApplyS3SpawnConfiguration(realm,settings);settings.Validate();return settings;',
        'settings=ApplyS3SpawnConfiguration(realm,settings);AddS4TerritorySpawnDefinitions(realm,settings);settings.Validate();return settings;')
replace('Server/S3SpawnServer.cs', '            return access;',
        '            AddS4TerritorySpawnAccess(realm,actor,access);return access;')

replace('Server/S1Dedicated.cs', '            public double S3PlayedAnchor;',
        '            public double S3PlayedAnchor;\n            public int S4HistoryOffset,S4ScheduleOffset,S4RewardsOffset;')
replace('Server/S1Dedicated.cs', '            if (game == null || !game.Network.IsServer || stopping) return;',
        '            if (game == null || !game.Network.IsServer || stopping) return;\n            SampleS4TerritoryBoundary();')
replace('Server/S1Dedicated.cs', 'if(s.Closing)return;var closingJob=s.SurvivalJob;s.Closing=true;',
        'if(s.Closing)return;SampleS4TerritoryBoundary();var closingJob=s.SurvivalJob;s.Closing=true;SampleS4TerritoryBoundary();')
replace('Server/S1Dedicated.cs', '        async Task Shutdown()\n        {\n            stopping = true;',
        '        async Task Shutdown()\n        {\n            stopping = true;SampleS4TerritoryBoundary();s4SamplingStopped=true;')
replace('Server/S1Dedicated.cs', '            double drainUntil=Time.realtimeSinceStartupAsDouble+15;',
        '            try{await DrainS4TerritoriesForShutdown();}catch(Exception e){Debug.LogError("S4_STOP_TERRITORIES_UNSAVED "+e.GetType().Name);return;}\n            double drainUntil=Time.realtimeSinceStartupAsDouble+15;')

replace('Server/S2SurvivalServer.cs', '            s.State=state;s.Version=version;s.SimulationDirty=false;',
        '            SampleS4TerritoryBoundary();s.State=state;SampleS4TerritoryBoundary();s.Version=version;s.SimulationDirty=false;')
replace('Runtime/S3Society.cs', '        public Guid Id, LeaderId, InitialRankId;',
        '        public Guid Id, LeaderId, InitialRankId;\n        public Guid MainTraderId; // S4: только серверное назначение администрацией; Guid.Empty — услуги нет.')
replace('Runtime/S3Progress.cs', '        public long TradeTurnover, DamageMilliHp;',
        '        public long TradeTurnover, DamageMilliHp;\n        public long HealedMilliHp; // Фактический delta Parts HP подтверждённого heal/rescue, не Quantity/анимация.')

patch=[]
pins={}
for path,(before,after) in sorted(changes.items()):
    if before==after:
        continue
    pins[path]={'sha256':hashlib.sha256(before.encode()).hexdigest(),'proposed_sha256':hashlib.sha256(after.encode()).hexdigest()}
    patch.extend(difflib.unified_diff(before.splitlines(keepends=True),after.splitlines(keepends=True),fromfile='a/'+path,tofile='b/'+path,n=3))
(OUT/'integration.patch').write_text(''.join(patch))
(OUT/'PATCH_BASELINES.json').write_text(json.dumps({'format':'devgame-s4-world-integration-baselines-v1','applied':False,'targets':pins},ensure_ascii=False,indent=2)+'\n')
handoff=OUT/'HANDOFF.md'
if handoff.exists():
    start='<!-- BASELINES:BEGIN -->'
    end='<!-- BASELINES:END -->'
    body=handoff.read_text()
    table='| Patch target | Baseline SHA256 |\n|---|---|\n'+''.join('| `'+path[len(BASE):]+'` | `'+pin['sha256']+'` |\n' for path,pin in pins.items())
    if start in body and end in body:
        body=body.split(start,1)[0]+start+'\n'+table+end+body.split(end,1)[1]
    else:
        body+='\n'+start+'\n'+table+end+'\n'
    handoff.write_text(body)
print(json.dumps({'patch_targets':len(pins),'patch_bytes':(OUT/'integration.patch').stat().st_size,'patch_sha256':hashlib.sha256((OUT/'integration.patch').read_bytes()).hexdigest()},ensure_ascii=False))
