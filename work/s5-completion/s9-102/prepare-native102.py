"""Bounded normal purchases and existing owner inputs; never seed, refund or activate a field."""
from pathlib import Path
import hashlib,json,uuid
R=Path('/Users/vokinsilok/DevGame');ROOT=R/'work/s5-completion';run=uuid.UUID('8c4c2a9ba40d4535a934201492d8239e')
base=json.loads((ROOT/'native101-restore-r5/AFTER-CAPTURE.json').read_text());old=base['current'];trader='5f9635cf-f6c0-2fae-8f1a-0d9d22336238'
def op(route,name):return str(uuid.uuid5(run,'native:'+route+':'+name))
def uid(parent,role):return str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+parent+':'+role).encode()).digest()[:16]))
def step(id,kind,**x):
 row=dict(id=id,kind=kind,timeout=25);row.update(x);return row
def menu(id,m):return step(id,'menu',menu=m)
def button(id,name,label,ack=False):return step(id,'ui-button',button_name=name,label=label,expect_ack=ack)
def buy(route,name,cat,q):
 args={'trader':trader,'catalog':cat,'quantity':q};return [step('quote'+name,'request',action='shop-quote',args=args,retry_busy=True),step('buy'+name,'request',action='shop-buy',args=dict(args,token={'$ref':'quote'+name+'.response.detail.trade.Token'}),operation=op(route,'buy'+name),retry_busy=True)]
def gate(id,name):return step(id,'snapshot',wait_signal={'name':name,'seconds':180})
def move(id,x,z,t=.3):return step(id,'move',x=x,z=z,tolerance=t)
def weapon(route,id,action,**kw):return step(id,'weapon-action',action=action,operation=op(route,id),owner_nv_commit=True,expect_shots_delta=1 if action=='Fire'else 0,**kw)
def write(name,ordinal,route,steps,plan):
 D=ROOT/name
 if D.exists():
  assert not (D/'native.log').exists() and json.loads((D/'route.json').read_text())=={'purpose':'devgame-s3-qa-v1','route_id':route,'steps':steps}
  return
 D.mkdir(exist_ok=False);(D/'signals').mkdir(mode=0o700)
 p=D/'route.json';p.write_text(json.dumps({'purpose':'devgame-s3-qa-v1','route_id':route,'steps':steps},ensure_ascii=False,indent=2)+'\n');p.chmod(0o600)
 (D/'PLAN.json').write_text(json.dumps(dict(plan,status='PREPARED_NOT_EXECUTED',actorOrdinal=ordinal,steps=len(steps),resetRefundNewFoundActivation=False,fullS5Acceptance=False),indent=2)+'\n')
 text='''from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/NAME';i=json.loads((R/'work/s5-completion/launcher-install102/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r43'
assert json.loads((R/'work/s5-completion/launcher-install102/FILES.json').read_text())['status']=='INSTALLED_FILES_EXACT_FROZEN_MAC102'
assert json.loads((R/'work/s5-completion/launcher-install102/SIGNATURE.json').read_text())['exitCode']==0
with (D/'native.log').open('x')as out:
 p=subprocess.Popen(['python3',str(R/'work/s5-completion/gameplay-probe102.py'),'--run','t4-world-migration-r1','--ordinal','ORDINAL','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','1200','--probe-command-limit','768'],cwd=R,stdout=out,stderr=subprocess.STDOUT);(D/'PROCESS.json').write_text(json.dumps({'parentPid':p.pid,'actorOrdinal':ORDINAL,'deadlineSeconds':1200},indent=2)+'\\n');code=p.wait(timeout=1240)
print('NATIVE102_EXIT '+str(code),flush=True);raise SystemExit(code)
'''.replace('NAME',name).replace('ORDINAL',str(ordinal));(D/'run.py').write_text(text)
# Belt: retain the existing K1, move by normal locomotion, buy/equip/unequip one belt, finish at observer position.
route='s5_v102_belt_r1';belt=uid(op(route,'buyBelt'),'s3-npc:ArtifactBelt:0')
s=[step('continue','arrival',choice=0),menu('closeMenus','close'),step('before','snapshot',expect={'life':0,'money':10712,'shots':0,'weapon_template':1})]
for n,(x,z)in enumerate([(85,-25),(60,-25),(35,-25),(9,-16),(9,-8),(-1,8)]):s.append(move('toTrader'+str(n),x,z))
s+=buy(route,'Belt','ArtifactBelt',1)+[menu('inventoryBelt','inventory'),button('selectBelt','item:'+belt,'Пояс артефактов'),button('equipBelt','action:Equip','Надеть / закрепить',True),step('beltEquipped','snapshot'),step('beltEquippedView','capture'),button('unequipBelt','action:Unequip','Снять',True),step('beltUnequipped','snapshot'),menu('closeInventory','close')]
for n,(x,z)in enumerate([(9,-8),(9,-16),(35,-25),(60,-25),(85,-25),(104.5,-25),(103.8,-25)]):s.append(move('toObserver'+str(n),x,z,.06 if n==6 else .3))
s+=[step('final','snapshot',expect={'life':0,'shots':0,'weapon_template':1}),step('finalView','capture')]
write('native102-belt-r1',1,route,s,{'beltUid':belt,'operation':op(route,'buyBelt'),'purchases':{'ArtifactBelt':1},'shots':0})
# S9: actor5 ordinary healthy character with 100000; no purchases by already-poor actor1.
route='s5_v102_s9_r1';gun=uid(op(route,'buyS9'),'s3-npc:S9:0');rifle=next(i['uid']for i in old[5]['snapshot']['items']if i['template']=='Rifle')
s=[step('continue','arrival',choice=0),menu('closeMenus','close'),step('before','snapshot',expect={'life':0,'money':100000,'shots':0,'weapon_template':1}),move('toTrader',-1,8)]
for name,cat,q in [('S9','S9',1),('Magazines','S9Magazine',2),('Ammo','Ammo9x19',6)]:s+=buy(route,name,cat,q)
s+=[menu('inventoryS9','inventory'),button('selectS9','item:'+gun,'ПП S9'),button('takeS9','action:TakeInHands','Взять в руки',True),menu('closeS9Inventory','close')]
for n,(x,z)in enumerate([(9,-8),(9,-16),(35,-25),(60,-25),(85,-25),(100,-25)]):s.append(move('toRange'+str(n),x,z))
s+=[step('s9Ready','snapshot',expect={'weapon_template':36,'s9_projection.owner_ready':True,'shots':0})]
for n in range(3):s.append(weapon(route,'loadFirst'+str(n),'LoadSpareRound'))
s+=[weapon(route,'reloadFirst','ReloadMagazine',observe_pending=True),step('waitFirstReloadMid','wait',seconds=1.3),step('firstReloadView','capture'),step('waitFirstReloadEnd','wait',seconds=2),step('firstReloadAck','snapshot',expect={'last_weapon_operation':op(route,'reloadFirst'),'last_weapon_result':1}),weapon(route,'openFirst','OpenBolt'),weapon(route,'closeFirst','CloseBolt'),gate('autoGate','fire-ready'),step('automaticInput','manual',seconds=15,timeout=30),step('automaticDone','snapshot',expect={'life':0,'weapon_template':36,'shots':3,'weapon_bolt':2,'weapon_chamber':1,'qa_weapon_input.focused_manual_fire_down_edges':{'$gte':1},'qa_weapon_input.longest_focused_manual_fire_hold_seconds':{'$gte':1},'firearm_motion.shot_sequence':3}),step('automaticView','capture')]
for n in range(3):s.append(weapon(route,'loadSecond'+str(n),'LoadSpareRound'))
s+=[gate('aimGate','aim-ready'),step('aimInput','manual',seconds=5,timeout=15),step('ownerAdsView','capture',expect={'s9_projection.aiming':True}),gate('observerGate','observer-ready'),weapon(route,'reloadSecond','ReloadMagazine',observe_pending=True),step('waitSecondReloadMid','wait',seconds=1.3),step('secondReloadView','capture'),step('waitSecondReloadEnd','wait',seconds=2),step('secondReloadAck','snapshot',expect={'last_weapon_operation':op(route,'reloadSecond'),'last_weapon_result':1}),weapon(route,'closeSecond','CloseBolt')]
for n in range(4,7):
 s.append(weapon(route,'shot'+str(n),'Fire',aim_forward_from='automaticDone',aim_vertical=.8,expect={'shots':n}));s.append(step('gap'+str(n),'wait',seconds=.3))
