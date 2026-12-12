from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');p=R/'work/s5-completion/gameplay-probe84b.py';s=p.read_text();a="payload = {key: value for key, value in step.items() if key not in {'id', 'timeout', 'expect', 'allow_error', 'retry_busy'}}";b="""payload = {key: value for key, value in step.items() if key not in {'id', 'timeout', 'expect', 'allow_error', 'retry_busy', 'aim_target', 'aim_from'}}
            if 'aim_target' in step:
                if step.get('kind') != 'weapon-action' or step.get('action') != 'Fire' or 'aim' in step:
                    raise ValueError('AIM_TARGET_REQUIRES_FIRE')
                pose = results.get(step.get('aim_from')) or {}
                projection = pose.get('owner_aim_projection') or {}
                eye = projection.get('server_eye_position') or {}
                target = step['aim_target']
                if (pose.get('owner_public_id') != owner or pose.get('weapon_template') != 1
                        or pose.get('life') != 0 or projection.get('remote_authoritative') is not False
                        or not isinstance(target, dict) or set(target) != {'x', 'y', 'z'}):
                    raise ValueError('AIM_SOURCE_NOT_OWN_K1_POSE')
                values_aim = [eye.get(k) for k in ('x', 'y', 'z')] + [projection.get('yaw_degrees')] + [target[k] for k in ('x', 'y', 'z')]
                if any(type(x) not in (int, float) or not math.isfinite(x) for x in values_aim):
                    raise ValueError('AIM_TARGET_INVALID')
                yaw = math.radians(projection['yaw_degrees'])
                base = {'x': eye['x'] + math.cos(yaw) * .22, 'y': eye['y'] - .205, 'z': eye['z'] - math.sin(yaw) * .22}
                delta = {k: target[k] - base[k] for k in ('x', 'y', 'z')}
                reach = math.sqrt(sum(x * x for x in delta.values()))
                if not 2 <= reach <= 40:
                    raise ValueError('AIM_TARGET_REACH_INVALID')
                payload['aim'] = {k: x / reach for k, x in delta.items()}
""";assert s.count(a)==1;n=R/'work/s5-completion/gameplay-probe84c.py';assert not n.exists();new=s.replace(a,b);compile(new,str(n),'exec');n.write_text(new)
D=R/'work/s5-completion/routes84';out=D/'actor2-ordinary-death-respawn-nlr.json';assert not out.exists();steps=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5},{'id':'before','kind':'snapshot','timeout':10,'expect':{'life':0,'money':100000}}]
for i,x in enumerate([30,52,76]):steps.append({'id':f'leaveSafeZone{i+1}','kind':'move','x':x,'z':-13,'tolerance':.3,'timeout':30})
steps.append({'id':'atTestPoint','kind':'snapshot','timeout':10,'expect':{'life':0,'money':100000,'s4_content.collision_ready_at_owner':True,'s4_content.navigation_ready_at_owner':True}})
for i in range(8):
 steps.extend([{'id':f'ordinaryDelay{i+1}','kind':'wait','seconds':29,'timeout':30},{'id':f'deathState{i+1}','kind':'snapshot','timeout':10}])
steps.extend([{'id':'ordinaryDeath','kind':'snapshot','timeout':10,'expect':{'life':2,'money':95000}}, {'id':'respawnBackup','kind':'request','action':'spawn-select','args':{'point':'backup','kit':'base'},'retry_busy':True,'timeout':30}, {'id':'newBodySettle','kind':'wait','seconds':3,'timeout':6}, {'id':'newBody','kind':'snapshot','timeout':10,'expect':{'life':0,'money':95000}}, {'id':'returnApproach','kind':'move','x':40,'z':325,'tolerance':.4,'timeout':30}, {'id':'enterOwnNlr','kind':'move','x':76,'z':280,'tolerance':.4,'timeout':30}, {'id':'warningState','kind':'snapshot','timeout':5,'expect':{'life':0,'money':95000}}, {'id':'warningView','kind':'capture','timeout':10}]);out.write_text(json.dumps({'purpose':'devgame-s3-qa-v1','route_id':'s5_v84_actor2_ordinary_death_nlr_a','steps':steps},ensure_ascii=False,indent=2)+'\n');out.chmod(0o600)
fix={'status':'EXTERNAL_QA_K1_AIM_DERIVATION_PREPARED_NOT_RUNTIME_VERIFIED','beforeHelperSha256':hashlib.sha256(p.read_bytes()).hexdigest(),'afterHelperSha256':hashlib.sha256(n.read_bytes()).hexdigest(),'scope':'existing provided Fire aim computed from own validated pose snapshot and explicit target point; canonical K1 base muzzle. Same owner/session/RPC/operation/server physics and hit validation. No fixtures or player pose writes.','metadataKeysNotSentToEngine':['aim_target','aim_from']};(R/'work/s5-completion/active-integration84/AIM-TARGET-HELPER.json').write_text(json.dumps(fix,indent=2)+'\n');print('NLR victim route prepared; shooter route must use actual stationary victim snapshot')
