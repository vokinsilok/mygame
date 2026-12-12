import bpy,json
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parent.parent
VENDOR=OUT.parent/'vendor/stein-m700/extracted/Assets'
V2=OUT.parent/'first-person-v2/source/realism-fp-v2.blend'
def bounds(o):
    pts=[o.matrix_world@Vector(v) for v in o.bound_box]
    return {'min':[min(p[i] for p in pts) for i in range(3)],'max':[max(p[i] for p in pts) for i in range(3)]}
bpy.ops.wm.open_mainfile(filepath=str(V2),use_scripts=False)
rig=bpy.data.objects['FP_ArmsRig']
arms={'bones':{b.name:{'head':list(b.head_local),'tail':list(b.tail_local),'parent':b.parent.name if b.parent else None} for b in rig.data.bones},'meshes':{n:bounds(bpy.data.objects[n]) for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']}}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(VENDOR/'SKM_SniperR700.fbx'),use_anim=False)
data={'objects':[],'arms_v2':arms}
for o in bpy.data.objects:
    d={'name':o.name,'type':o.type,'parent':o.parent.name if o.parent else None,'location':list(o.location),'rotation':list(o.rotation_euler),'scale':list(o.scale)}
    if o.type=='MESH':
        d.update(vertices=len(o.data.vertices),triangles=sum(len(p.vertices)-2 for p in o.data.polygons),bounds_world= bounds(o),materials=[m.name if m else None for m in o.data.materials],vertex_groups=[g.name for g in o.vertex_groups],uv_layers=[u.name for u in o.data.uv_layers])
    if o.type=='ARMATURE':d['bones']={b.name:{'head':list(b.head_local),'tail':list(b.tail_local),'parent':b.parent.name if b.parent else None} for b in o.data.bones}
    data['objects'].append(d)
(OUT/'source/source-inventory.json').write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/m700-import-inventory.blend'))
print('M700_INVENTORY_READY')
