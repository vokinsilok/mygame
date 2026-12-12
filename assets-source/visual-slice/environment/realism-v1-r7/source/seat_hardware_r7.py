"""Локальная конструктивная посадка стальных карт на четверть коробки.

Материалы/камеры/освещение не меняются. Затем штатный экспорт и reimport proof.
"""
import bpy,math,json,hashlib
from pathlib import Path
from mathutils import Vector
BASE=Path('/Users/vokinsilok/DevGame');ROOT=BASE/'assets-source/visual-slice/environment/realism-v1-r7';OUT=BASE/'work/visual-slice-environment/realism-v1-r7'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'));S=bpy.context.scene;F=[o for o in S.objects if o.type=='MESH'];REG=json.loads((ROOT/'materials-r7.json').read_text());wood=bpy.data.materials['WindowTimber_r7'];endwood=bpy.data.materials['WindowEndgrain_r7']
recipe=(BASE/'tools/v01/environment-facade-r7/build_facade_r7.py').read_text();exec(recipe.split('def uv(o,axis=None):',1)[1].split('# Фиксированная коробка',1)[0].join(['def uv(o,axis=None):','']))
for o in list(F):
 if o.name.startswith('FixedJamb_Rabbet_r7'):F.remove(o);bpy.data.objects.remove(o,do_unlink=True)
for sign in (-1,1):
 shape=[(-.020,.064),(.039,.064),(.039,.22),(-.039,.22),(-.039,.138),(-.020,.138)]
 if sign<0:shape=[(-a,b) for a,b in reversed(shape)]
 profile('FixedJamb_Rabbet_r7',2,1.01,1.44,(sign*.614,0,0),shape)
changes=[]
for o in F:
 delta=0
 if o.name.startswith(('HingeLeaf_','HingeKnuckle_','HingeSteelPin_','HingePinCap_')):delta=.0043
 elif o.name.startswith(('LatchBackplate_','LatchSpindle_','LatchGrip_')):delta=.0059
 elif o.name.startswith('CountersunkSlottedScrew_'):delta=.0050 if abs(o.location.x)>.5 else .0066
 if delta:o.location.y+=delta;changes.append({'object':o.name,'towards_wood_m':delta})
(ROOT/'evidence/hardware-seating-r7.json').write_text(json.dumps({'fixed_jamb_front_m':.064,'casement_front_m':.064,'hinge_leaf_back_m':.064,'hinge_screw_head_back_m':.0636,'quarter_depth_m':.074,'changes':changes,'intent':'Карты примыкают к передним деревянным опорным плоскостям; внутренняя четверть освобождает край створки. Ни положения окна, ни картины света не менялись.'},ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'),relative_remap=False)
exec((BASE/'tools/v01/environment-facade-r7/finalize_validate_r7.py').read_text())
