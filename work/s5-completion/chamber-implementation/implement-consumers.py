from pathlib import Path
import hashlib,json
D=Path(__file__).parent;R=Path('/Users/vokinsilok/DevGame');base='apps/unity/DevGame/Assets/DevGame/';M=D/'manifest.json';m=json.loads(M.read_text())
for n in ['S1/Runtime/S1Game.cs','S1/Server/S3InventoryProjectionServer.cs']:
 p=R/base/n
 for sub in ['before','proposed']:
  q=D/sub/base/n;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(p.read_bytes())
 m['files'].append({'path':base+n,'beforeSha256':hashlib.sha256(p.read_bytes()).hexdigest()})
def edit(n,fn):
 p=D/'proposed'/base/n;s=p.read_text();p.write_text(fn(s))
def rep(s,a,b):
 assert s.count(a)==1,(a[:120],s.count(a));return s.replace(a,b)
def weapon(s):
 s=rep(s,'HeldFirearm.Template==S1ItemTemplate.Rifle?LoadedAmmo:M700MagazineAmmo(HeldFirearm.Id).Quantity','FirearmMagazineAmmo(HeldFirearm.Id)?.Quantity??0')
 return s
edit('S1/Runtime/S1InventoryWeapons.cs',weapon)
def spawn(s):
 a='            return result;\n        }\n        public static string InventoryFingerprint';assert s.count(a)==1
 return s.replace(a,'            return ExpeditionState.CanonicalChamberItems(result);\n        }\n        public static string InventoryFingerprint')
edit('S1/Runtime/S3Spawn.cs',spawn)
def server(s):
 s=rep(s,'(s.State.HeldFirearm?.Template!=S1ItemTemplate.M700||s.State.HeldFirearm.H<=0)','(s.State.HeldFirearm==null||!S3WeaponCatalog.IsFirearm(s.State.HeldFirearm.Template)||s.State.HeldFirearm.H<=0||kind==ExpeditionAction.LoadFixedRound&&s.State.HeldFirearm.Template!=S1ItemTemplate.M700)')
 s=rep(s,'Say(s,"Возьмите исправную M700 в руки");','Say(s,"Возьмите совместимое исправное оружие в руки");')
 s=rep(s,'"Затвор M700: 1,9 с…"','"Затвор: 1,9 с…"')
 # Bind the original firearm for magazine swaps too: another held K1 cannot take over a timed reload.
 a='Weapon=S3WeaponRules.IsM700Action(kind)?s.State.HeldFirearmId:Guid.Empty,WeaponStamp=S3WeaponRules.IsM700Action(kind)?s.State.S3ExportTree(s.State.HeldFirearmId).Stamp():null'
 b='Weapon=(S3WeaponRules.IsM700Action(kind)||kind==ExpeditionAction.ReloadMagazine)?s.State.HeldFirearmId:Guid.Empty,WeaponStamp=(S3WeaponRules.IsM700Action(kind)||kind==ExpeditionAction.ReloadMagazine)?s.State.S3ExportTree(s.State.HeldFirearmId).Stamp():null'
 s=rep(s,a,b)
 return s
edit('S1/Server/S1Dedicated.cs',server)
def game(s):
 s=rep(s,'Input.GetKeyDown(S2Controls.Current.OperateBolt)&&local.WeaponTemplate.Value==(int)S1ItemTemplate.M700','Input.GetKeyDown(S2Controls.Current.OperateBolt)&&S3WeaponCatalog.IsFirearm((S1ItemTemplate)local.WeaponTemplate.Value)')
 return s
edit('S1/Runtime/S1Game.cs',game)
def ui(s):
 s=rep(s,'(m700 ? " · " + (actor.WeaponChamber.Value','(rifle ? " · " + (actor.WeaponChamber.Value')
 s=rep(s,'(m700 && actor.WeaponChamber.Value == (byte)S3ChamberState.Live ? 1 : 0)','(actor.WeaponChamber.Value == (byte)S3ChamberState.Live ? 1 : 0)')
 a='            if (type == S1ItemTemplate.M700) text +=';assert s.count(a)==1
 s=s.replace(a,'            if (type == S1ItemTemplate.Rifle) text += "Съёмный магазин: 30 патронов 5,45. Патронник: " + (item.ChamberState == (byte)S3ChamberState.Live ? "1 патрон" : "пуст") + ". Затвор: " + S2Controls.Current.OperateBolt + "; смена магазина: " + S2Controls.Current.Reload + ".";\n'+a)
 return s
edit('S3/Presentation/S3GameplayPresentationAdapter.cs',ui)
def projection(s):
 s=rep(s,'if(item.Template==S1ItemTemplate.M700)foreach(var action in new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.LoadFixedRound,ExpeditionAction.Fire})','if(S3WeaponCatalog.IsFirearm(item.Template))foreach(var action in (item.Template==S1ItemTemplate.M700?new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.LoadFixedRound,ExpeditionAction.Fire}:new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt}))')
 s=rep(s,'Возьмите M700 в руки','Возьмите оружие в руки')
 return s
edit('S1/Server/S3InventoryProjectionServer.cs',projection)
for r in m['files']:
 p=D/'proposed'/r['path'];r['proposedSha256']=hashlib.sha256(p.read_bytes()).hexdigest();r['changed']=r['beforeSha256']!=r['proposedSha256']
m['status']='ISOLATED_CORE_AND_CONSUMER_PROPOSAL_NOT_COMPILED_NOT_ROLLED_OUT'
m['rolloutRequired']={'characterFormat':7,'corpseFormat':5,'protocol':206,'oldServerRollbackForbidden':True,'activeDataWrites':False}
m['remaining']=['Compile and meaningful legacy/full64/atomic receive/replay tests','Review all payload and inventory consumers','Coherent profile206 rollout before new format writes','Actual native gameplay; broader WPN005 ammo types/jams and WPN001/004 remain open']
M.write_text(json.dumps(m,indent=2)+'\n')
print('Staged',sum(r['changed'] for r in m['files']),'changed files; active80 remains frozen')
