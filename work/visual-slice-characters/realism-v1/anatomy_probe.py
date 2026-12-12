"""Проба анатомии MPFB: реальная базовая сетка, не финальный материал/персонаж."""
import bpy,json
from pathlib import Path
from mathutils import Vector
bpy.ops.wm.open_mainfile(filepath=str(Path.cwd()/'work/visual-slice-characters/realism-v1/mpfb-probe.blend'))
scene=bpy.context.scene;ob=bpy.data.objects['Human'];bpy.context.view_layer.update()
dg=bpy.context.evaluated_depsgraph_get();ev=ob.evaluated_get(dg);me=ev.to_mesh();lo=min(v.co.z for v in me.vertices);hi=max(v.co.z for v in me.vertices);ev.to_mesh_clear()
print('OBSERVED',lo,hi)
sub=ob.modifiers.new('PreviewSubdivision','SUBSURF');sub.levels=1
mat=bpy.data.materials.new('AnatomyClay');mat.use_nodes=True;p=mat.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(.28,.31,.32,1);p.inputs['Roughness'].default_value=.65
ob.data.materials.clear();ob.data.materials.append(mat)
for poly in ob.data.polygons:poly.use_smooth=True
world=bpy.data.worlds.new('AnatomyStudio');scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.12,.15,.18,1);world.node_tree.nodes['Background'].inputs[1].default_value=.3
center=Vector((0,-.015,hi-.13))
for name,loc,power,size in [('Key',(-2,-3,3),300,2),('Fill',(2,-2,2),90,2),('Rim',(1,2,3),250,2)]:
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.size=size;light=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(light);light.location=loc;light.rotation_euler=(center-light.location).to_track_quat('-Z','Y').to_euler()
c=bpy.data.cameras.new('Camera');cam=bpy.data.objects.new('Camera',c);bpy.context.collection.objects.link(cam);scene.camera=cam;cam.location=(.6,-3,center.z+.04);cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler();c.type='ORTHO';c.ortho_scale=.40
scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=True;scene.render.resolution_x=850;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.render.filepath=str(Path.cwd()/'work/visual-slice-characters/realism-v1/anatomy-clay.png')
bpy.ops.render.render(write_still=True)
