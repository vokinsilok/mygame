"""One existing owner; only earlier captures of two ordinary knife misses, then restore equipment."""
from pathlib import Path
import hashlib,json,os,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native99-knife-motion-r2';D.mkdir(mode=0o700,exist_ok=False)
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
basePath=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native99-knife-carry-miss-restore-conservation50-motion-frame-open.json'
assert H(basePath)=='388b6a5c680ac594b8e1933ad226369b5e553f902a29e7fbc9d0d7fdd068cebe'
base=json.loads(basePath.read_text())['current'][1]['snapshot'];knife=next(i['uid']for i in base['items']if i['template']=='Knife');k1=next(i['uid']for i in base['items']if i['template']=='Rifle')
I=R/'work/s5-completion/launcher-install99/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r40'
routeId='s5_v99_owner1_motion_r2';run='8c4c2a9ba40d4535a934201492d8239e'
def ui(id,name,label,ack=False):return {'id':id,'kind':'ui-button','button_name':name,'label':label,'expect_ack':ack,'timeout':25}
def menu(id,value):return {'id':id,'kind':'menu','menu':value,'timeout':10}
def snap(id,expect):return {'id':id,'kind':'snapshot','timeout':15,'expect':expect}
def capture(id):return {'id':id,'kind':'capture','timeout':20}
def wait(id,seconds):return {'id':id,'kind':'wait','seconds':seconds,'timeout':5}
miss=[]
def strike(id):
    operation=str(uuid.uuid5(uuid.UUID(run),'native:1:'+routeId+':'+id));miss.append(operation)
    return {'id':id,'kind':'item-action','action':'Melee','operation':operation,'timeout':15,
        'expect':{'response.owner_intent_submitted':True,'response.ack_observed':False}}
steps=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},menu('closeMenus','close'),menu('inventory','inventory'),ui('selectKnife','item:'+knife,'Нож'),ui('unsheathKnife','action:Unequip','Снять',True),ui('takeKnife','action:TakeInHands','Взять в руки',True),menu('closeInventory','close'),wait('carrySettle',.6),snap('before',{'life':0,'money':22827,'shots':0,'knife_projection.visible':True}),capture('carryView'),strike('firstMiss'),capture('firstEarlyView'),wait('cooldown',1.0),strike('secondMiss'),capture('secondEarlyView'),wait('recover',.8),capture('recoveredView'),menu('restoreInventory','inventory'),ui('selectK1','item:'+k1,'Карабин К-1'),ui('restoreK1','action:TakeInHands','Взять в руки',True),ui('selectKnifeForSheath','item:'+knife,'Нож'),ui('sheathKnife','action:Equip','Надеть / закрепить',True),menu('closeRestoredInventory','close'),snap('final',{'life':0,'money':22827,'shots':0,'weapon_template':1,'knife_projection.visible':False,'melee_motion.style':0}),capture('finalView')]
def save(path,value):
    fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'w')as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
save(D/'route.json',{'purpose':'devgame-s3-qa-v1','route_id':routeId,'steps':steps})
result={'status':'NATIVE99_OWNER_MOTION_CONTINUATION_NOT_YET_PROVEN','finished':False,'baselineSha256':H(basePath),
    'uiReceiptSteps':['unsheathKnife','takeKnife','restoreK1','sheathKnife'],'missOperations':miss,'newShotsPurchasesOrNutritionUse':False}
with (D/'client.log').open('x')as log:
    child=subprocess.Popen(['python3',str(R/'work/s5-completion/gameplay-probe99.py'),'--run','t4-world-migration-r1','--ordinal','1','--client',install['entrypoint'],'--route',str(D/'route.json'),'--seconds','240'],cwd=R,stdout=log,stderr=subprocess.STDOUT)
    print('NATIVE99_ONE_OWNER_MOTION_STARTED '+str(child.pid),flush=True)
    try:code=child.wait(timeout=270)
    except subprocess.TimeoutExpired:
        child.send_signal(signal.SIGINT)
        try:code=child.wait(timeout=45)
        except subprocess.TimeoutExpired:child.kill();code=child.wait(timeout=10)
result['processExitCode']=code
for line in (D/'client.log').read_text(errors='replace').splitlines():
    if line.startswith('S4 native evidence: '):
        n=Path(line.split(': ',1)[1]);assert n.parent==R/'work/s3-t3-stand/stands/t4-world-migration-r1/private'
        summary=json.loads((n/'summary.json').read_text());result['directory']=str(n);result['summarySha256']=H(n/'summary.json')
        result['finished']=code==0 and summary['route_complete']and all(s['passed']for s in summary['steps'])and summary['client']['lease_cleanup_confirmed']and summary['client']['native_exit_code']==0
        result['steps']=len(summary['steps'])
save(D/'RESULT.json',result);print(json.dumps({k:v for k,v in result.items()if k not in ['directory','uiReceiptSteps','missOperations']}),flush=True)
raise SystemExit(0 if result['finished']else 1)
