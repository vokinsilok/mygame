import concurrent.futures, hashlib, json, pathlib, subprocess, datetime
base=pathlib.Path(__file__).resolve().parents[1]
data=json.loads((base/'provenance/fir_sapling_medium-files.json').read_bytes())
blend=data['blend']['2k']['blend']
entries=[('original/fir_sapling_medium_2k.blend',blend)]
entries.extend(('original/'+name,meta) for name,meta in blend['include'].items())
for key in ['branches_ao','twigs_ao']:
 entry=data[key]['2k']['png']; entries.append(('original/textures/'+entry['url'].split('/')[-1],entry))
def acquire(item):
 rel,meta=item; dest=base/rel; dest.parent.mkdir(parents=True,exist_ok=True)
 subprocess.run(['curl','--fail','--silent','--show-error','--location','--retry','2','--max-time','180',meta['url'],'--output',str(dest)],check=True)
 b=dest.read_bytes()
 assert len(b)==meta['size'],(rel,len(b),meta['size'])
 assert hashlib.md5(b).hexdigest()==meta['md5'],rel
 return dict(path=rel,url=meta['url'],bytes=len(b),md5=meta['md5'],sha256=hashlib.sha256(b).hexdigest())
with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
 result=list(pool.map(acquire,entries))
(base/'provenance/DOWNLOADS.json').write_text(json.dumps(dict(retrievedAt=datetime.datetime.now(datetime.timezone.utc).isoformat(),files=result),indent=2)+'\n')
for u,name in [('https://polyhaven.com/a/fir_sapling_medium','asset-page.html'),('https://polyhaven.com/license','polyhaven-license.html'),('https://creativecommons.org/publicdomain/zero/1.0/legalcode.txt','CC0-1.0.txt')]:
 subprocess.run(['curl','--fail','--silent','--show-error','--location','--max-time','60',u,'--output',str(base/'provenance'/name)],check=True)
print('ACQUIRED',len(result),sum(x['bytes'] for x in result))
