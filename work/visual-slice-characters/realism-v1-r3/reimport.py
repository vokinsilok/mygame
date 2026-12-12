"""Проверка фактического статического FBX без подмены исходной геометрией."""
import bpy,json,math
from pathlib import Path
from mathutils import Vector
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/realism-v1-r3')
bpy.ops.wm.open_mainfile(filepath=str(P/'REALISM-CHAR-001-r3-source.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene
materials={m.name:m for m in bpy.data.materials if m.name.startswith('R3_')}
for ob in list(scene.objects):
    if ob.type=='MESH':bpy.data.objects.remove(ob,do_unlink=True)
bpy.ops.import_scene.fbx(filepath=str(P/'REALISM-CHAR-001-r3-bust.fbx'))
objects=[o for o in scene.objects if o.type=='MESH']
for ob in objects:
    for slot in ob.material_slots:
        name=slot.material.name
        if name not in materials and name[-4:-3]=='.':name=name[:-4]
        if name not in materials:raise RuntimeError('Unknown material '+name)
        slot.material=materials[name]
points=[ob.matrix_world@v.co for ob in objects for v in ob.data.vertices]
report={'actual_fbx_import':True,'objects':len(objects),'vertices':sum(len(o.data.vertices) for o in objects),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in objects),'finite':all(math.isfinite(x) for p in points for x in p),'all_meshes_have_uv':all(bool(o.data.uv_layers) for o in objects),'bounds_m':[[min(p[i] for p in points) for i in range(3)],[max(p[i] for p in points) for i in range(3)]],'rigs':sum(o.type=='ARMATURE' for o in scene.objects),'materials':sorted({s.material.name for o in objects for s in o.material_slots}),'unity_verified':False}
(P/'reimport-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
cam=scene.camera
for name,loc,target,scale in [('front',(0,-3,1.66),(0,-.04,1.64),.53),('profile',(3,-.04,1.66),(0,-.04,1.64),.53),('three-quarter',(1.2,-1.4,1.68),(0,-.04,1.64),.53)]:
    cam.location=loc;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.ortho_scale=scale
    scene.render.filepath=str(P/('reimport-'+name+'.png'));bpy.ops.render.render(write_still=True)
cam.location=(0,-3,1.66);cam.rotation_euler=(Vector((0,-.04,1.64))-cam.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.wm.save_as_mainfile(filepath=str(P/'REALISM-CHAR-001-r3-reimport-preview.blend'))
eye=materials['R3_EyeAlpha'];bsdf=next(n for n in eye.node_tree.nodes if n.type=='BSDF_PRINCIPLED');links=[l for l in eye.node_tree.links if l.to_socket==bsdf.inputs['Alpha']]
assert links,'Missing direct alpha'
for l in links:eye.node_tree.links.remove(l)
bsdf.inputs['Alpha'].default_value=1
scene.render.filepath=str(P/'eye-negative-opaque.png');bpy.ops.render.render(write_still=True)
print('R3_REIMPORT_COMPLETE')
