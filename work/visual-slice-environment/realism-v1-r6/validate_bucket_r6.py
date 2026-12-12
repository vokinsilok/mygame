"""Авторская проверка нового экспортированного ведра: геометрия, UV, PBR, scope."""
from pathlib import Path
from collections import Counter,defaultdict
import json,hashlib,math
from PIL import Image,ImageOps,ImageChops
REPO=Path('/Users/vokinsilok/DevGame');P=REPO/'assets-source/visual-slice/environment/realism-v1-r6';OLD=REPO/'assets-source/visual-slice/environment/realism-v1-r5';W=REPO/'work/visual-slice-environment/realism-v1-r6'
vs=[];uvs=[];ns=[];faces=[];obj=mat=None
for line_no,line in enumerate((P/'export/r6/Bucket_32cm.obj').read_text().splitlines(),1):
 s=line.split()
 if not s:continue
 if s[0]=='v':vs.append(tuple(map(float,s[1:])))
 elif s[0]=='vt':uvs.append(tuple(map(float,s[1:])))
 elif s[0]=='vn':ns.append(tuple(map(float,s[1:])))
 elif s[0]=='o':obj=' '.join(s[1:])
 elif s[0]=='usemtl':mat=s[1]
 elif s[0]=='f':faces.append((obj,mat,[tuple(int(x)-1 for x in f.split('/')) for f in s[1:]],line_no))
