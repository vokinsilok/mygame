"""Reuse принятого ObservedNative startup30/runtime12 поверх неизменного bounded SDK."""
from pathlib import Path
from types import SimpleNamespace
import ast,hashlib,json,time
R=Path('/Users/vokinsilok/DevGame')
SOURCE=R/'work/s3-t3-repairkit46-staged/repairkit46.py'
SOURCE_SHA='a31e6f0e1cad02520235680d1138d3e20afccb41adbc5da5c4acc1c2891ff488'
def bind(native, observer=None):
    assert hashlib.sha256(SOURCE.read_bytes()).hexdigest()==SOURCE_SHA
    node=next(v for v in ast.walk(ast.parse(SOURCE.read_text())) if isinstance(v,ast.ClassDef) and v.name=='ObservedNative')
    def need(ok,code):
        if not ok:raise ValueError(code)
    def note(client,kind,**fields):
        client.metrics['startup_policy_source_sha256']=SOURCE_SHA
        if kind=='first-valid-response':client.metrics['startup_first_valid_response_seconds']=fields['startup_seconds']
        if observer is not None:observer(client,kind,**fields)
    # Только base SDK меняется: workers1/cleanup5 остаются исходной реализацией native.
    scope={'e':SimpleNamespace(GuardedNative=native.NativeClient),'n':native,'need':need,'json':json,'time':time,'note':note}
    exec(compile(ast.Module(body=[node],type_ignores=[]),str(SOURCE),'exec'),scope)
    return scope['ObservedNative']
