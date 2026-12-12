"""Проверка весов, нормалей и границ исходной сетки."""
import bpy,json,math
from pathlib import Path
root=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/v1')
report=[]
for variant in ['male','female']:
    p=root/variant;bpy.ops.wm.open_mainfile(filepath=str(p/(variant+'.blend')))
    ob=bpy.data.objects[variant+'_ClothedBody']
    errors=[]
    for v in ob.data.vertices:
        total=sum(g.weight for g in v.groups)
        if abs(total-1)>1e-5:errors.append(v.index)
        assert all(math.isfinite(c) for c in v.co)
        assert all(math.isfinite(c) for c in v.normal)
    assert not errors
    rig=bpy.data.objects['DevGameRig_v1']
    for t in rig.animation_data.nla_tracks:t.mute=t.name!='WalkProbe'
    bounds=[]
    for f in [1,7,13,19,25]:
        bpy.context.scene.frame_set(f);dg=bpy.context.evaluated_depsgraph_get();ev=ob.evaluated_get(dg)
        me=ev.to_mesh();zs=[v.co.z for v in me.vertices];ev.to_mesh_clear()
        bounds.append({'frame':f,'min_z':min(zs),'max_z':max(zs)})
    report.append({'variant':variant,'weight_sum_errors':errors,'max_influences':max(sum(g.weight>0 for g in v.groups) for v in ob.data.vertices),'finite_coordinates_normals':True,'walk_probe_bounds_m':bounds,'material_slots':len(ob.data.materials)})
(root/'source-check.json').write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
