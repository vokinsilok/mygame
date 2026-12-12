from pathlib import Path
import hashlib,json,difflib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/owner-weapon-retry';D.mkdir(exist_ok=False);B=R/'work/s5-completion/long-weapon-obstruction/proposed';game='apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs';probe='apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs';changes={};oldgame=(B/game).read_text();s=oldgame
s=s.replace('        Guid pendingWeaponOperation;','        Guid pendingWeaponOperation;\n        string pendingWeaponHand,pendingWeaponBody;')
a='''                    if(local.LastWeaponOperation.Value.ToString()==pendingWeaponOperation.ToString("D"))pendingWeaponOperation=Guid.Empty;''';b='''                    if(local.LastWeaponOperation.Value.ToString()==pendingWeaponOperation.ToString("D")||
                        local.Life.Value!=(int)S2LifeState.Conscious||local.Sleeping.Value||local.ArrivalSelectionAllowed.Value||
                        local.Hands.Value.ToString()!=pendingWeaponHand||local.PopulationOwner.Value.Body.ToString()!=pendingWeaponBody)pendingWeaponOperation=Guid.Empty;''';assert s.count(a)==1;s=s.replace(a,b)
s=s.replace('else local.Request(ExpeditionAction.ReloadMagazine,Vector3.zero);','else RequestWeapon(ExpeditionAction.ReloadMagazine,Vector3.zero);').replace('local.Request(ExpeditionAction.LoadSpareRound, Vector3.zero);','RequestWeapon(ExpeditionAction.LoadSpareRound, Vector3.zero);')
a='if(local.WeaponTemplate.Value==(int)S1ItemTemplate.M700)RequestWeapon(ExpeditionAction.Fire,camera.transform.forward);else local.Request(ExpeditionAction.Fire,camera.transform.forward);';assert s.count(a)==1;s=s.replace(a,'RequestWeapon(ExpeditionAction.Fire,camera.transform.forward);')
a='pendingWeaponOperation=Guid.NewGuid();pendingWeaponAction=action;';b='pendingWeaponOperation=Guid.NewGuid();pendingWeaponHand=local.Hands.Value.ToString();pendingWeaponBody=local.PopulationOwner.Value.Body.ToString();pendingWeaponAction=action;';assert s.count(a)==1;s=s.replace(a,b);changes[game]=(oldgame,s)
old=(R/probe).read_text();s=old;s=s.replace('bool weaponOwnerNvChanged;','bool weaponOwnerNvChanged;double weaponOwnerNextRetry;int weaponOwnerSendCount;')
a='submitted=true;player.Request(weaponAction,weaponSentAim,operation);status="weapon_action_submitted";';b='submitted=true;weaponOwnerSendCount=1;weaponOwnerNextRetry=Time.realtimeSinceStartupAsDouble+.8;player.Request(weaponAction,weaponSentAim,operation);status="weapon_action_submitted";';assert s.count(a)==1;s=s.replace(a,b)
a='''                    if(ownerOperation!=operation.ToString("D")||!ownerChanged)return;''';b='''                    if(ownerOperation!=operation.ToString("D")||!ownerChanged)
                    {
                        if(ownerOperation!=operation.ToString("D")&&Time.realtimeSinceStartupAsDouble>=weaponOwnerNextRetry)
                        {player.Request(weaponAction,weaponSentAim,operation);weaponOwnerSendCount++;weaponOwnerNextRetry=Time.realtimeSinceStartupAsDouble+.8;}
                        return;
                    }''';assert s.count(a)==1;s=s.replace(a,b)
a='["fresh_owner_nv"]=true,["fresh_server_ack_trace"]=false,["owner_nv_changed"]=true,';b=a+'["request_attempts"]=weaponOwnerSendCount,';assert s.count(a)==1;s=s.replace(a,b);changes[probe]=(old,s)
rows=[];patch=[]
for p,(old,new) in changes.items():
 for folder,txt in [('before',old),('proposed',new)]:
  q=D/folder/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_text(txt)
 H=lambda s:hashlib.sha256(s.encode()).hexdigest();rows.append({'path':p,'beforeSha256':H(old),'proposedSha256':H(new),'dependsOnLongWeaponLayer':p==game});patch+=difflib.unified_diff(old.splitlines(True),new.splitlines(True),fromfile='a/'+p,tofile='b/'+p)
(D/'owner-weapon-retry.patch').write_text(''.join(patch));(D/'manifest.json').write_text(json.dumps({'status':'STAGED_NOT_ACTIVE_NOT_COMPILED','files':rows,'scope':'ownerNV-only QA same-op same-payload retry .8sec until fresh result; default faulttrace mode unchanged. Regular K1 Fire/Reload/LoadSpare now share existing stable request retry with M700/bolt; stop retries on hand/body/life/arrival change. No server guards weakened','cause':'83 missing ACK observed; specific server early-return guard not traced, source permits Busy/frame/authority rejection. Do not claim exact runtime cause proven'},indent=2)+'\n')
s=(R/'work/s5-completion/gameplay-probe82.py').read_text();a="    if kind == 'weapon-action':\n        success = 'weapon_action_ack_lost'";b="    if kind == 'weapon-action' and step.get('owner_nv_commit') is True:\n        success = 'weapon_action_owner_rejected' if step.get('expect_result', 1) == 2 else 'weapon_action_owner_confirmed'\n    elif kind == 'weapon-action':\n        success = 'weapon_action_ack_lost'";assert s.count(a)==1;s=s.replace(a,b);(R/'work/s5-completion/gameplay-probe84.py').write_text(s)
print({'staged':len(rows),'productChanged':False,'externalAdapter84Prepared':True})
