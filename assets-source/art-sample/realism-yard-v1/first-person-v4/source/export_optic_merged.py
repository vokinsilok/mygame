"""Keep 24 editable source parts; export only four material-group render meshes."""
import bpy,json,hashlib
from pathlib import Path
from mathutils import Matrix
OUT=Path(__file__).resolve().parent.parent
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/realism-fp-v4-optic-proposed.blend'),use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
bpy.context.view_layer.update();inverse=bpy.data.objects['WeaponRoot'].matrix_world.inverted()
root=bpy.data.objects['Optic1x_Root'];parts=[o for o in bpy.data.objects if o.type=='MESH' and o.name.startswith('Optic1x_')]
dg=bpy.context.evaluated_depsgraph_get();groups={}
for source in parts:
    mesh=bpy.data.meshes.new_from_object(source.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
    ob=bpy.data.objects.new('OpticExportCopy',mesh);bpy.context.collection.objects.link(ob)
    ob.matrix_world=inverse@source.matrix_world
    groups.setdefault(source.data.materials[0].name,[]).append(ob)
# Empty hierarchy becomes attachment-local without changing the editable source.
root.parent=None;root.matrix_world=Matrix.Identity(4)
names={'FP_Optic1x_Anodized':'Optic1x_Body_LOD0','FP_Optic1x_Steel':'Optic1x_Steel_LOD0','FP_Optic1x_Rubber':'Optic1x_Rubber_LOD0','FP_Optic1x_Lens':'Optic1x_Lens_LOD0'}
export=[];stats=[]
for material,objects in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.join();ob=bpy.context.object;ob.name=names[material]
    local=ob.matrix_world.copy();ob.parent=root;ob.matrix_parent_inverse=Matrix.Identity(4);ob.matrix_basis=local
    ob.data.calc_loop_triangles();stats.append({'name':ob.name,'vertices':len(ob.data.vertices),'triangles':len(ob.data.loop_triangles),'material':material});export.append(ob)
bpy.ops.object.select_all(action='DESELECT')
for ob in export+[root,bpy.data.objects['ADS_Optic'],bpy.data.objects['Optic1x_ReticleAnchor']]:ob.select_set(True)
bpy.context.view_layer.objects.active=root
fbx=OUT/'export/optic-1x-proposed.fbx'
bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=True,use_tspace=True,mesh_smooth_type='OFF')
p=OUT/'OPTIC_PROPOSED.json';d=json.loads(p.read_text());d['authoredPartCount']=len(parts);d['meshes']=stats;d['files']['export/optic-1x-proposed.fbx']={'bytes':fbx.stat().st_size,'sha256':sha(fbx)}
for m in d['materials']:
    if m['materialName']=='FP_Optic1x_Lens':
        m['sourceBlenderBaseColor']=m['baseColor'];m['baseColor']=[.07,.18,.20,.07]
        m['runtimeShader']='DevGame/Proposed/Optic1xReticle';m['shaderSource']='source/Optic1xReticle.shader'
        m['shaderProperties']={'_GlassColor':[.07,.18,.20,.07],'_ReticleColor':[5,.025,.01,1],'_AngularRadius':.00058}
        m['forwardProperty']='_OpticForwardWS = normalize(Muzzle.position - WeaponRoot.position), update after root movement'
d.pop('blenderRoundtrip',None)
p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
print('OPTIC_MERGED_EXPORT_READY',len(export),'meshes',sha(fbx),flush=True)
