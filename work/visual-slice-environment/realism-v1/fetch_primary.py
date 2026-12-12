"""Ограниченное offline-получение первичных источников с TLS и явным UA."""
import subprocess,json,hashlib,time
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1/vendor')
UA='DevGame-Realism-Env001-OfflineAuthoring/1.0'
def fetch(url,path):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    if not path.exists():subprocess.run(['curl','--fail','--location','--silent','--show-error','--max-time','60','--retry','1','--user-agent',UA,url,'--output',str(path)],check=True)
    return path.read_bytes()
for url,name in [('https://polyhaven.com/license','licenses/PolyHaven-license-2026-10-22.html'),('https://polyhaven.com/our-api','licenses/PolyHaven-our-api-2026-10-22.html'),('https://creativecommons.org/publicdomain/zero/1.0/legalcode.en','licenses/CC0-1.0-legalcode-2026-10-22.html')]:
    data=fetch(url,ROOT/name);print(name,len(data),hashlib.sha256(data).hexdigest());time.sleep(.4)
data=fetch('https://api.polyhaven.com/assets?t=textures',ROOT/'textures-catalog.json')
assets=json.loads(data)
for key,val in assets.items():
    if any(t in key for t in ['plaster','concrete_wall','wood_plank','painted_wood','rusty_metal','brown_mud']): print(key, val.get('name'),val.get('dimensions'),val.get('authors'))
