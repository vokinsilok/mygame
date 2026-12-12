from pathlib import Path
import json,hashlib
pkg=Path(__file__).parent;root=pkg.resolve().parents[2];target='apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs';src=root/'work/s4-staged/WorldHost/proposed'/target
base=json.loads((pkg/'BASELINES.pending.json').read_text());base[target]={'parent':'S4_WORLD_HOST_1 63860b35','source':str(src.relative_to(root)),'before_sha256':hashlib.sha256(src.read_bytes()).hexdigest()}
dest=pkg/'proposed'/target;dest.write_bytes(src.read_bytes());s=dest.read_text();a='            SampleS4TerritoryBoundary();s.State=state;';assert a in s;s=s.replace(a,'            if(S4WorldEnabled&&s3Realm?.Zone!=null)S4ZoneArtifactRules.Bind(state,s3Realm.Zone.LiveSettings);\n'+a);dest.write_text(s);(pkg/'BASELINES.pending.json').write_text(json.dumps(base,ensure_ascii=False,indent=2)+'\n')
p=pkg/'proposed/apps/unity/DevGame/Assets/DevGame/S1';new=pkg/'source/apps/unity/DevGame/Assets/DevGame/S1'
f=p/'Server/S3ProjectionServer.cs';s=f.read_text();# Bind restored/replayed character objects before any UI stats without persisting per-world settings in binary characters.
a='var self=actor.State;';
if a in s:s=s.replace(a,a+'if(S4WorldEnabled&&realm.Zone!=null)S4ZoneArtifactRules.Bind(self,realm.Zone.LiveSettings);')
else:
 # Actual method opens with the realm/self assignment on one line.
 a='ExpeditionState self=actor.State;'
 if a in s:s=s.replace(a,a+'if(S4WorldEnabled&&realm.Zone!=null)S4ZoneArtifactRules.Bind(self,realm.Zone.LiveSettings);')
f.write_text(s)
# Validate interval structural bounds; do not silently repair inconsistent new saves.
f=new/'Runtime/S4ZoneClimateConfiguration.cs';s=f.read_text();a='            if(oldMinimum==newMinimum&&oldMaximum==newMaximum)';assert a in s;s=s.replace(a,'            if(span<oldMinimum||span>oldMaximum||remaining<0||remaining>span)throw new InvalidOperationException("S4_INTERVAL_SNAPSHOT");\n'+a);f.write_text(s)
# Explicitly state defaults/intensity in consumer comments.
f=p/'Runtime/S4ZoneSimulation.cs';s=f.read_text().replace('// Authored event intensity: 1 dose/s; достаточная100%защита даёт ровно0 входа.','// Опубликованная интенсивность профиля; 100% защиты даёт ровно0 входа.');f.write_text(s)
