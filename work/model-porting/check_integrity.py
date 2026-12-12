import pathlib,json,hashlib
root=pathlib.Path('/Users/vokinsilok/DevGame'); out=root/'work/model-porting/owner-kolya-rig-v1'
baseline=json.loads((out/'baseline.json').read_text())['files']
diff=[]
for rel,sha in baseline.items():
 p=root/rel
 actual=hashlib.sha256(p.read_bytes()).hexdigest() if p.exists() else None
 if actual!=sha:diff.append({'path':rel,'before':sha,'after':actual})
result={'protectedFileCount':len(baseline),'changed':diff}
(out/'integrity.json').write_text(json.dumps(result,indent=2));print(result)
