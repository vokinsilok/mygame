"""Реальная топология MPFB-головы: исходник читается, wireframe строится геометрией."""
import bpy
from pathlib import Path
R=Path.cwd()/'assets-source/visual-slice/characters/realism-v1'
bpy.ops.wm.open_mainfile(filepath=str(R/'REALISM-CHAR-001-source.blend'))
source=bpy.data.objects['RealismMale_Source']
for ob in bpy.context.scene.objects:
 if ob.type=='MESH':ob.hide_render=True
source.hide_render=False
for mod in source.modifiers:
 if mod.type=='SUBSURF':mod.show_render=False;mod.show_viewport=False
clay=bpy.data.materials.new('TopologyClay');clay.use_nodes=True;clay.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(.32,.35,.37,1)
edge=bpy.data.materials.new('TopologyEdges');edge.diffuse_color=(.015,.025,.03,1);edge.use_nodes=True;edge.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(.015,.025,.03,1)
source.data.materials.clear();source.data.materials.append(clay);source.data.materials.append(edge)
wire=source.modifiers.new('ActualQuadEdges','WIREFRAME');wire.thickness=.00025;wire.use_replace=False;wire.material_offset=1
s=bpy.context.scene;s.cycles.samples=32;s.render.filepath=str(R/'topology-head.png');bpy.ops.render.render(write_still=True)
