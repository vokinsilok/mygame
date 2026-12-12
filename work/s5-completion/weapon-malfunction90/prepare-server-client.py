from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';rows=[]
def rep(s,a,b):assert s.count(a)==1,(a,s.count(a));return s.replace(a,b)
def edit(rel,change):
 p=R/rel;b=p.read_bytes();s=change(b.decode());assert b.decode()!=s
 for part,data in [('before',b),('proposed',s.encode())]:
  q=D/part/rel;q.parent.mkdir(parents=True,exist_ok=True);assert not q.exists();q.write_bytes(data)
 rows.append({'path':rel,'beforeSha256':hashlib.sha256(b).hexdigest(),'proposedSha256':hashlib.sha256(s.encode()).hexdigest()})
def server(s):
 a='''                double duration = S3WeaponRules.IsM700Action(kind)?''';s=rep(s,a,'''                if(kind==ExpeditionAction.ClearWeaponMalfunction&&s.State.HeldFirearm?.BoltState!=S3BoltState.Jammed){Say(s,"В оружии нет задержки");AckWeapon(s,id,true);return;}
                double duration = kind==ExpeditionAction.ClearWeaponMalfunction?S3WeaponCatalog.MalfunctionClearSeconds:S3WeaponRules.IsM700Action(kind)?''')
 a='''S3WeaponRules.IsM700Action(kind)?(kind==ExpeditionAction.LoadFixedRound?"Снаряжение .308: 1,9 с…":"Затвор: 1,9 с…")''';s=rep(s,a,'''kind==ExpeditionAction.ClearWeaponMalfunction?"Устранение задержки: 2,5 с…":S3WeaponRules.IsM700Action(kind)?(kind==ExpeditionAction.LoadFixedRound?"Снаряжение .308: 1,9 с…":"Затвор: 1,9 с…")''')
 a='''                bool m700=S3WeaponRules.IsM700Action(action)||action==ExpeditionAction.Fire;
                if(m700){next=S3WeaponRules.Propose(current,action,operation);message=S3WeaponRules.Message(action);}
                else next=ExpeditionRules.Propose(current, action, out message, sourceItem);'''
 b='''                bool projectile=action==ExpeditionAction.Fire;
                if(action==ExpeditionAction.Fire){
                    next=S3WeaponRules.ProposeFire(current,operation,DrawS5WeaponMalfunctionSample(),out projectile);
                    if(ForceS5WeaponMalfunction(s,operation)){next=S3WeaponRules.ProposeFailureToFire(current,operation);projectile=false;}
                    message=projectile?S3WeaponRules.Message(action):"Задержка оружия";
                }
                else if(S3WeaponRules.IsM700Action(action)){next=S3WeaponRules.Propose(current,action,operation);message=S3WeaponRules.Message(action);}
                else next=ExpeditionRules.Propose(current, action, out message, sourceItem);''';s=rep(s,a,b)
 # Keep obstruction validation for every Fire intent, including a failure proposal. Only actual
 # projectiles receive shot wear/progress/round launch/network shot count.
 a='''if (action == ExpeditionAction.Fire) { next = S2Rules.ProposeWeaponWear''';s=rep(s,a,'''if (projectile) { next = S2Rules.ProposeWeaponWear''')
 a='''if(action==ExpeditionAction.Fire){
                    shotSequence=''';s=rep(s,a,'''if(projectile){
                    shotSequence=''')
 a='''}else if(action==ExpeditionAction.Fire)events.Add(ResultEvent(operation,next,S3ProgressEventKind.WorldAction,S3Skill.None,1,"fire"));''';s=rep(s,a,'''}else if(projectile)events.Add(ResultEvent(operation,next,S3ProgressEventKind.WorldAction,S3Skill.None,1,"fire"));''')
 s=rep(s,'if(action==ExpeditionAction.Fire&&result.CommitAttempted){','if(projectile&&result.CommitAttempted){')
 return s
def game(s):
 a='''RequestWeapon((S3BoltState)local.WeaponBolt.Value==S3BoltState.Open?ExpeditionAction.CloseBolt:ExpeditionAction.OpenBolt,Vector3.zero);''';return rep(s,a,'''RequestWeapon((S3BoltState)local.WeaponBolt.Value==S3BoltState.Jammed?ExpeditionAction.ClearWeaponMalfunction:(S3BoltState)local.WeaponBolt.Value==S3BoltState.Open?ExpeditionAction.CloseBolt:ExpeditionAction.OpenBolt,Vector3.zero);''')
def projection(s):
 a='''ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.LoadFixedRound,ExpeditionAction.Fire}:new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.Fire}''';return rep(s,a,'''ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.LoadFixedRound,ExpeditionAction.ClearWeaponMalfunction,ExpeditionAction.Fire}:new[]{ExpeditionAction.OpenBolt,ExpeditionAction.CloseBolt,ExpeditionAction.ClearWeaponMalfunction,ExpeditionAction.Fire}''')
def adapter(s):
 s=rep(s,'FireMode = m700 ?','FireMode = (m700||rifle)&&actor.WeaponBolt.Value==(byte)S3BoltState.Jammed ? "Задержка · "+S2Controls.Current.OperateBolt : m700 ?')
 a='''            if (type == S1ItemTemplate.Rifle) text +=''';s=rep(s,a,'''            if(S3WeaponCatalog.IsFirearm(type)&&item.BoltState==(byte)S3BoltState.Jammed)text+="Задержка оружия. Устранить: "+S2Controls.Current.OperateBolt+"; действие требует 2,5 с неподвижности.\\n";
            if (type == S1ItemTemplate.Rifle) text +=''')
 return s
def animation(s):return rep(s,'action == ExpeditionAction.OpenBolt ? "OpenBolt" :','action == ExpeditionAction.OpenBolt || action == ExpeditionAction.ClearWeaponMalfunction ? "OpenBolt" :')
def probe(s):return rep(s,'new[]{"OpenBolt","CloseBolt","LoadFixedRound","Fire"}','new[]{"OpenBolt","CloseBolt","LoadFixedRound","ClearWeaponMalfunction","Fire"}')
for rel,fn in [
 ('apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs',server),
 ('apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',game),
 ('apps/unity/DevGame/Assets/DevGame/S1/Server/S3InventoryProjectionServer.cs',projection),
 ('apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs',adapter),
 ('apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3M700Animation.cs',animation),
 ('apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs',probe)]:edit(rel,fn)
(D/'SERVER-CLIENT-PROPOSAL.json').write_text(json.dumps({'status':'STAGED_NOT_COMPILED_NOT_APPLIED','changes':rows,'clearActionTimerSeconds':2.5,'sameOperationLookupBeforeDraw':True,'acceptedImmutableCommitRetryNeverRerolls':True,'noProjectileAmmoWearProgressOrShotCounterOnFailure':True,'key':'existing configured OperateBolt key, context-dispatches distinct clear action; no binding reset','ownerHud':'fault and actual configured key','animation':'M700 accepted clear timeline reuses existing authored OpenBolt clip; final open state','stillNeeded':['server private RNG and strict optional local fault injector','ProposeFailureToFire validated helper','profile208 guards','readonly Format8 reader qualification and cold migration proof','actual compile/native/delivery']},indent=2)+'\n');print('WPN005_SERVER_CLIENT90_STAGED_6_FILES_NOT_APPLIED')
