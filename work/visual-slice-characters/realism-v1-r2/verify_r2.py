"""Авторская регрессия: source/default FBX alpha, автономность текстур и геометрия."""
import bpy,json,math
from pathlib import Path
ROOT=Path.cwd();P=ROOT/'assets-source/visual-slice/characters/realism-v1-r2';W=ROOT/'work/visual-slice-characters/realism-v1-r2'
bpy.ops.wm.open_mainfile(filepath=str(P/'REALISM-CHAR-001-r2-short04-source.blend'),load_ui=False,use_scripts=False)
def alpha_state(mat):
 p=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED');socket=p.inputs['Alpha']
 return {'default':socket.default_value,'linked':socket.is_linked,'from_socket':socket.links[0].from_socket.name if socket.is_linked else None,'image':socket.links[0].from_node.image.name if socket.is_linked and socket.links[0].from_node.type=='TEX_IMAGE' else None}
source_eye=alpha_state(bpy.data.materials['RealismMale_Source.high-poly']);assert source_eye['linked'] and source_eye['from_socket']=='Alpha' and source_eye['image'].startswith('brown_eye')
source_cornea=alpha_state(bpy.data.materials['DevGame_Cornea_TearFilm_Approx']);assert abs(source_cornea['default']-.025)<1e-6
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(P/'REALISM-CHAR-001-r2-short04.fbx'),use_anim=False)
eye=alpha_state(bpy.data.materials['RealismMale_Source.high-poly']);assert eye['linked'] and eye['from_socket']=='Alpha' and eye['image'].startswith('brown_eye')
cornea=alpha_state(bpy.data.materials['DevGame_Cornea_TearFilm_Approx']);assert abs(cornea['default']-.025)<1e-6
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(meshes)==6
coords=[o.matrix_world@v.co for o in meshes for v in o.data.vertices];assert all(math.isfinite(x) for v in coords for x in v)
bounds={'min':[min(v[i] for v in coords) for i in range(3)],'max':[max(v[i] for v in coords) for i in range(3)]};assert abs(bounds['min'][2])<.002 and 1.79<bounds['max'][2]<1.83
assert all(o.data.uv_layers for o in meshes)
images=[Path(bpy.path.abspath(i.filepath)) for i in bpy.data.images if i.source=='FILE'];assert all(p.is_file() for p in images);assert all(p.is_relative_to(P) for p in images)
binding=json.loads((P/'MATERIAL_BINDING.json').read_text());entry=next(b for b in binding['bindings'] if b['material']=='RealismMale_Source.high-poly');assert entry['mode']=='Fade' and entry['alpha_from_albedo'] and entry['alpha_source']=='albedo.a'
report={'source_eye':source_eye,'source_cornea':source_cornea,'default_reimport_eye':eye,'default_reimport_cornea':cornea,'bounds_m':bounds,'mesh_count':6,'vertices':sum(len(o.data.vertices) for o in meshes),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in meshes),'uv':True,'finite':True,'texture_files_self_contained':True,'armatures':sum(o.type=='ARMATURE' for o in bpy.context.scene.objects),'actions':len(bpy.data.actions),'unity_verified':False,'independent_review':'pending','hair_quality_issue':'Объём уменьшен; fine strands/силуэт остаются ограничением, финальная реалистичная стрижка не подтверждена.'}
(P/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2));print('R2_VERIFIED',json.dumps(report))
