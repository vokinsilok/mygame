"""Run unchanged gameplay-probe CLI with the accepted external startup30/runtime12 class."""
from pathlib import Path
import ast,hashlib,importlib.util,json,time,sys
ROOT=Path('/Users/vokinsilok/DevGame')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def need(ok,code):
 if not ok:raise ValueError(code)
def module(name,path):
 spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
source=ROOT/'work/s3-t3-repairkit46-staged/repairkit46.py'
need(sha(source)=='a31e6f0e1cad02520235680d1138d3e20afccb41adbc5da5c4acc1c2891ff488','ACCEPTED_BOOTSTRAP_CLASS_SOURCE')
need(sha(ROOT/'tools/s3/gameplay-probe.py')=='d616f3a89fe146f55283eaadf6d6acba74dde75ba2ae685975ff7735873ec2fd','UNCHANGED_NATIVE_SDK')
e=module('return0_existing_economy',ROOT/'tools/s3/economic-route.py');n=e.native
node=next(v for v in ast.walk(ast.parse(source.read_text())) if isinstance(v,ast.ClassDef) and v.name=='ObservedNative')
namespace={'e':e,'n':n,'need':need,'json':json,'time':time,'note':lambda *a,**k:None}
exec(compile(ast.Module(body=[node],type_ignores=[]),str(source),'exec'),namespace)
n.NativeClient=namespace['ObservedNative']
# All original CLI/route/command/identity/cleanup checks remain in native.main/run.
raise SystemExit(n.main())
