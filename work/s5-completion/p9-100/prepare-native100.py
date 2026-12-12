"""One existing actor; ordinary trader purchases and four controlled misses. Prepare only."""
from pathlib import Path
import hashlib,json,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native100-p9-r1';assert not D.exists();D.mkdir(mode=0o700)
run=uuid.UUID('8c4c2a9ba40d4535a934201492d8239e');routeId='s5_v100_p9_purchase_load_fire_r1'
ops={key:str(uuid.uuid5(run,'native:1:'+routeId+':'+key))for key in ['buyP9','buyMags','buyAmmo','reload1','reload2','open','close1','close2','shot1','shot2','shot3','shot4','load1','load2','load3','load4']}
def uid(parent,role):return str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+parent+':'+role).encode()).digest()[:16]))
pistol=uid(ops['buyP9'],'s3-npc:P9:0');mags=[uid(ops['buyMags'],'s3-npc:P9Magazine:'+str(i))for i in range(2)]
def row(id,kind,**x):return dict(id=id,kind=kind,timeout=25,**x)
def snap(id,**x):return row(id,'snapshot',expect=x)
def menu(id,name):return row(id,'menu',menu=name)
def capture(id):return row(id,'capture')
def wait(id,seconds):return row(id,'wait',seconds=seconds)
def ui(id,name,label,ack=False):return row(id,'ui-button',button_name=name,label=label,expect_ack=ack)
def weapon(id,action,delta=0,expect=None,operation=None,aim=None):
 p=row(id,'weapon-action',action=action,operation=operation or ops.get(id)or str(uuid.uuid5(run,'native:1:'+routeId+':'+id)),owner_nv_commit=True,expect_shots_delta=delta)
 if expect:p['expect']=expect
 if aim:p['aim']=aim
 return p
trader='5f9635cf-f6c0-2fae-8f1a-0d9d22336238'
steps=[row('continue','arrival',choice=0),menu('closeMenus','close'),snap('before',life=0,money=22827,shots=0,weapon_template=1),row('approachRoad','move',x=50,z=-25,tolerance=.4),row('approachTrader','move',x=-1,z=8,tolerance=.3),capture('atTrader')]
for id,catalog,quantity in [('buyP9','P9',1),('buyMags','P9Magazine',2),('buyAmmo','Ammo9x19',4)]:
 quote='quote'+id[3:];args={'trader':trader,'catalog':catalog,'quantity':quantity}
 steps +=[row(quote,'request',action='shop-quote',args=args),row(id,'request',action='shop-buy',args=dict(args,token={'$ref':quote+'.response.detail.trade.Token'}),operation=ops[id])]
steps +=[row('returnRoad','move',x=50,z=-25,tolerance=.4),row('returnRange','move',x=100,z=-25,tolerance=.3),menu('openInventory','inventory'),ui('selectP9','item:'+pistol,'Пистолет P9'),ui('takeP9','action:TakeInHands','Взять в руки',True),menu('closeInventory','close'),wait('carrySettle',.6),snap('p9Empty',weapon_template=33,weapon_bolt=1,weapon_chamber=1,**{'p9_projection.owner_ready':True}),capture('ownerP9Carry'),weapon('load1','LoadSpareRound'),weapon('load2','LoadSpareRound'),weapon('reload1','ReloadMagazine'),weapon('open','OpenBolt'),weapon('close1','CloseBolt',expect={'weapon_bolt':1,'weapon_chamber':2}),weapon('aim','AimWeapon',expect={'p9_projection.aiming':True}),wait('adsSettle',.3),capture('ownerP9Ads'),weapon('lower','LowerWeapon')]
# Four misses aim upward into empty sky, independent of observer placement. No other character is a target.
aim={'x':0,'y':.8,'z':-.6}
steps +=[weapon('shot1','Fire',1,{'shots':1,'weapon_bolt':1},aim=aim),weapon('replayShot1','Fire',0,{'shots':1,'response.result':1,'response.new_timer_observed':False},operation=ops['shot1'],aim=aim),weapon('shot2','Fire',1,{'shots':2,'weapon_bolt':2,'weapon_chamber':1},aim=aim),capture('ownerP9SlideOpen'),weapon('load3','LoadSpareRound'),weapon('load4','LoadSpareRound'),weapon('reload2','ReloadMagazine'),weapon('close2','CloseBolt',expect={'weapon_bolt':1,'weapon_chamber':2}),weapon('shot3','Fire',1,{'shots':3},aim=aim),weapon('shot4','Fire',1,{'shots':4,'weapon_bolt':2,'weapon_chamber':1},aim=aim),snap('finalHeldP9',life=0,shots=4,weapon_template=33,**{'p9_projection.owner_ready':True}),capture('ownerP9Final')]
(D/'route.json').write_text(json.dumps({'purpose':'devgame-s3-qa-v1','route_id':routeId,'steps':steps},ensure_ascii=False,indent=2)+'\n');(D/'PLAN.json').write_text(json.dumps({'status':'PREPARED_NOT_EXECUTED','actorOrdinal':1,'operations':ops,'p9Uid':pistol,'magazineUids':mags,'newPurchaseQuantities':{'P9':1,'P9Magazine':2,'Ammo9x19':4},'maximumNewMissShots':4,'existingCharactersTargeted':False,'dataResetOrRefund':False,'restoreEquipmentAfterShortDetachedObserver':True,'steps':len(steps)},indent=2)+'\n')
s='''from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native100-p9-r1';i=json.loads((R/'work/s5-completion/launcher-install100/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r41'
with (D/'native.log').open('x')as out:p=subprocess.run(['python3',str(R/'work/s5-completion/gameplay-probe100.py'),'--run','t4-world-migration-r1','--ordinal','1','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','600'],cwd=R,stdout=out,stderr=subprocess.STDOUT)
print('NATIVE100_EXIT '+str(p.returncode),flush=True);raise SystemExit(p.returncode)
''';(D/'run.py').write_text(s);print(json.dumps({'status':'PREPARED_NOT_EXECUTED','steps':len(steps),'p9Uid':pistol}))
