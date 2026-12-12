"""Проверка повторного открытия FBX в чистой сцене Blender."""
import bpy,json,sys
from pathlib import Path
from mathutils import Vector
root=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/v1')
results=[]
for variant in ['male','female']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(root/variant/(variant+'.fbx')),use_anim=True)
    meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];rigs=[o for o in bpy.context.scene.objects if o.type=='ARMATURE']
    coords=[o.matrix_world@Vector(c) for o in meshes for c in o.bound_box]
    lo=[min(v[i] for v in coords) for i in range(3)];hi=[max(v[i] for v in coords) for i in range(3)]
    textures=[{'name':i.name,'path':i.filepath,'exists':Path(bpy.path.abspath(i.filepath)).exists()} for i in bpy.data.images if i.source=='FILE']
    result={'variant':variant,'bounds_blender_m':{'min':lo,'max':hi},'mesh_count':len(meshes),'rig_count':len(rigs),'bone_count':len(rigs[0].data.bones),'actions':[a.name for a in bpy.data.actions],'uv_missing':[o.name for o in meshes if not o.data.uv_layers],'missing_textures':[t for t in textures if not t['exists']]}
    assert len(rigs)==1 and len(rigs[0].data.bones)==22
    assert not result['uv_missing'] and not result['missing_textures']
    assert 1.6 < hi[2]-lo[2] < 1.9
    assert abs(lo[2])<.01
    results.append(result)
(root/'fbx-roundtrip-check.json').write_text(json.dumps(results,indent=2))
print(json.dumps(results,indent=2))
