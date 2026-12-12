"""Чтение параметров и топологии созданной MPFB-сетки."""
import bpy,json
from pathlib import Path
bpy.ops.wm.open_mainfile(filepath=str(Path.cwd()/'work/visual-slice-characters/realism-v1/mpfb-probe.blend'))
o=bpy.data.objects['Human'];print('KEYS',[(k.name,k.value) for k in o.data.shape_keys.key_blocks if k.value!=0][:40]);print('PROP',dict(o.items()));print('GROUPS',[g.name for g in o.vertex_groups if any(x in g.name.lower() for x in ['head','eye','torso','neck','arm','chest','body'])])
