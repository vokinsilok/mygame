from pathlib import Path
import difflib,hashlib,json,textwrap
root=Path.cwd(); stage=root/'work/s3-m700/review-fixes'
paths=['apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs','apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs']
original={p:(root/p).read_text() for p in paths}

def replace_once(s,old,new):
    if s.count(old)!=1:raise RuntimeError('Expected one source fragment: '+old[:100])
    return s.replace(old,new,1)

p=paths[0];s=original[p]
a=s.index('        public void Intent(S1Player player, string operation, int action, Vector3 aim)')
b=s.index('        async Task Execute(',a)
old=s[a:b]
body=old[old.index('            if(s.State.Vitals.Life'):]
body=body[:body.rfind('\n        }')]
body=replace_once(body,'            var kind = (ExpeditionAction)action;\n','')
body=replace_once(body,'            if(kind==ExpeditionAction.AimWeapon||kind==ExpeditionAction.LowerWeapon){player.WeaponAiming.Value=kind==ExpeditionAction.AimWeapon&&s.State.HeldFirearm?.Template==S1ItemTemplate.M700&&s.State.HeldFirearm.H>0&&s.Pending==null;return;}\n','')
body=replace_once(body,'''            if (kind == ExpeditionAction.ToggleDetector) {
                if (s.Pending != null) CancelExpeditionPending(s,"Действие прервано");
                SurvivalIntent(player,operation,(int)S2Action.Hands,(s.Detector?s.State.RifleId:s.State.DetectorId).ToString("D"),0,0); return;
            }
''','')
body=replace_once(body,'if(s.SurvivalJob!=null){var cancelled=s.SurvivalJob;s.SurvivalJob=null;_ = CancelSurvivalJob(s,cancelled);return;}','if(s.SurvivalJob!=null){var cancelled=s.SurvivalJob;s.SurvivalJob=null;busyTransferred=true;_ = CancelSurvivalJob(s,cancelled);return;}')
body=replace_once(body,'if(s.Pending.Operation==id&&s.Pending.Action==kind&&s.Pending.Aim==aim)return;','if(s.Pending.Operation==id){if(!SamePendingIntent(s.Pending,kind,aim)){Say(s,"S1_OPERATION_PAYLOAD_CHANGED");AckWeapon(s,id,true);}return;}')
body=replace_once(body,'            if (s.Pending != null) {','            if(pendingAtEntry!=null&&kind!=ExpeditionAction.Fire)return;\n            if (s.Pending != null) {')
body=replace_once(body,'            _ = Execute(s, id, kind, aim);','            busyTransferred=true;_ = Execute(s,id,kind,aim,receiptChecked:true);')
new='''        public void Intent(S1Player player, string operation, int action, Vector3 aim)
        {
            if (stopping || !sessions.TryGetValue(player.OwnerClientId,out Session s) || !ReferenceEquals(s.Player,player) ||
                s.State==null || s.Busy || HasQueuedCombat(s) || s.Closing || s.Authority==null ||
                !s.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || !Guid.TryParse(operation,out Guid id) || id==Guid.Empty ||
                !Enum.IsDefined(typeof(ExpeditionAction),action) || float.IsNaN(aim.sqrMagnitude) || float.IsInfinity(aim.sqrMagnitude))return;
            var kind=(ExpeditionAction)action;
            var pendingAtEntry=s.Pending;
            // Retry активного pending не должен пересекать await: movement cancellation остаётся окончательной.
            if(pendingAtEntry!=null&&pendingAtEntry.Operation==id){
                if(!SamePendingIntent(pendingAtEntry,kind,aim)){Say(s,"S1_OPERATION_PAYLOAD_CHANGED");AckWeapon(s,id,true);}return;
            }
            // Поза и переключение S2 не являются этим durable Expedition intent.
            if(kind==ExpeditionAction.AimWeapon||kind==ExpeditionAction.LowerWeapon||kind==ExpeditionAction.ToggleDetector){
                if(s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value){AckWeapon(s,id,true);return;}
                if(kind!=ExpeditionAction.ToggleDetector){player.WeaponAiming.Value=kind==ExpeditionAction.AimWeapon&&s.State.HeldFirearm?.Template==S1ItemTemplate.M700&&s.State.HeldFirearm.H>0&&s.Pending==null;return;}
                if(s.Pending!=null)CancelExpeditionPending(s,"Действие прервано");
                SurvivalIntent(player,operation,(int)S2Action.Hands,(s.Detector?s.State.RifleId:s.State.DetectorId).ToString("D"),0,0);return;
            }
            _ = ResolveExpeditionIntent(s,player,player.OwnerClientId,s.Authority,id,kind,aim,pendingAtEntry);
        }
        static bool SamePendingIntent(PendingAction pending,ExpeditionAction kind,Vector3 aim)
        {return pending.Action==kind&&pending.Aim.x==aim.x&&pending.Aim.y==aim.y&&pending.Aim.z==aim.z;}
        bool IntentSessionActive(Session s,S1Player player,ulong client,AuthorityWindow authority)
        {
            return !stopping && player!=null && !s.Closing && s.State!=null &&
                sessions.TryGetValue(client,out var current) && ReferenceEquals(current,s) && ReferenceEquals(s.Player,player) &&
                player.OwnerClientId==client && ReferenceEquals(s.Authority,authority) && authority!=null && authority.IsActive(Time.realtimeSinceStartupAsDouble);
        }
        async Task ResolveExpeditionIntent(Session s,S1Player player,ulong client,AuthorityWindow authority,Guid id,ExpeditionAction kind,Vector3 aim,PendingAction pendingAtEntry)
        {
            // До первого await захватываем Busy: lookup не открывает гонку с новой мутацией/сменой сессии.
            s.Busy=true;bool busyTransferred=false;
            try{
                var old=await store.LoadOperationAsync(worldId,id,lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(old!=null){
                    if(old.CharacterId!=s.Character)throw new InvalidOperationException("S1_OPERATION_OWNER");
                    string prior=ReadReceipt(old.Result,kind,aim);
                    player.Project(s.State,prior);AckWeapon(s,id,false);return;
                }
'''+textwrap.indent(body,'    ')+'''
            }
            catch(InvalidOperationException exception){if(IntentSessionActive(s,player,client,authority)){Say(s,exception.Message);AckWeapon(s,id,true);}}
            catch(Exception){Close(client,s);}
            finally{if(!busyTransferred)s.Busy=false;}
        }
'''
s=s[:a]+new+s[b:]
s=replace_once(s,'async Task Execute(Session s, Guid operation, ExpeditionAction action, Vector3 aim,Guid expectedWeapon=default,string expectedStamp=null)','async Task Execute(Session s, Guid operation, ExpeditionAction action, Vector3 aim,Guid expectedWeapon=default,string expectedStamp=null,bool receiptChecked=false)')
s=replace_once(s,'''            s.Busy = true;
            try
            {
                PersistedOperation old = await store.LoadOperationAsync(worldId, operation, lifetime.Token);
                if (old != null) {
                    if (old.CharacterId != s.Character) throw new InvalidOperationException("S1_OPERATION_OWNER");
                    string prior = ReadReceipt(old.Result, action, aim);
                    if (!s.Closing && s.Player != null) {s.Player.Project(s.State, prior);AckWeapon(s,operation,false);}
                    return;
                }
''','''            s.Busy = true;
            var requestPlayer=s.Player;var requestAuthority=s.Authority;
            ulong requestClient=requestPlayer==null?ulong.MaxValue:requestPlayer.OwnerClientId;
            try
            {
                if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;
                if(!receiptChecked){
                    PersistedOperation old=await store.LoadOperationAsync(worldId,operation,lifetime.Token);
                    if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;
                    if(old!=null){
                        if(old.CharacterId!=s.Character)throw new InvalidOperationException("S1_OPERATION_OWNER");
                        string prior=ReadReceipt(old.Result,action,aim);
                        requestPlayer.Project(s.State,prior);AckWeapon(s,operation,false);return;
                    }
                }
''')
s=replace_once(s,'                Vector3 shotOrigin = action == ExpeditionAction.Fire ? Muzzle(s.Player, aim,shotProfile) : Vector3.zero;','''                Vector3 shotOrigin = action == ExpeditionAction.Fire ? Muzzle(requestPlayer,aim,shotProfile) : Vector3.zero;
                Vector3 shotAim=aim;uint shotSequence=0;bool shotProtected=false;
                if(action==ExpeditionAction.Fire){
                    shotSequence=unchecked(requestPlayer.Shots.Value+1u);
                    float instability=(.1f+Math.Max(0,current.Vitals.ArmStabilityMultiplier()-1))*current.WeaponInstabilityMultiplier;
                    shotAim=Quaternion.AngleAxis(Mathf.Sin(shotSequence*2.399f)*.3f*instability,Vector3.up)*aim;
                    shotProtected=S2WorldLayout.TraderDistance(requestPlayer.transform.position)<=12;
                }''')
