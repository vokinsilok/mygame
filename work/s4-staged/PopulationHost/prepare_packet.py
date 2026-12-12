from pathlib import Path
import json,hashlib,difflib,uuid
R=Path('/Users/vokinsilok/DevGame');O=R/'work/s4-staged/PopulationHost';S='apps/unity/DevGame/Assets/DevGame/S1/Server/'
W=R/'work/s4-staged/WorldHost';I=R/'work/s4-staged/PopulationInstall';P=R/'work/s4-staged/composed/source-03/source-overlay'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(W/'MANIFEST.json')=='63860b35d9843ace7e0bb327d4f16889fbf9c8bb6157cef117a81a15c9ac0968'
def base(path):
 for p in [O/'baselines'/path,W/'proposed'/path,W/'source'/path,P/path,I/'source'/path,R/path]:
  if p.exists():return p
 raise RuntimeError(path)
existing={x['path']:x for x in json.loads((O/'COMPOSE_BASELINES.json').read_text())['targets']} if (O/'COMPOSE_BASELINES.json').exists() else {}
changes=[]
def replace(text,a,b):
 if text.count(a)!=1:raise RuntimeError('anchor '+a[:100]+' count='+str(text.count(a)))
 return text.replace(a,b,1)
def save(path,text,parent='S4_WORLD_HOST_1'):
 source=base(path);old=source.read_text();target=O/'proposed'/path;target.parent.mkdir(parents=True,exist_ok=True);target.write_text(text)
 changes.append(dict(path=path,parent=parent,baseline_source=str(source.relative_to(R)),historical_source=existing.get(path,{}).get('historical_source',existing.get(path,{}).get('baseline_source',str(source.relative_to(R)))),before_sha256=sha(source),after_sha256=sha(target),proposed_file=str(target.relative_to(R)),meta_sha256=sha(base(path+'.meta'))))
 return ''.join(difflib.unified_diff(old.splitlines(True),text.splitlines(True),fromfile='a/'+path,tofile='b/'+path,n=4))
