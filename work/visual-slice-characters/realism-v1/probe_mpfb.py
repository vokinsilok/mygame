"""Ограниченная проверка официального MPFB в изолированном профиле."""
import bpy,json
from pathlib import Path
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
macro=TargetService.get_default_macro_info_dict();macro.update({'gender':1.0,'age':.40,'muscle':.55,'weight':.48,'height':.52,'proportions':.5});macro['race']={'caucasian':.85,'asian':.1,'african':.05}
human=HumanService.create_human(scale=.1,macro_detail_dict=macro)
print('MPFB_PROBE',human.name,len(human.data.vertices),len(human.data.polygons),list(human.dimensions),[g.name for g in human.vertex_groups][:35])
bpy.ops.wm.save_as_mainfile(filepath=str(Path.cwd()/'work/visual-slice-characters/realism-v1/mpfb-probe.blend'))
