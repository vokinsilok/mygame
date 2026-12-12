"""Assemble two staged product files; only hashes/diff/source inspection, no app/test execution."""
from pathlib import Path
import difflib
import hashlib
import json
BASE=Path(__file__).resolve().parent
ROOT=BASE.parents[2]
sha=lambda path:hashlib.sha256(path.read_bytes()).hexdigest()
before=json.loads((BASE/'before-sha256.json').read_text())
assert all(sha(ROOT/name)==value for name,value in before.items()),'Active preimage changed; rebase instead of overwrite'
files={};patch=[]
for name,value in before.items():
    old=BASE/'before'/name;new=BASE/'after'/name
    assert sha(old)==value
    files[name]={'before':value,'after':sha(new)}
    patch.extend(difflib.unified_diff(old.read_text().splitlines(True),new.read_text().splitlines(True),fromfile='a/'+name,tofile='b/'+name))
(BASE/'staged.patch').write_text(''.join(patch))
(BASE/'beforeSHA.txt').write_text(''.join(value+'  '+name+'\n' for name,value in before.items()))
name='apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs'
candidate=(BASE/'after'/name).read_text()
start=candidate.index('        async Task StartSurvivalCraft(')
finish=candidate.index('        async Task FinishSurvival(')
method=candidate[start:finish]
assert method.index('LoadWorldOperationAsync(worldId,completion')<method.index('S3RepairTableAvailable')
assert 'if(old!=null){ValidateSurvivalReceipt(old,s,job);throw new InvalidOperationException' in method
assert 'if(!IntentSessionActive(s,player,client,authority))return;' in method
assert 'ReferenceEquals(s.Pending,pending)' in method and 'if(!busyTransferred)s.Busy = false;' in method
assert 'message!="Бинт изготовлен"&&!receipt.Entities.Any' in method
ack=(BASE/'after/apps/unity/DevGame/Assets/DevGame/S1/Server/S3ActionAckServer.cs').read_text()
assert '||action==S2Action.Gather||action==S2Action.CraftBandage;' in ack
dependencies=['apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Rules.cs',
    'packages/com.devgame.world/Runtime/Server/PostgreSqlWorldTransactions.cs']
(BASE/'dependency-sha256.json').write_text(json.dumps({name:sha(ROOT/name) for name in dependencies},indent=2)+'\n')
result={'mode':'staged only, active product not changed','files':files,'patch_sha256':sha(BASE/'staged.patch'),
    'checks':'source ordering / two-file diff / preimage SHA only; no behavioral PASS',
    'native_scenarios_required':['first Gather/Craft terminal ACK','C1 completed replay after NPC sale, HandsFood and outside workbench',
    'C2 pending then own disconnect/reconnect same publicID: reservation-only reject, materials preserved, C2* absent',
    'matching live C retry stays pending; payload/owner mismatch reject; no new timer/XP/item'],
    'unity_server_compiled':False,'runtime_executed':False,'database_accessed':False,'t3_go':False}
(BASE/'manifest.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'patch_sha256':result['patch_sha256'],'files':len(files),'active_preimages_match':True,'runtime_unity_database':'NOT RUN'},indent=2))