patch=[]
p=S+'S1Dedicated.cs';t=base(p).read_text()
t=replace(t,'code.StartsWith("S3_",StringComparison.Ordinal)?code','code.StartsWith("S3_",StringComparison.Ordinal)||code.StartsWith("S4_",StringComparison.Ordinal)?code')
t=replace(t,'public Guid Operation, Shooter;','public Guid Operation, Shooter, ShooterBody;')
t=replace(t,'S3WeaponProfile profile)\n        {\n            // Профиль неизменяем:', 'S3WeaponProfile profile,Guid shooterBody)\n        {\n            // Профиль неизменяем:')
t=replace(t,'Shooter=shooter,Operation=operation,ShooterProtectedAtAttack=', 'Shooter=shooter,ShooterBody=shooterBody,Operation=operation,ShooterProtectedAtAttack=')
t=replace(t,'Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile);','Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile,current.BodyId);')
t=replace(t,'await RestoreCombatWorld();','if(!S4WorldEnabled)await RestoreCombatWorld();')
t=replace(t,'await RestoreS4WorldHost();','PrepareS4PopulationContent();\n                await RestoreS4WorldHost();\n                await RestoreS4PopulationHost();')
t=replace(t,'ActivateS4Vehicles();','ActivateS4Vehicles();\n                ActivateS4PopulationHost();')
t=replace(t,'StepS4WorldHost();','StepS4WorldHost();\n            StepS4PopulationHost();')
t=replace(t,'// S4 population имеет отдельный следующий cut; legacy actor не выдаётся за неё.','// S4 использует PopulationHost; legacy actor не симулируется.')
t=replace(t,'if (mutantHealth > 0 && bodyDistance','if (!S4WorldEnabled && mutantHealth > 0 && bodyDistance')
t=replace(t,'if(HandlePlayerImpact(round,hit,direction,energy))','if(HandleS4PopulationImpact(round,hit,energy)||HandlePlayerImpact(round,hit,direction,energy))')
t=replace(t,'if(!await DrainS4WorldHost())return;','if(!await DrainS4WorldHost())return;\n            if(!await FlushS4PopulationForShutdown())return;')
patch.append(save(p,t))
p=S+'S2CombatServer.cs';t=base(p).read_text()
t=replace(t,'public Guid Operation,SourceOperation,Shooter,VictimBody,Knife,ActorBody;','public Guid Operation,SourceOperation,Shooter,VictimBody,Knife,ActorBody,PopulationAgent;')
t=replace(t,'w.Write(h.Mutant);w.Flush();','w.Write(h.Mutant);if(h.PopulationAgent!=Guid.Empty){w.Write("S4_POPULATION_TARGET_1");w.Write(h.PopulationAgent.ToByteArray());}w.Flush();')
t=replace(t,'Vector3 mutantPoint=mutantPosition+Vector3.up*.65f,','if(S4WorldEnabled&&TryS4PopulationKnife(actor,operation,origin,forward,nearest))return;\n            Vector3 mutantPoint=mutantPosition+Vector3.up*.65f,')
t=replace(t,'bool mutant=mutantHealth>0&&','bool mutant=!S4WorldEnabled&&mutantHealth>0&&')
t=replace(t,'var old=await store.LoadOperationAsync(worldId,hit.Operation,lifetime.Token);','if(hit.PopulationAgent!=Guid.Empty){completed=await ApplyS4PopulationHit(hit);return;}\n                var old=await store.LoadOperationAsync(worldId,hit.Operation,lifetime.Token);')
patch.append(save(p,t))
p=S+'S3WorldServer.cs';t=base(p).read_text()
t=replace(t,'if(s3Queued>=64){SendS3(session,S4MenuQueueReply(session,operation,request,"Мир занят. Повторите действие"));return;}','if(s3Queued>=64){SendS3(session,IsS4PopulationCommand((string)request["action"])?S4PopulationQueueReply(operation,"Мир занят. Повторите действие"):S4MenuQueueReply(session,operation,request,"Мир занят. Повторите действие"));return;}')
t=replace(t,'if(IsS4ZoneCommand((string)request["action"]))','if(IsS4PopulationCommand((string)request["action"]))_ = RunS4PopulationRequest(session,operation,request);\n                    else if(IsS4ZoneCommand((string)request["action"]))')
patch.append(save(p,t))
p=S+'S3EventsServer.cs';t=base(p).read_text()
t=replace(t,'public Dictionary<Guid,long> Versions=new Dictionary<Guid,long>();','public Dictionary<Guid,long> Versions=new Dictionary<Guid,long>();\n            public Dictionary<Guid,long> EntityVersions=new Dictionary<Guid,long>();')
t=replace(t,'Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version)};','Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version),EntityVersions=committed.Entities.ToDictionary(x=>x.Id,x=>x.Version)};')
patch.append(save(p,t))
p='packages/com.devgame.world/Runtime/Population/PopulationState.cs';t=base(p).read_text()
t=replace(t,'public interface IPopulationWorld','public interface IPopulationMaterialization { bool IsPublished(Guid agent); }\n    public interface IPopulationWorld')
t=replace(t,'public bool ConnectedAuthority, Conscious, HoldingSuitableTool, HoldingAction;','public bool ConnectedAuthority, Conscious, HoldingSuitableTool, HoldingAction;\n        public float ActionRate=1; // Только server-owned hazard impairment, один раз при прогрессе.')
patch.append(save(p,t,'S4_POPULATION_INSTALL_1'))
p='packages/com.devgame.world/Runtime/Population/PopulationSimulation.cs';t=base(p).read_text()
t=replace(t,'projected=n.Agents.Where(a=>a.Materialized).ToList();','projected=n.Agents.Where(a=>a.Materialized&&(!(world is IPopulationMaterialization publishing)||publishing.IsPublished(a.Id))).ToList();')
t=replace(t,'if(a.Materialized)StepNear(n,a,seconds,world);','if(a.Materialized&&(!(world is IPopulationMaterialization publication)||publication.IsPublished(a.Id)))StepNear(n,a,seconds,world);')
t=replace(t,'job.Progress+dt);','job.Progress+dt*actor.ActionRate);')
t=replace(t,'=> actor.Character!=Guid.Empty','=> actor!=null&&Finite(actor.ActionRate)&&actor.ActionRate>0&&actor.ActionRate<=1&&actor.Character!=Guid.Empty')
patch.append(save(p,t,'S4_POPULATION_INSTALL_1'))
p='apps/unity/DevGame/Assets/DevGame/S1/Runtime/ZoneS2PopulationBridge.cs';t=base(p).read_text()
t=replace(t,'if(profile.Psi>0) {\n                n.Vitals.Psi=Math.Min(100,n.Vitals.Psi+profile.Psi);n.Vitals.Shock=Math.Min(100,n.Vitals.Shock+profile.Psi*.25f);n.Vitals.Evaluate();n.Validate();\n            }','''float appliedPsi=profile.Psi;
            if(profile.Psi>0) {
                float seconds=Math.Max(.001f,profile.CommitSeconds),shield=0;
                foreach(var item in n.Items.Where(i=>i.Template==S4ZoneItems.PsiProtection&&i.Slot==S1ItemSlot.Headgear&&i.ParentId==Guid.Empty&&i.H>0)) {
                    float available=Math.Min(seconds,item.ChargeSeconds);shield=Math.Min(1,shield+Math.Min(1,item.H/100)*available/seconds);item.ChargeSeconds=Math.Max(0,item.ChargeSeconds-seconds);
                }
                appliedPsi=profile.Psi*(1-shield);n.Vitals.Psi=Math.Min(100,n.Vitals.Psi+appliedPsi);n.Vitals.Shock=Math.Min(100,n.Vitals.Shock+appliedPsi*.25f);n.Vitals.Evaluate();n.SyncHealth();n.Validate();
            }''')
