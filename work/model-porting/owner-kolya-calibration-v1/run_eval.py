import pathlib,subprocess,sys,json
base=pathlib.Path('/Users/vokinsilok/DevGame/work/model-porting/owner-kolya-calibration-v1')
code=pathlib.Path(sys.argv[1]).read_text()
r=subprocess.run(['/Users/vokinsilok/.unity/bin/unity','command','eval',code,'--project-path','/Users/vokinsilok/DevGame/apps/unity/DevGame','--timeout','60','--json'],capture_output=True,text=True,timeout=90)
(base/(sys.argv[2]+'.json')).write_text(r.stdout)
try:
 x=json.loads(r.stdout); print(json.dumps(x.get('data',{}).get('result',x),ensure_ascii=False)[:10000])
except Exception: print(r.stdout[:3000],r.stderr[:500])
