"""Powered by Poly Haven. Однократные offline CC0-карты; API не входит в игру."""
import subprocess,json,time,hashlib
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1/vendor')
UA='DevGame-Realism-Env001-OfflineAuthoring/1.0'
records=[]
for asset in ['plastered_wall_02','worn_plaster_wall','concrete_wall_004','wood_planks_grey','rusty_metal_02','brown_mud_leaves_01']:
    info=json.loads((ROOT/asset/'files.json').read_text()); meta=json.loads((ROOT/asset/'metadata.json').read_text())
    record={'id':asset,'page':'https://polyhaven.com/a/'+asset,'authors':meta['authors'],'license':'CC0-1.0','dimensions_mm':meta['dimensions'],'maps':{}}
    for channel in ['Diffuse','nor_gl','Rough','AO','Displacement']:
        kind='jpg' if channel in ['Diffuse','Rough','AO'] else ('exr' if 'exr' in info[channel]['2k'] else 'jpg')
        entry=info[channel]['2k'][kind];url=entry['url'];target=ROOT/asset/url.rsplit('/',1)[1]
        if not target.exists():subprocess.run(['curl','--fail','--location','--silent','--show-error','--max-time','120','--retry','1','--user-agent',UA,url,'--output',str(target)],check=True)
        data=target.read_bytes(); actual=hashlib.md5(data).hexdigest()
        if actual!=entry['md5']:raise ValueError('VENDOR_MD5_MISMATCH '+str(target))
        record['maps'][channel]={'url':url,'file':str(target.relative_to(ROOT.parent)),'vendor_md5':entry['md5'],'sha256':hashlib.sha256(data).hexdigest(),'bytes':len(data),'format':kind,'resolution':'2k','verified_vendor_md5':True}
        print(asset,channel,len(data),flush=True);time.sleep(.3)
    records.append(record)
(ROOT/'resource-provenance.json').write_text(json.dumps({'credit':'Powered by Poly Haven — offline authoring sources, no live API in runtime','user_agent':UA,'policy':'sequential requests, bounded timeouts; max1retry; no numeric rate limit in current ToS, acceptable-use respected','resources':records},indent=2,ensure_ascii=False)+'\n')
