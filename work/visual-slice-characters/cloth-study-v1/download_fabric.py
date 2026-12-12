from pathlib import Path
import json,subprocess,hashlib,time
p=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/cloth-study-v1');v=p/'vendor';files=json.loads((v/'denim_fabric_05-files.json').read_text());info=json.loads((v/'denim_fabric_05-info.json').read_text());rows=[]
for ch,fmt in [('Diffuse','jpg'),('nor_gl','exr'),('Rough','jpg'),('AO','jpg')]:
 row=files[ch]['2k'][fmt];url=row['url'];assert url.startswith('https://dl.polyhaven.org/file/ph-assets/Textures/');target=v/url.rsplit('/',1)[1]
 subprocess.run(['curl','--fail','--location','--silent','--show-error','--retry','1','--max-time','60','--user-agent','DevGame-ClothStudy001-OfflineAuthoring/1.0','--output',str(target),url],check=True)
 data=target.read_bytes();assert hashlib.md5(data).hexdigest()==row['md5'];rows.append({'channel':ch,'format':fmt,'url':url,'file':target.relative_to(p).as_posix(),'bytes':len(data),'vendor_md5':row['md5'],'sha256':hashlib.sha256(data).hexdigest(),'verified_vendor_md5':True});time.sleep(.7)
result={'id':'denim_fabric_05','page':'https://polyhaven.com/a/denim_fabric_05','authors':info['authors'],'license':'CC0-1.0','physical_tile_m':[a/1000 for a in info['dimensions']],'maps':rows,'user_agent':'DevGame-ClothStudy001-OfflineAuthoring/1.0','policy':'Последовательные offline-запросы,timeout≤60s/max1retry,пауза0.7s; runtimeAPI нет. Первичные license/API-ToS сохранены до API-загрузки.','tls_note':'Python3.14 urllib не нашёл системный CA; использован системный curl с обычной проверкой TLS, проверка сертификатов не отключалась.'}
(v/'fabric-provenance.json').write_text(json.dumps(result,indent=2,ensure_ascii=False)+'\n');print('FABRIC_4_MAPS_VERIFIED')