t=replace(t,'if(profile.DisorientationSeconds>0) {','if(profile.DisorientationSeconds>0&&appliedPsi>0) {')
t=replace(t,'Math.Min(1,profile.Psi/20)','Math.Min(1,appliedPsi/20)')
t=replace(t,'profile.Damage>0||profile.Psi>0;','profile.Damage>0||appliedPsi>0;')
patch.append(save(p,t,'S4_POPULATION_INSTALL_1'))
(O/'integration.patch').write_text(''.join(patch))
(O/'COMPOSE_BASELINES.json').write_text(json.dumps({'format':'devgame-s4-source-patch-v1','parent':'S4_WORLD_HOST_1','parent_manifest_sha256':sha(W/'MANIFEST.json'),'parent_source03':'5f410462120670f13653de8e6cd35d858d772aa19be3c4470b8ec9aab4f19213','population_install_manifest_sha256':sha(I/'MANIFEST.json'),'patch':'integration.patch','applied':False,'targets':changes},ensure_ascii=False,indent=2)+'\n')
for f in sorted((O/'source').rglob('*.cs')):
 meta=Path(str(f)+'.meta')
 if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame:S4PopulationHost:'+str(f.relative_to(O/'source'))).hex+'\n')
inputs=[]
for p in [W/'MANIFEST.json',W/'CHECKPOINT.json',I/'MANIFEST.json',R/'work/s4-staged/ZonePopulation/PopulationPersistence.cs',R/'work/s4-staged/ZonePopulation/PopulationSimulation.cs',R/'work/s4-staged/ZonePopulation/ZoneS2PopulationBridge.cs']:
 inputs.append(dict(path=str(p.relative_to(R)),sha256=sha(p)))
mapping={str(p.relative_to(O)):str(p.relative_to(O/'source')) for p in sorted((O/'source').rglob('*')) if p.is_file()}
outputs=[dict(path=str(p.relative_to(O)),sha256=sha(p)) for p in sorted(O.rglob('*')) if p.is_file() and p.name not in ['MANIFEST.json']]
(O/'MANIFEST.json').write_text(json.dumps({'format':'devgame-s4-source-packet-v1','status':'written-source-only-not-integrated-not-compiled-not-tested-not-game','parent':'S4_WORLD_HOST_1','parent_manifest_sha256':sha(W/'MANIFEST.json'),'copy_mapping':mapping,'inputs':inputs,'outputs':outputs},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'targets':len(changes),'new_cs':len(list((O/'source').rglob('*.cs'))),'copy_mapping':len(mapping),'parent':sha(W/'MANIFEST.json'),'manifest':sha(O/'MANIFEST.json')},ensure_ascii=False))
