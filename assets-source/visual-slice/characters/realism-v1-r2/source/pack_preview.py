"""Упаковывает только положительный actual-FBX preview, без нового рендера."""
import bpy
from pathlib import Path
p=Path.cwd()/'assets-source/visual-slice/characters/realism-v1-r2/REALISM-CHAR-001-r2-reimport-preview.blend'
bpy.ops.wm.open_mainfile(filepath=str(p),load_ui=False,use_scripts=False)
s=bpy.context.scene;s.render.threads_mode='FIXED';s.render.threads=4
for im in bpy.data.images:
 if im.source=='FILE' and im.filepath and Path(bpy.path.abspath(im.filepath)).is_file():im.pack()
eye=bpy.data.materials['Bound RealismMale_Source.high-poly'];pnode=next(n for n in eye.node_tree.nodes if n.type=='BSDF_PRINCIPLED');assert pnode.inputs['Alpha'].is_linked
bpy.ops.wm.save_as_mainfile(filepath=str(p))
