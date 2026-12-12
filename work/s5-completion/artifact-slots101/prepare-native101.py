from pathlib import Path
import json,uuid,hashlib
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native101-belt-p9-r1';D.mkdir(exist_ok=True)
assert not (D/'route.json').exists();(D/'signals').mkdir(mode=0o700,exist_ok=True)
run=uuid.UUID('8c4c2a9ba40d4535a934201492d8239e');routeId='s5_v101_belt_and_p9_animation_r1';ops={n:str(uuid.uuid5(run,'native:1:'+routeId+':'+n))for n in ['buyBelt','buyRound']}
def uid(parent,role):return str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+parent+':'+role).encode()).digest()[:16]))
belt=uid(ops['buyBelt'],'s3-npc:ArtifactBelt:0')
def s(id,kind,**x):
    row=dict(id=id,kind=kind,timeout=25);row.update(x);return row
def ui(id,name,label,ack=False):return s(id,'ui-button',button_name=name,label=label,expect_ack=ack)
def menu(id,m):return s(id,'menu',menu=m)
steps=[s('continue','arrival',choice=0),menu('closeMenus','close'),s('before','snapshot',expect={'life':0,'money':10736,'shots':0,'weapon_template':1})]
for n,(x,z)in enumerate([(85,-25),(60,-25),(35,-25),(9,-16),(9,-8),(-1,8)]):steps.append(s('toTrader'+str(n),'move',x=x,z=z,tolerance=.3))
steps.append(s('atTrader','capture'))
for n,cat in [('buyBelt','ArtifactBelt'),('buyRound','Ammo9x19')]:
    q='quote'+n[3:];args={'trader':'5f9635cf-f6c0-2fae-8f1a-0d9d22336238','catalog':cat,'quantity':1}
    steps +=[s(q,'request',action='shop-quote',args=args,retry_busy=True),s(n,'request',action='shop-buy',args=dict(args,token={'$ref':q+'.response.detail.trade.Token'}),operation=ops[n],retry_busy=True)]
steps +=[menu('inventoryBelt','inventory'),ui('selectBelt','item:'+belt,'Пояс артефактов'),ui('equipBelt','action:Equip','Надеть / закрепить',True),s('beltEquipped','snapshot'),s('beltInventoryView','capture'),ui('unequipBelt','action:Unequip','Снять',True),s('beltUnequipped','snapshot'),menu('closeBeltInventory','close')]
for n,(x,z)in enumerate([(9,-8),(9,-16),(35,-25),(60,-25),(85,-25),(100,-25)]):steps.append(s('toRange'+str(n),'move',x=x,z=z,tolerance=.3))
steps +=[
 menu('inventoryP9','inventory'),ui('selectP9','item:3c19f67b-06d7-0fd1-acef-e2711641f026','Пистолет P9'),ui('takeP9','action:TakeInHands','Взять в руки',True),menu('closeP9Inventory','close'),
 s('p9Ready','snapshot',expect={'life':0,'shots':0,'weapon_template':33,'weapon_bolt':2,'weapon_chamber':1,'p9_projection.owner_ready':True}),s('carry101','capture'),
 s('keyboardReadyGate','snapshot',wait_signal={'name':'keyboard-ready','seconds':150}),s('keyboardAim','manual',seconds=25,timeout=30),s('ownerP9Ads101','capture',expect={'p9_projection.aiming':True,'owner_aim_projection.camera_forward.y':{'$gte':.4}}),
 s('keyboardLower','manual',seconds=6,timeout=15),s('lowered101','snapshot',expect={'p9_projection.aiming':False}),s('reloadReadyGate','snapshot',wait_signal={'name':'reload-ready','seconds':150}),s('keyboardLoadAndReload','manual',seconds=29,timeout=30),
 s('reloaded101','snapshot',expect={'last_weapon_result':1,'weapon_template':33,'weapon_bolt':2,'weapon_chamber':1,'shots':0}),s('reloadedView101','capture'),
 menu('inventoryK1','inventory'),ui('selectK1','item:704b0216-04c5-40f0-8445-3297c5cd75a8','Карабин К-1'),ui('restoreK1','action:TakeInHands','Взять в руки',True),menu('closeFinalInventory','close'),
 s('final','snapshot',expect={'life':0,'shots':0,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2,'p9_projection.owner_ready':False}),s('finalView101','capture')]
p=D/'route.json';p.write_text(json.dumps({'purpose':'devgame-s3-qa-v1','route_id':routeId,'steps':steps},ensure_ascii=False,indent=2)+'\n');p.chmod(0o600)
(D/'PLAN.json').write_text(json.dumps({'status':'PREPARED_NOT_EXECUTED','actorOrdinal':1,'steps':len(steps),'operations':ops,'newBeltUid':belt,'purchases':{'ArtifactBelt':1,'Ammo9x19':1},'newShots':0,'newFoundActivationResetRefund':False,'temporaryGameAimBinding':'L; exact previous control bytes/absence restored by owned coordinator','fullS5Acceptance':False},indent=2)+'\n')
text=(R/'work/s5-completion/native100-p9-r11/run.py').read_text().replace('native100-p9-r11','native101-belt-p9-r1').replace('launcher-install100','launcher-install101').replace('qa-r41','qa-r42').replace('gameplay-probe100-shop-busy.py','gameplay-probe101.py')
(D/'run.py').write_text(text)
print('Prepared bounded native101 steps:',len(steps))
