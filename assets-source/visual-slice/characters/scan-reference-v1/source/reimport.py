"""Контроль экспортированного FBX в новой геометрии с явной привязкой карт."""
import bpy,json,math
from pathlib import Path
from mathutils import Vector
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/scan-reference-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'SCAN-REFERENCE-001-source.blend'),load_ui=False,use_scripts=False)
s=bpy.context.scene;mat=bpy.data.materials['ScanReference_Skin'];source=next(o for o in s.objects if o.type=='MESH');expected=[source.matrix_world@v.co for v in source.data.vertices]
for ob in list(s.objects):
 if ob.type=='MESH':bpy.data.objects.remove(ob,do_unlink=True)
bpy.ops.import_scene.fbx(filepath=str(P/'SCAN-REFERENCE-001-head.fbx'),use_anim=False)
meshes=[o for o in s.objects if o.type=='MESH'];assert len(meshes)==1
ob=meshes[0];ob.data.materials.clear();ob.data.materials.append(mat)
pts=[ob.matrix_world@v.co for v in ob.data.vertices];lo=Vector([min(v[i] for v in pts) for i in range(3)]);hi=Vector([max(v[i] for v in pts) for i in range(3)])
assert len(pts)==len(expected)
# Одинаковая нумерация FBX подтверждается покоординатным сравнением, не одним габаритом.
error=max((a-b).length for a,b in zip(pts,expected));assert error<1e-6,error
finite=all(math.isfinite(c) for p in pts for c in p);uv_finite=all(math.isfinite(c) for l in ob.data.uv_layers.active.data for c in l.uv)
assert finite and uv_finite
report={'actual_fbx_reimport':True,'meshes':1,'vertices':len(pts),'triangles':sum(len(p.vertices)-2 for p in ob.data.polygons),'finite_positions':finite,'finite_uv':uv_finite,'uv_layers':[u.name for u in ob.data.uv_layers],'source_export_max_vertex_error_m':error,'bounds_m':[list(lo),list(hi)],'dimensions_m':list(hi-lo),'object_transform_applied':False,'material':'ScanReference_Skin','materials_restored_from_source_maps':True,'eyes':'closed scan surface, Opaque; alpha regression not applicable','rigs':0,'unity_verified':False,'render':{'samples':64,'denoise':False,'threads':4,'fixed_light':True}}
(P/'reimport-verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
cam=s.camera
for label,loc,target,framing in [('front',(0,-3,.285),(0,0,.285),.40),('profile',(3,0,.285),(0,0,.285),.40),('three-quarter',(1.2,-1.4,.295),(0,0,.285),.40)]:
 cam.location=loc;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.ortho_scale=framing;s.render.filepath=str(P/('reimport-'+label+'.png'))
 if label=='front':bpy.ops.wm.save_as_mainfile(filepath=str(P/'SCAN-REFERENCE-001-reimport-preview.blend'))
 bpy.ops.render.render(write_still=True)
print('SCAN_REFERENCE_REIMPORT_COMPLETE')
