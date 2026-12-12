"""Derive two distance LODs and three icons from the original P9 model; no saved-world access."""
import bpy,json,hashlib,math
from pathlib import Path
from mathutils import Vector
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';source=R/'assets-source/s5/sidearm-p9-v2/P9.blend'
bpy.ops.wm.open_mainfile(filepath=str(source),load_ui=False,use_scripts=False)
high=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(high)==4
low=[]
for o in high:
    copy=o.copy();copy.data=o.data.copy();copy.name=o.name.replace('LOD0','LOD1');bpy.context.collection.objects.link(copy);bpy.context.view_layer.objects.active=copy
    mod=copy.modifiers.new('Distance-only derived LOD','DECIMATE');mod.ratio=.42;bpy.ops.object.modifier_apply(modifier=mod.name);low.append(copy)
export=R/'apps/unity/DevGame/Assets/DevGame/S1/Content/P9/P9.fbx';assert export.is_file()
bpy.ops.object.select_all(action='SELECT');bpy.ops.export_scene.fbx(filepath=str(export),use_selection=True,object_types={'MESH','EMPTY'},axis_forward='-Z',axis_up='Y',bake_anim=False,path_mode='AUTO',add_leaf_bones=False)
report={'status':'P9_DERIVED_LODS_EXPORTED_NOT_IMPORTED_OR_GAMEPLAY_READY','sourceSha256':hashlib.sha256(source.read_bytes()).hexdigest(),'exportSha256':hashlib.sha256(export.read_bytes()).hexdigest(),'lods':[{'name':o.name,'vertices':len(o.data.vertices),'triangles':sum(len(f.vertices)-2 for f in o.data.polygons)}for o in high+low],'sourceModified':False,'sceneSaved':False}
(D/'DERIVED-ASSET.json').write_text(json.dumps(report,indent=2)+'\n')
for o in low:o.hide_render=True
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=32;scene.render.resolution_x=512;scene.render.resolution_y=512;scene.render.resolution_percentage=100;scene.render.film_transparent=True
scene.world=bpy.data.worlds.new('P9 icon studio');scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.24,.27,.31,1);scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5
def aim(o,target):o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
for loc,power,size in [((.25,-.2,.35),4,.25),((-.20,-.08,.20),2,.20),((.08,.3,.28),5,.18)]:
    bpy.ops.object.light_add(type='AREA',location=loc);o=bpy.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=size;aim(o,(0,0,-.025))
bpy.ops.object.camera_add(location=(.30,-.34,.19));camera=bpy.context.object;camera.data.type='ORTHO';camera.data.ortho_scale=.285;aim(camera,(0,-.005,-.03));scene.camera=camera
icons=D/'icons';icons.mkdir(exist_ok=False);scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'
scene.render.filepath=str(icons/'P9.png');bpy.ops.render.render(write_still=True)
for o in high:o.hide_render=not o.name.startswith('P9_Magazine')
camera.data.ortho_scale=.12;camera.location=(.2,-.25,.1);aim(camera,(0,.052,-.066));scene.render.filepath=str(icons/'P9Magazine.png');bpy.ops.render.render(write_still=True)
for o in high:o.hide_render=True
brass=bpy.data.materials.new('Original cartridge brass');brass.use_nodes=True;p=brass.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(.37,.23,.075,1);p.inputs['Metallic'].default_value=.85;p.inputs['Roughness'].default_value=.3
copper=bpy.data.materials.new('Original jacket copper');copper.use_nodes=True;p=copper.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(.38,.14,.065,1);p.inputs['Metallic'].default_value=.8;p.inputs['Roughness'].default_value=.3
for i in range(3):
    x=(i-1)*.012
    bpy.ops.mesh.primitive_cylinder_add(vertices=40,radius=.0048,depth=.018,location=(x,0,.009));o=bpy.context.object;o.data.materials.append(brass)
    bpy.ops.mesh.primitive_cylinder_add(vertices=40,radius=.0051,depth=.0014,location=(x,0,.0007));o=bpy.context.object;o.data.materials.append(brass)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32,ring_count=16,radius=1,location=(x,0,.019));o=bpy.context.object;o.scale=(.0045,.0045,.006);o.data.materials.append(copper)
camera.data.ortho_scale=.055;camera.location=(.09,-.13,.09);aim(camera,(0,0,.012));scene.render.filepath=str(icons/'Ammo9x19.png');bpy.ops.render.render(write_still=True)
print('P9_DERIVED_LODS_AND_THREE_ACTUAL_MODEL_ICONS_COMPLETE')
