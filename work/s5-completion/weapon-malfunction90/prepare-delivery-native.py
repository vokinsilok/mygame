from pathlib import Path
import hashlib,json,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def write(p,s):
 assert not p.exists();p.parent.mkdir(parents=True,exist_ok=True);p.write_text(s)
I=R/'work/s5-completion/launcher-install90';I.mkdir(exist_ok=False)
for name in ['Program.cs','LauncherInstall89.csproj']:
 s=(R/'work/s5-completion/launcher-install89'/name).read_text().replace('launcher37','launcher38').replace('launcher-install89','launcher-install90').replace('local-release31','local-release32').replace('qa-r31','qa-r32')
 write(I/name.replace('89','90'),s)
s=(R/'work/s5-completion/verify-install89.py').read_text().replace('89','90').replace('qa-r31','qa-r32').replace('two-client-fists-guards-replay','one-client-weapon-malfunction-clear-replay');write(R/'work/s5-completion/verify-install90.py',s)
account=json.loads((D/'READER8-QUALIFIED.json').read_text())['characters'][1]['account_id'];run=uuid.UUID('8c4c2a9ba40d4535a934201492d8239e')
op=lambda n:str(uuid.uuid5(run,'native:1:s5_v90_malfunction:'+n))
ops=[op('k1-fault'),op('m700-fault')];write(D/'OPERATIONS.json',json.dumps({'account':account,'k1Fault':ops[0],'m700Fault':ops[1],'clearCancelled':op('clear-cancelled'),'clearCompleted':op('clear-completed')},indent=2)+'\n')
s=(R/'work/s4-integration/run-s5-world89.py').read_text()
for a,b in [('candidate-89-s5-world','candidate-90-s5-world'),('local-release31','local-release32'),("==89","==90"),("'candidate':89","'candidate':90"),('==207','==208'),('LinuxARM64r72','LinuxARM64r73'),('common37','common38'),('COMMON37','COMMON38'),('active-integration87/PROTOCOL-BINARIES.json','active-integration90/PROTOCOL-BINARIES.json'),('PROTOCOL207','PROTOCOL208'),('8c60a09d236ccbf48c4f06f620cd3c32ded00dd6d8e082e7fe1d0dceda5077b6','BIND_AFTER_COHERENT90_FINISH'),('37755551fe080f589f2b9f09d45a450d2d01e95c60e47c65583b6af48b5e62fe',H(R/'work/s5-completion/common38/BUNDLE.json')),('d0aba3ea114a93d302aa9edc3264722664dd774c1fba1c6680ac3d409e641150',H(R/'work/s5-completion/active-integration90/PROTOCOL-BINARIES.json'))]:
 assert a in s,a;s=s.replace(a,b)
a='def __init__(self,values,ack_fault=None,trace_operation=None):';assert s.count(a)==1;s=s.replace(a,'def __init__(self,values,ack_fault=None,trace_operation=None,malfunction=None):')
a='self.trace_operation=trace_operation';assert s.count(a)==1;s=s.replace(a,a+';self.malfunction=malfunction')
a='  fault_args=[]';assert s.count(a)==1;s=s.replace(a,a+'''\n  if self.malfunction:
   account,operations=self.malfunction
   env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S5_QA_WEAPON_MALFUNCTION='1',DEVGAME_S5_QA_MALFUNCTION_ACTOR=account,DEVGAME_S5_QA_MALFUNCTION_OPERATIONS=','.join(operations))
   fault_args+=['--s5-qa-weapon-malfunction',','.join(operations)]''')
s=s.replace("fault_args=['--s4-t4-ack-fault-operation'","fault_args+=['--s4-t4-ack-fault-operation'")
a=" parser.add_argument('--defer-world'";assert s.count(a)==1;s=s.replace(a," parser.add_argument('--malfunction-case',action='store_true',help='Two pinned Fire operations of one owned local QA actor only; controlled fault, not sampled probability proof')\n"+a)
a='  route=Route(values,ack_fault,trace_operation);';assert s.count(a)==1;s=s.replace(a,"  rec.require(not args.malfunction_case or ack_fault is None,'S5_SEPARATE_FAULT_CASES')\n  malfunction=("+repr(account)+','+repr(ops)+") if args.malfunction_case else None\n  route=Route(values,ack_fault,trace_operation,malfunction);")
write(R/'work/s4-integration/run-s5-world90.py',s)
print('DELIVERY_NATIVE_PREPARED_RUNNER_UNBOUND_UNTIL_FINISH90')
