from pathlib import Path
import json,hashlib,math
from collections import Counter
from PIL import Image,ImageChops,ImageOps
R=Path('/Users/vokinsilok/DevGame');P=R/'assets-source/visual-slice/characters/cloth-study-v1';W=R/'work/visual-slice-characters/cloth-study-v1'
v=[];u=[];n=[];faces=[]
for line_no,line in enumerate((P/'export/CLOTH-STUDY-001-visual-fail.obj').read_text().splitlines(),1):
 s=line.split()
 if not s:continue
 if s[0]=='v':v.append(tuple(map(float,s[1:])))
 elif s[0]=='vt':u.append(tuple(map(float,s[1:])))
 elif s[0]=='vn':n.append(tuple(map(float,s[1:])))
 elif s[0]=='f':faces.append((line_no,[tuple(int(x)-1 for x in y.split('/')) for y in s[1:]]))
assert all(math.isfinite(x) for rows in [v,u,n] for row in rows for x in row)
def minus(a,b):return [x-y for x,y in zip(a,b)]
zero_area=[];zero_uv=[];areas=[];dets=[];edges=Counter()
for line,ids in faces:
 assert len(ids)==3 and all(0<=a<len(v) and 0<=b<len(u) and 0<=c<len(n) for a,b,c in ids)
 a,b,c=[v[i[0]] for i in ids];p=minus(b,a);q=minus(c,a);cross=[p[1]*q[2]-p[2]*q[1],p[2]*q[0]-p[0]*q[2],p[0]*q[1]-p[1]*q[0]];area=math.sqrt(sum(x*x for x in cross))/2
 t=[u[i[1]] for i in ids];p=minus(t[1],t[0]);q=minus(t[2],t[0]);det=p[0]*q[1]-p[1]*q[0];areas.append(area);dets.append(abs(det))
 if area<1e-12:zero_area.append(line)
 if abs(det)<1e-12:zero_uv.append(line)
 for j in range(3):edges[tuple(sorted([ids[j][0],ids[(j+1)%3][0]]))]+=1
reg=json.loads((P/'materials.json').read_text());mat=next(iter(reg.values()));decoded=[]
for channel,path in mat['maps'].items():
 im=Image.open(P/path);im.load();decoded.append({'channel':channel,'path':path,'size':list(im.size),'mode':im.mode})
pack=Image.open(P/mat['maps']['MetallicSmoothness']).convert('RGBA');rough=Image.open(P/mat['maps']['Roughness']).convert('L');error=ImageChops.difference(pack.getchannel('A'),ImageOps.invert(rough));assert error.getextrema()[1]==0 and pack.getchannel('R').getextrema()==(0,0)
base=R/'assets-source/visual-slice/characters/realism-v1-r3';m=json.loads((base/'manifest-sha256.json').read_text());bad=[rel for rel,sha in m.items() if hashlib.sha256((base/rel).read_bytes()).hexdigest()!=sha];assert not bad
normal_lengths=[math.sqrt(sum(x*x for x in row)) for row in n];bounds=[[min(row[i] for row in v) for i in range(3)],[max(row[i] for row in v) for i in range(3)]]
report={'technical_status':'observations-complete','visual_result':'fail','for_unity_production':False,'vertices':len(v),'uvs':len(u),'normals':len(n),'triangles':len(faces),'export_budget_triangles':25000,'within_study_budget':len(faces)<=25000,'bounds_m':bounds,'dimensions_m':[bounds[1][i]-bounds[0][i] for i in range(3)],'min_triangle_area_m2':min(areas),'zero_area_triangle_lines':zero_area,'min_abs_det_uv':min(dets),'zero_uv_triangle_lines':zero_uv,'boundary_or_nonmanifold_edges':sum(count!=2 for count in edges.values()),'normal_length_range':[min(normal_lengths),max(normal_lengths)],'decoded_maps':decoded,'packed_pixels_checked':pack.width*pack.height,'R_metallic':0,'max_smoothness_inverse_roughness_byte_error':error.getextrema()[1],'frozen_r3':{'files':len(m),'changed':bad,'manifest_sha256':hashlib.sha256((base/'manifest-sha256.json').read_bytes()).hexdigest()},'limits':['Нулевые UV/area перечисляются как наблюдения, не исправляются новой художественной итерацией.','Техническая читаемость файла и корректный packing не означают пригодную форму ткани.','FBX экспортирован, фактический reimport выполнен для OBJ. Unity/GUI не запускались.']}
(W/'technical-validation.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print(json.dumps({k:report[k] for k in ['visual_result','triangles','bounds_m','min_abs_det_uv','zero_area_triangle_lines','zero_uv_triangle_lines','boundary_or_nonmanifold_edges','frozen_r3']},ensure_ascii=False))
