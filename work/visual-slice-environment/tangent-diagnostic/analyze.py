"""Ограниченный read-only анализ frozen OBJ и переданных Unity-наблюдений."""
from pathlib import Path
import json,math,struct
ROOT=Path('/Users/vokinsilok/DevGame');OUT=ROOT/'work/visual-slice-environment/tangent-diagnostic';OBJ=ROOT/'assets-source/visual-slice/environment/realism-v1-r4/export/r4/Facade_Window_3m.obj'
vertices=[];uv=[];normals=[];faces=[];ob=material=None
for lineno,line in enumerate(OBJ.read_text().splitlines(),1):
 f=line.split()
 if not f:continue
 if f[0]=='v':vertices.append(tuple(map(float,f[1:])))
 elif f[0]=='vt':uv.append(tuple(map(float,f[1:3])))
 elif f[0]=='vn':normals.append(tuple(map(float,f[1:])))
 elif f[0]=='o':ob=f[1]
 elif f[0]=='usemtl':material=f[1]
 elif f[0]=='f':faces.append({'line':lineno,'object':ob,'material':material,'ids':[tuple(map(int,c.split('/'))) for c in f[1:]]})
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def length(a):return math.sqrt(dot(a,a))
def unit(a):return tuple(v/length(a) for v in a)
def f32(x):return struct.unpack('f',struct.pack('f',x))[0]
def unit32(a):
 a=[f32(x) for x in a];le=f32(math.sqrt(f32(f32(f32(a[0]*a[0])+f32(a[1]*a[1]))+f32(a[2]*a[2]))));return tuple(f32(v/le) for v in a)
def dot32(a,b):return f32(f32(f32(a[0]*b[0])+f32(a[1]*b[1]))+f32(a[2]*b[2]))
def vector(text):return tuple(map(float,text.strip('()').split(',')))
anomaly=json.loads((ROOT/'work/visual-slice-unity/realism-lookdev/environment-msaa4-v2/plaster-tangent-anomaly.json').read_text())['data']['result']['result'];results=[]
for entry in anomaly:
 pos=vector(entry['position']);normal=vector(entry['normal']);matches=[]
 # Unity OBJ использовал отражение X: это даёт точное совпадение, прямой поиск — нет.
 for face_index,face in enumerate(faces):
  for corner,(vi,ti,ni) in enumerate(face['ids']):
   p=vertices[vi-1];q=(-p[0],p[1],p[2]);n=normals[ni-1];qn=(-n[0],n[1],n[2])
   if length(sub(q,pos))<1e-7 and length(sub(qn,normal))<1e-7:matches.append((face_index,face,corner))
 assert len(matches)==1,(entry['index'],len(matches))
 fi,face,corner=matches[0];points=[vertices[v-1] for v,_,_ in face['ids']];tex=[uv[t-1] for _,t,_ in face['ids']];N=normals[face['ids'][corner][2]-1]
 e1,e2=sub(points[1],points[0]),sub(points[2],points[0]);d1,d2=sub(tex[1],tex[0]),sub(tex[2],tex[0]);det=d1[0]*d2[1]-d1[1]*d2[0]
 T=tuple((e1[i]*d2[1]-e2[i]*d1[1])/det for i in range(3));B=tuple((e2[i]*d1[0]-e1[i]*d2[0])/det for i in range(3));To=unit(tuple(T[i]-N[i]*dot(N,T) for i in range(3)))
 a=sub(points[(corner+1)%3],points[corner]);b=sub(points[(corner+2)%3],points[corner]);cos64=dot(unit(a),unit(b));cos32=dot32(unit32(a),unit32(b));key=face['ids'][corner]
 adjacent=[i for i,other in enumerate(faces) if key in other['ids']]
 results.append({'unity_vertex_index':entry['index'],'object':face['object'],'material':face['material'],'obj_line':face['line'],'obj_face_index_zero_based':fi,'obj_vertex_uv_normal_indices':face['ids'],'corner_index':corner,'obj_position':points[corner],'unity_position':pos,'unity_obj_axis_relation':'Unity X=-OBJ X; Y/Z identical; exact match <=1e-7m','points':points,'uv':tex,'normal':N,'det_uv':det,'uv_area':abs(det)/2,'geometry_area_m2':length(cross(e1,e2))/2,'far_corner_angle_degrees_64':math.degrees(math.acos(max(-1,min(1,cos64)))),'corner_cos_64':cos64,'corner_cos_float32_model':cos32,'corner_angle_float32_model_degrees':math.degrees(math.acos(max(-1,min(1,cos32)))),'edge_lengths_at_corner_m':[length(a),length(b)],'edge_between_other_corners_m':length(sub(points[(corner+1)%3],points[(corner+2)%3])),'uv_derived_tangent_obj':T,'orthogonalized_tangent_obj':To,'dot_n_t_orthogonalized':dot(N,To),'expected_tangent_unity':(-To[0],To[1],To[2]),'expected_handedness_unity':-1 if dot(cross(N,To),B)>=0 else 1,'observed_tangent_unity':vector(entry['tangent']),'adjacent_faces_with_same_v_vt_vn_corner':adjacent,'source_uv_valid':abs(det)>1e-12})
report={'scope':'tests-only; frozen r3/r4 and Unity read-only; no Unity/Blender/GUI run','results':results,'conclusion':'Локальные длинные/узкие треугольники2мм фаски: UV не коллапсируют. В модели float32 угол при единственном жёстком v/vt/vn corner округляется до0; наблюдение совместимо с fallback tangent из-за потери углового веса в Mikk, а не с неверным handedness или сглаживанием. Точный внутренний код Unity/Mikk не исполнялся/не трассировался, поэтому механизм fallback — обоснованная гипотеза, не доказанная реализация Unity.','limits':['Бинарный .blend повторно не открывался: рассмотрены frozen OBJ, source UV/Bevel recipe и переданные actual Unity attributes.','Это не новый полный tangent-pass и не визуальная приёмка; ordinary vn rounding/однотонные крепежи не исследовались как дефекты.','Правок пакета/геометрии/UV/Unity нет.']}
(OUT/'report.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n')
print(json.dumps([{'Unity':r['unity_vertex_index'],'OBJline':r['obj_line'],'face0':r['obj_face_index_zero_based'],'UVarea':r['uv_area'],'angle64':r['far_corner_angle_degrees_64'],'angle32model':r['corner_angle_float32_model_degrees'],'expectedUnityW':r['expected_handedness_unity'],'adjacency':r['adjacent_faces_with_same_v_vt_vn_corner']} for r in results],indent=2))
