"""Powered by Poly Haven: offline-загрузка отобранных CC0-материалов.

Условия API сохранены до первой загрузки. Не часть runtime; запросы
последовательные, с паузой, bounded timeout/retry и своим User-Agent.
"""
import subprocess,json,time,hashlib
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1/vendor')
UA='DevGame-Realism-Env001-OfflineAuthoring/1.0'
def fetch(url,path):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    if not path.exists():subprocess.run(['curl','--fail','--location','--silent','--show-error','--max-time','90','--retry','1','--user-agent',UA,url,'--output',str(path)],check=True)
    return path.read_bytes()
assets=json.loads((ROOT/'textures-catalog.json').read_text())
ids=['plastered_wall_02','worn_plaster_wall','concrete_wall_004','wood_planks_grey','rusty_metal_02','brown_mud_leaves_01']
for id in ids:
    d=ROOT/id;d.mkdir(exist_ok=True);(d/'metadata.json').write_text(json.dumps(assets[id],indent=2))
    fetch(assets[id]['thumbnail_url'].replace('width=256','width=512').replace('height=256','height=512'),d/'preview.webp')
    info=json.loads(fetch('https://api.polyhaven.com/files/'+id,d/'files.json'))
    print(id,list(info))
    time.sleep(.5)