commitline='                var result=await CommitS3EventsAsync(new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),Receipt(action,aim,message),resourceChange),new Dictionary<Guid,ExpeditionState>{{s.Character,next}},events);'
guardedCommitline=commitline[:-2]+',preDispatchGuard:()=>IntentSessionActive(s,requestPlayer,requestClient,requestAuthority));'
s=replace_once(s,commitline,'                if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;\n'+guardedCommitline)
s=replace_once(s,'''                if (s.Player != null) { s.Player.DetectorActive.Value = s.Detector; s.Player.Project(next, s.Player.Message.Value.ToString()); }
                if (resourceChange != null) { field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token); BroadcastField(); }
                if (!s.Closing && s.Authority.IsActive(Time.realtimeSinceStartupAsDouble) && s.Player != null) {
                    s.Player.Project(next, message);AckWeapon(s,operation,false);
                    if (action == ExpeditionAction.Fire && !result.Replayed) { s.Player.Shots.Value++; float instability=(.1f+Math.Max(0,s.State.Vitals.ArmStabilityMultiplier()-1))*s.State.WeaponInstabilityMultiplier; var shotAim=Quaternion.AngleAxis(Mathf.Sin(s.Player.Shots.Value*2.399f)*.3f*instability,Vector3.up)*aim; Shoot(shotOrigin, shotAim, s.Character, operation, S2WorldLayout.TraderDistance(s.Player.transform.position)<=12,shotProfile); }
                }
''','''                // Receipt уже был исключён до proposal; CommitAttempted означает подтверждённый
                // исход отправленного здесь immutable request, в том числе после потерянного DB response.
                // Accepted выстрел не отменяется последующим disconnect/revoke: pose/profile/protection захвачены до I/O.
                if(action==ExpeditionAction.Fire&&result.CommitAttempted){
                    Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile);
                    if(requestPlayer!=null)requestPlayer.Shots.Value=shotSequence;
                }
                if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){requestPlayer.DetectorActive.Value=s.Detector;requestPlayer.Project(next,requestPlayer.Message.Value.ToString());}
                if(resourceChange!=null){field=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);BroadcastField();}
                if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){requestPlayer.Project(next,message);AckWeapon(s,operation,false);}
''')
s=replace_once(s,'''            catch (InvalidOperationException exception) { AckWeapon(s,operation,true);if (s.Player != null) s.Player.Message.Value = new FixedString512Bytes(exception.Message); }
            catch (Exception) { Close(s.Player == null ? ulong.MaxValue : s.Player.OwnerClientId, s); }
''','''            catch(InvalidOperationException exception){if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){AckWeapon(s,operation,true);Say(s,exception.Message);}}
            catch(Exception){Close(requestClient,s);}
''')
updated={p:s}
p=paths[1];s=original[p]
s=replace_once(s,'            public bool Replayed;','''            public bool Replayed;
            // false для найденного до обработки receipt; true после подтверждённой отправки нашего request.
            // Replayed отдельно описывает способ получения сохранённого состояния, а не запуск runtime эффекта.
            public bool CommitAttempted;''')
