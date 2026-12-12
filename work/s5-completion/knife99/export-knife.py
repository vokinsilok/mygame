"""Derive a render-only held model from the existing original DevGame knife source."""
import bpy, hashlib, json, math
from pathlib import Path
from mathutils import Matrix, Vector
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/knife99'
source=R/'assets-source/art-sample/item-previews-legacy-v1/source/Knife.blend'
bpy.ops.wm.open_mainfile(filepath=str(source),load_ui=False,use_scripts=False)
objects=[o for o in bpy.context.scene.objects if o.type=='MESH' and o.name.startswith('Knife_')]
assert len(objects)>=8 and not any(o.type in {'ARMATURE'} for o in objects)
bpy.ops.object.select_all(action='DESELECT')
undo=Matrix.Rotation(math.radians(24),4,'Y')
for o in objects:o.matrix_world=undo@o.matrix_world;o.select_set(True)
bpy.context.view_layer.objects.active=objects[0]
bpy.ops.object.join();o=bpy.context.object;o.name='Knife_LOD0'
bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
lod=o.copy();lod.data=o.data.copy();bpy.context.collection.objects.link(lod);lod.name='Knife_LOD1'
bpy.context.view_layer.objects.active=lod
mod=lod.modifiers.new('Derived_distance_only','DECIMATE');mod.ratio=.42
bpy.ops.object.modifier_apply(modifier=mod.name)
for n in bpy.context.scene.objects:n.select_set(False)
o.select_set(True);lod.select_set(True)
out=R/'apps/unity/DevGame/Assets/DevGame/S1/Content/Knife99';out.mkdir(parents=True,exist_ok=False)
fbx=out/'Knife.fbx'
bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH'},
    apply_unit_scale=True,axis_forward='-Z',axis_up='Y',bake_anim=False,path_mode='AUTO',add_leaf_bones=False)
rows=[]
for mesh in (o,lod):
    vertices=[mesh.matrix_world@Vector(v) for v in mesh.bound_box]
    rows.append({'name':mesh.name,'vertices':len(mesh.data.vertices),'triangles':sum(len(p.vertices)-2 for p in mesh.data.polygons),
        'min':[min(v[i] for v in vertices) for i in range(3)],'max':[max(v[i] for v in vertices) for i in range(3)]})
materials={}
for m in o.data.materials:
    images=[{'label':n.label,'path':bpy.path.abspath(n.image.filepath)} for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image]
    materials[m.name]=images
proof={'status':'ORIGINAL_KNIFE_RENDER_GEOMETRY_EXPORTED_NOT_RUNTIME_PASS','source':str(source),
    'sourceSha256':hashlib.sha256(source.read_bytes()).hexdigest(),'exportSha256':hashlib.sha256(fbx.read_bytes()).hexdigest(),
    'provenance':'assets-source/art-sample/item-previews-legacy-v1/SOURCE.md','lods':rows,'materials':materials,
    'authorSourceModified':False,'sceneModified':False,'newDownloadOrLicense':False}
(D/'EXPORT.json').write_text(json.dumps(proof,indent=2)+'\n')
print('KNIFE99_EXPORTED '+str([(x['name'],x['triangles']) for x in rows]))
