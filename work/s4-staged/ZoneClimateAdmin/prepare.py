from pathlib import Path
import json,hashlib
root=Path('/Users/vokinsilok/DevGame'); pkg=root/'work/s4-staged/ZoneClimateAdmin'; prefix=Path('apps/unity/DevGame/Assets/DevGame/S1')
base={}
def stage(name,parent,location):
 target=prefix/name; src=root/location/target if location.endswith(('source-overlay','source','proposed')) else root/location/name
 dest=pkg/'proposed'/target; dest.parent.mkdir(parents=True,exist_ok=True); dest.write_bytes(src.read_bytes()); base[str(target)]={'parent':parent,'source':str(src.relative_to(root)),'before_sha256':hashlib.sha256(src.read_bytes()).hexdigest()}
for n in ['Runtime/S4LiveConfiguration.cs','Runtime/S3Administration.cs','Runtime/S3Hud.cs','Server/S4LiveConfigurationServer.cs','Server/S3ProjectionServer.cs']:
 stage(n,'LiveProfiles 4160498 sibling / S4_SOURCE_02','work/s4-staged/LiveProfiles/source')
for n in ['Server/S3CommandsServer.cs','Server/S3WorldServer.cs','Server/S3CalendarServer.cs','Server/S4ZoneServerBridge.cs','Server/S4DedicatedZoneAuthority.cs']:
 stage(n,'S4_WORLD_HOST_1 63860b35','work/s4-staged/WorldHost/proposed')
stage('Server/S4WorldHostServer.cs','S4_WORLD_HOST_1 63860b35','work/s4-staged/WorldHost/source')
for n in ['Runtime/S4Climate.cs','Runtime/S4ZoneState.cs','Runtime/S4ZoneEventRules.cs','Runtime/S4ZoneSimulation.cs','Runtime/S4ZoneArtifactRules.cs']:
 stage(n,'S4_SOURCE_03 5f410462','work/s4-staged/composed/source-03/source-overlay')
(pkg/'BASELINES.pending.json').write_text(json.dumps(base,ensure_ascii=False,indent=2)+'\n')