s=replace_once(s,'            IDictionary<Guid,ExpeditionState> consumedBefore=null,Action<S3Realm> edit=null)','            IDictionary<Guid,ExpeditionState> consumedBefore=null,Action<S3Realm> edit=null,Func<bool> preDispatchGuard=null)')
s=replace_once(s,'                var committed=await CommitWorldDurableAsync(request,lifetime.Token);','''                // Последняя проверка только перед первой отправкой. После неё immutable request
                // принадлежит durable retry: revoke/disconnect не отменяет неизвестный/принятый исход.
                if(preDispatchGuard!=null&&!preDispatchGuard())throw new InvalidOperationException("Сессия завершена до принятия действия");
                var committed=await CommitWorldDurableAsync(request,lifetime.Token);''')
s=replace_once(s,'                if(committed.Replayed)return await ReloadS3EventCommit(poststates.Keys);','''                // prior==null, Busy и s3Lane удерживаются. Store проверил точный fingerprint;
                // receipt содержит все written character/entity versions и при replay. Наш work
                // поэтому уже является подтверждённым poststate; дополнительного read/await здесь нет.''')
s=replace_once(s,'return new S3EventCommitResult{Characters=work.Characters,Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version)};','return new S3EventCommitResult{Replayed=committed.Replayed,CommitAttempted=true,Characters=work.Characters,Versions=committed.Characters.ToDictionary(x=>x.Id,x=>x.Version)};')
updated[p]=s
hashes={}
patch=[]
for p in paths:
    source=(root/p).read_bytes()
    if source.decode()!=original[p]:raise RuntimeError('Active source changed while staging: '+p)
    before=stage/'before'/p;after=stage/'after'/p
    before.parent.mkdir(parents=True,exist_ok=True);after.parent.mkdir(parents=True,exist_ok=True)
    before.write_bytes(source);after.write_text(updated[p])
    hashes[p]={'before':hashlib.sha256(source).hexdigest(),'after':hashlib.sha256(updated[p].encode()).hexdigest()}
    patch.extend(difflib.unified_diff(original[p].splitlines(True),updated[p].splitlines(True),fromfile='a/'+p,tofile='b/'+p,n=3))
patch=''.join(patch);(stage/'staged.patch').write_text(patch)
(stage/'before-sha256.txt').write_text(''.join(v['before']+'  '+p+'\n' for p,v in hashes.items()))
(stage/'manifest.json').write_text(json.dumps({'mode':'staged-only-not-applied','findings':['R5/P1','R6/P2'],'files':hashes,'patchSha256':hashlib.sha256(patch.encode()).hexdigest(),'verification':'Не применено, не скомпилировано, QA/runtime не запускались; только чтение и подготовка patch.'},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'stagedFiles':len(paths),'patchLines':len(patch.splitlines()),'patchSha256':hashlib.sha256(patch.encode()).hexdigest()},ensure_ascii=False))
