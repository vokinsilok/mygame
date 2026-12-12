"""Сопоставимые метрические габариты frozen v1 и новой v2; v1 только читается."""
import bpy,json
from pathlib import Path
ROOT=Path.cwd()/'assets-source/visual-slice/characters';reports=[]
for version in ['v1','v2']:
    for variant in ['male','female']:
        bpy.ops.wm.open_mainfile(filepath=str(ROOT/version/variant/(variant+'.blend')))
        ob=bpy.data.objects[variant+'_ClothedBody'];s=1 if variant=='male' else 1.7/1.8
        def groupvs(name,zmin=-1):
            idx=ob.vertex_groups[name].index
            return [v.co for v in ob.data.vertices if v.co.z>zmin and any(g.group==idx and g.weight>.99 for g in v.groups)]
        def ext(vs):return [max(v[i] for v in vs)-min(v[i] for v in vs) for i in range(3)]
        head=groupvs('Head');neck=groupvs('Neck',1.51*s);foot=groupvs('L_Foot')
        shoulder=[v.co for v in ob.data.vertices if 1.38*s<v.co.z<1.43*s]
        reports.append({'version':version,'variant':variant,'nominal_height_m':1.8*s,'actual_height_m':max(v.co.z for v in ob.data.vertices),'head_with_ears_hair_dimensions_xyz_m':ext(head),'exposed_neck_group_dimensions_xyz_m':ext(neck),'left_foot_group_dimensions_xyz_m':ext(foot),'shoulder_envelope_width_at_z_1_38_1_43_scaled_m':ext(shoulder)[0]})
(ROOT/'v2/measurements-v1-v2.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2));print(json.dumps(reports,indent=2))