s+=[step('replayShot4','weapon-action',action='Fire',operation=op(route,'shot4'),owner_nv_commit=True,expect_shots_delta=0,aim={'$ref':'shot4.response.sent_aim'},expect={'shots':6,'firearm_motion.shot_sequence':6,'weapon_bolt':2,'weapon_chamber':1}),step('emptyS9View','capture'),gate('observerDoneGate','observer-done'),menu('inventoryK1','inventory'),button('selectK1','item:'+rifle,'Карабин К-1'),button('restoreK1','action:TakeInHands','Взять в руки',True),menu('closeFinalInventory','close'),step('final','snapshot',expect={'life':0,'shots':6,'weapon_template':1}),step('finalView','capture')]
write('native102-s9-r1',5,route,s,{'gunUid':gun,'oldRifleUid':rifle,'operations':{n:op(route,n)for n in ['buyS9','buyMagazines','buyAmmo','reloadFirst','reloadSecond','shot4','shot5','shot6']},'purchases':{'S9':1,'S9Magazine':2,'Ammo9x19':6},'shots':6,'automaticFirstBurst':3,'manualInput':'normal remapped Fire=L/Aim=K through Sky; no game input injection','aimLatchedForObserverByDiagnosticInputHandoff':True})
# Observer starts only after the owner's single-window automatic burst and ADS.
route='s5_v102_s9_observer_r1';peer='clothing_projection.remote_players.0'
s=[step('continue','arrival',choice=0),menu('closeMenus','close'),move('faceEast',104.5,-25,.06),move('faceS9',103.8,-25,.06),step('settle','wait',seconds=.5),step('remoteAdsView','capture',expect={peer+'.public_id':old[5]['snapshot']['public_id'],peer+'.s9.visible':True,peer+'.firearm_motion.aiming':True}),gate('reloadGate','reload-ready'),step('reloadMid','wait',seconds=1.2),step('remoteReloadView','capture',expect={peer+'.firearm_motion.action':1}),step('waitShots','wait',seconds=9),step('remoteEmptyView','capture',expect={peer+'.s9.visible':True,peer+'.firearm_motion.shot_sequence':6,peer+'.firearm_motion.bolt_open':True}),step('final','snapshot',expect={'life':0,'shots':0,'weapon_template':1})]
write('native102-s9-observer-r1',1,route,s,{'purchases':{},'shots':0,'simultaneousClientsAtMost':2,'ownerPublicIdObserved':old[5]['snapshot']['public_id']})
print('Three bounded routes prepared; single-window automatic input before one two-client public-pose observation; not executed')
