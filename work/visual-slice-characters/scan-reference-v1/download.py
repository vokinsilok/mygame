"""Загрузка только явно разрешённых данных скана с закреплённого commit."""
from pathlib import Path
import subprocess,json,hashlib
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/scan-reference-v1')
sha='150b6c46ebb6a011b93ed2e0fee9b612df78281b'
files={'README.md':'upstream/README.md','Assets/InfiniteScan/License.txt':'upstream/License.txt','Assets/InfiniteScan/Head.fbx':'upstream/Head.fbx','Assets/InfiniteScan/Textures/bump-lowRes.png':'upstream/Textures/bump-lowRes.png','Assets/InfiniteScan/Textures/lambertian.jpg':'upstream/Textures/lambertian.jpg'}
records=[]
for src,dst in files.items():
 url=f'https://raw.githubusercontent.com/keijiro/InfiniteScan/{sha}/{src}';out=P/dst
 subprocess.run(['curl','--fail','--location','--silent','--show-error','--max-time','120','--output',str(out),url],check=True)
 data=out.read_bytes();records.append({'upstream_path':src,'local_path':dst,'url':url,'bytes':len(data),'sha256':hashlib.sha256(data).hexdigest(),'git_blob_sha1':hashlib.sha1(b'blob '+str(len(data)).encode()+b'\0'+data).hexdigest()})
(P/'download-record.json').write_text(json.dumps({'repository':'https://github.com/keijiro/InfiniteScan','commit':sha,'files':records},indent=2))
print(json.dumps(records,indent=2))
