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
cleanup=module('bounded_lease_confirmation',ROOT/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py')
need(sha(ROOT/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py')=='9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b','PINNED_BOUNDED_LEASE_CONFIRMATION')
n.NativeClient.stop=cleanup.NativeClient.stop
node=next(v for v in ast.walk(ast.parse(source.read_text())) if isinstance(v,ast.ClassDef) and v.name=='ObservedNative')
namespace={'e':e,'n':n,'need':need,'json':json,'time':time,'note':lambda *a,**k:None}
exec(compile(ast.Module(body=[node],type_ignores=[]),str(source),'exec'),namespace)
n.NativeClient=namespace['ObservedNative']
# All original CLI/route/command/identity/cleanup checks remain in native.main/run.
original_expectations=n.expectations
def bounded_expectations(sample,step):
    ranges={k:v for k,v in step.get('expect',{}).items() if isinstance(v,dict) and set(v)=={'$gte','$lte'}}
    clean=dict(step);clean['expect']={k:v for k,v in step.get('expect',{}).items() if k not in ranges}
    original_expectations(sample,clean)
    for path,bounds in ranges.items():
        try:value=n.select_path(sample,path)
        except ValueError:raise ValueError('EXPECT_PATH_MISSING') from None
        low,high=bounds['$gte'],bounds['$lte']
        need(all(type(v) in (int,float) and __import__('math').isfinite(v) for v in (value,low,high)) and low<=high,'EXPECT_NUMERIC_TYPE')
        need(low<=value<=high,'EXPECT_NUMERIC_BOUND')
n.expectations=bounded_expectations
raise SystemExit(n.main())
