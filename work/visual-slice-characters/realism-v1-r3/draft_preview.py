"""Выполненная промежуточная проверка кроя, не финальная поставка."""
from pathlib import Path
exec(compile(Path(__file__).with_name('build_r3.py').read_text(),'build_r3.py','exec'))
for ob in [hair_scaffold,brow_scaffold]:ob.hide_render=True
for ob in list(scene.objects):
    if ob.type in ['LIGHT','CAMERA']:bpy.data.objects.remove(ob,do_unlink=True)
scene.world=bpy.data.worlds.new('FixedR3Studio');scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.12,.14,.15,1);scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5
for loc,power,size in [((1,-2,3),180,2),((-2,-1,2),90,2),((0,2,3),200,2)]:
    bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.size=size;l.rotation_euler=(Vector((0,0,1.6))-l.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add();c=bpy.context.object;scene.camera=c;c.location=(.4,-3,1.65);c.rotation_euler=(Vector((0,-.01,1.4))-c.location).to_track_quat('-Z','Y').to_euler();c.data.type='ORTHO';c.data.ortho_scale=.95
scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=False;scene.render.resolution_x=750;scene.render.resolution_y=900;scene.render.resolution_percentage=100;scene.render.filepath=str(WORK/'field-jacket-draft.png')
bpy.ops.wm.save_as_mainfile(filepath=str(WORK/'draft-stage.blend'));bpy.ops.render.render(write_still=True)