assert all(math.isfinite(x) for group in [vs,uvs,ns] for v in group for x in v)
assert all(len(ids)==3 for _,_,ids,_ in faces)
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def cross(a,b):return(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def dot(a,b):return sum(x*y for x,y in zip(a,b))
min_area=1.;min_uv=1.;bad=[];stats=defaultdict(lambda:{'triangles':0,'min_abs_det_uv':1.,'min_area_m2':1.});edges=defaultdict(Counter)
for ob,mat,ids,line in faces:
 assert all(0<=a<len(vs) and 0<=b<len(uvs) and 0<=c<len(ns) for a,b,c in ids)
 a,b,c=[vs[f[0]] for f in ids];un=[uvs[f[1]] for f in ids];cr=cross(sub(b,a),sub(c,a));area=math.sqrt(dot(cr,cr))/2;d1=sub(un[1],un[0]);d2=sub(un[2],un[0]);det=d1[0]*d2[1]-d1[1]*d2[0];q=stats[ob];q['triangles']+=1;q['min_abs_det_uv']=min(q['min_abs_det_uv'],abs(det));q['min_area_m2']=min(q['min_area_m2'],area);min_area=min(min_area,area);min_uv=min(min_uv,abs(det))
 if area<1e-12 or abs(det)<1e-12:bad.append({'object':ob,'material':mat,'line':line,'area':area,'det_uv':det})
 for j in range(3):edges[ob][tuple(sorted([ids[j][0],ids[(j+1)%3][0]]))]+=1
assert not bad,bad
nonmanifold={ob:sum(n!=2 for n in counts.values()) for ob,counts in edges.items()};assert not any(nonmanifold.values()),nonmanifold
normal_lengths=[math.sqrt(dot(n,n)) for n in ns];assert max(abs(n-1) for n in normal_lengths)<1e-6
bounds={'min':[min(v[i] for v in vs) for i in range(3)],'max':[max(v[i] for v in vs) for i in range(3)]}
assert abs(bounds['min'][1]-.012)<1e-6
assert bounds['max'][1]<.575 and bounds['max'][0]-bounds['min'][0]<.36
reg=json.loads((P/'materials-r6.json').read_text());oldreg=json.loads((OLD/'materials-r2.json').read_text());assert all(reg[k]==v for k,v in oldreg.items())
assert set(reg)-set(oldreg)=={'Bucket_GalvanizedPaint_r6','Bucket_BareZinc_r6'}
used=set(mat for _,mat,_,_ in faces);assert used=={'Bucket_GalvanizedPaint_r6','Bucket_BareZinc_r6','Weathered_WindowTimber'}
for name in used:
 for rel in reg[name]['maps'].values():Image.open(P/rel).load()
main=reg['Bucket_GalvanizedPaint_r6'];packed=Image.open(P/main['maps']['MetallicSmoothness']).convert('RGBA');rough=Image.open(P/main['maps']['Roughness']).getchannel('R');delta=ImageChops.difference(packed.getchannel('A'),ImageOps.invert(rough));assert delta.getextrema()[1]<=1
assert packed.getchannel('G').getextrema()==packed.getchannel('B').getextrema()==(0,0)
norm=Image.open(P/main['maps']['Normal']).convert('RGB');normal_sample_lengths=[]
for y in range(0,norm.height,17):
 for x in range(0,norm.width,19):
  rgb=norm.getpixel((x,y));normal_sample_lengths.append(math.sqrt(sum((v/255*2-1)**2 for v in rgb)))
assert max(abs(n-1) for n in normal_sample_lengths)<.015
newmaps={rel:hashlib.sha256((P/rel).read_bytes()).hexdigest() for name in ['Bucket_GalvanizedPaint_r6','Bucket_BareZinc_r6'] for rel in reg[name]['maps'].values()}
for name in ['Facade_Window_3m.obj','Facade_Window_3m.mtl','Context_Ground.obj','Context_Ground.mtl']:assert(P/'export/r6'/name).read_bytes()==(OLD/'export/r5'/name).read_bytes()
oldmanifest=json.loads((OLD/'manifest-sha256.json').read_text());unchanged_inherited=[]
for rel,digest in oldmanifest['files'].items():
 if rel in {'HANDOFF.json','PASSPORT.md'}:continue
 assert hashlib.sha256((P/rel).read_bytes()).hexdigest()==digest,rel;unchanged_inherited.append(rel)
frozen={}
for d in ['realism-v1','realism-v1-r4','realism-v1-r5']:
 base=P.parent/d;m=json.loads((base/'manifest-sha256.json').read_text());diff=[rel for rel,sha in m['files'].items() if hashlib.sha256((base/rel).read_bytes()).hexdigest()!=sha];assert not diff;frozen[d]={'files':len(m['files']),'changed':diff}
report={'status':'passed','scope':'Новая геометрия ведра r6; прежний UV-pass r4 не присваивается ей. Авторская проверка, не независимый QA.','vertices':len(vs),'uvs':len(uvs),'normals':len(ns),'triangles':len(faces),'parts':len(stats),'bounds_m':bounds,'dimensions_m':[bounds['max'][i]-bounds['min'][i] for i in range(3)],'min_triangle_area_m2':min_area,'min_abs_det_uv':min_uv,'zero_or_microscopic_uv_triangles':bad,'nonmanifold_edges_per_part':nonmanifold,'mesh_normal_length_range':[min(normal_lengths),max(normal_lengths)],'per_object':dict(stats),'new_main_packed':{'pixels':packed.width*packed.height,'RA_scheme':'R spatial metallic; A=1−roughness; G/B0; linear','max_A_vs_inverse_rough_byte_error':delta.getextrema()[1],'R_range':packed.getchannel('R').getextrema(),'A_range':packed.getchannel('A').getextrema(),'normal_samples_checked':len(normal_sample_lengths),'normal_length_range': [min(normal_sample_lengths),max(normal_sample_lengths)]},'materials_used':sorted(used),'old_registry_fields_unchanged':True,'glass_standard_alpha':reg['Dusty_WindowGlass']['standard_alpha'],'new_map_sha256':newmaps,'unchanged_inherited_r5_files':len(unchanged_inherited),'facade_context_active_obj_mtl_identical_to_r5':True,'frozen_baselines':frozen,'limits':['Топология manifold подтверждена отдельно для каждой детали, а не как единое сваренное тело. Физические соединения деталей имеют локальный нахлёст.','Collision/LOD/UV2/runtime budget/Unity не проверены.','Skinny tangent фасада и остальные ART-003 замечания не входят в эту правку.']}
(W/'bucket-validation-r6.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print(json.dumps({k:report[k] for k in ['status','triangles','parts','bounds_m','min_triangle_area_m2','min_abs_det_uv','facade_context_active_obj_mtl_identical_to_r5','frozen_baselines']},ensure_ascii=False))
