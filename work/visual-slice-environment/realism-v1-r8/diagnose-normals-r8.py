import bpy
from pathlib import Path
p=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1-r7/source/ENV-FACADE-007_r7.blend')
bpy.ops.wm.open_mainfile(filepath=str(p))
o=bpy.data.objects['Casing_ProfileVertical_r7'];me=o.data
print('DIAG',o.name,len(me.vertices),len(me.polygons),len(me.loops),'custom',me.has_custom_normals,'smooth',sum(p.use_smooth for p in me.polygons),flush=True)
norms=[n.vector.copy() for n in me.corner_normals]
old=[{me.loops[i].vertex_index:norms[i] for i in p.loop_indices} for p in me.polygons]
for p in me.polygons:p.flip()
me.update()
new=[]
for p,prior in zip(me.polygons,old):
 for li in p.loop_indices:new.append(-prior[me.loops[li].vertex_index])
me.normals_split_custom_set(new);me.update()
for pi,p in enumerate(me.polygons):
 for li in p.loop_indices:
  expect=-old[pi][me.loops[li].vertex_index];actual=me.corner_normals[li].vector.copy();err=(actual-expect).length
  if err>1e-4:print('DIAG_MISMATCH',pi,li,'smooth',p.use_smooth,'expected',list(expect),'actual',list(actual),'poly',list(p.normal),'error',err,flush=True)
print('DIAG_END',flush=True)
