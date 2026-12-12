from pathlib import Path
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';P=D/'probe';P.mkdir(exist_ok=False);s=(R/'work/s5-completion/fists-combat/probe/FistsProbe.csproj').read_text();base='apps/unity/DevGame/Assets/DevGame/S1/Runtime/'
for n in ['ZoneExpedition.cs','S1InventoryWeapons.cs','S2Life.cs']:
 source=str(R/base/n);target=str(D/'proposed'/base/n);assert source in s;s=s.replace(source,target)
s=s.replace(str(R/'work/s5-completion/fists-combat/proposed'/base/'S2CombatRules.cs'),str(R/base/'S2CombatRules.cs'));(P/'MalfunctionProbe.csproj').write_text(s)
