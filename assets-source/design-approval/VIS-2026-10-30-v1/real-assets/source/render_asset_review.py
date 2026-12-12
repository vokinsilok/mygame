"""DESIGN/ASSET REVIEW only. Existing .blend read-only; PNG/JSON output only.
No geometry/material production changes, no FBX/animations/Unity/tests.
"""
import bpy,math,json,hashlib
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3]
FP=REPO/'assets-source/art-sample/realism-yard-v1/first-person-v4'
CHAR=REPO/'assets-source/visual-slice/characters/owner-kolya-v1'
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return Vector((v[0],v[2],v[1]))
def J(path,data):path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def rel(p):return str(Path(p).relative_to(REPO))
def metrics(obs):
    return [{'object':o.name,'vertices':len(o.data.vertices),'triangles':sum(len(p.vertices)-2 for p in o.data.polygons),'materials':[m.name for m in o.data.materials if m],'maxInfluences':max([len(v.groups) for v in o.data.vertices],default=0)} for o in obs]
def configure(scene,w,h,samples=24):
    scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=samples;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=w;scene.render.resolution_y=h;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG';scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.render.film_transparent=False
def render(scene,path):
    scene.render.filepath=str(OUT/'renders'/path);bpy.ops.render.render(write_still=True)
def camera(name,pos,target,lens=48,ortho=None):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(o);o.location=Vector(pos);o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01
    if ortho:d.type='ORTHO';d.ortho_scale=ortho
    return o
facts={'mode':'DESIGN / ASSET REVIEW — реальные существующие 3D-ассеты, не новый production и не игровой кадр','approval':'Владелец ещё не согласовал полный дизайн; v3/v4 не приняты. Production остановлен.','noNewModelsOrProductionExports':True,'renderEngine':'Cycles CPU2threads,24samples,denoise; cameras/lights adjusted in memory only; no source saved','sources':[],'renders':{},'requiresSeparateProduction':['Полноценные Idle/Aim/Fire/Reload с взаимодействием кистей и затвора','Доведённая ADS-эргономика, оптический прицел/целик если выбран дизайн','LOD/коллизии/third-person хват/игровой импорт и свет','Женский body, другие типы тела/головы, варианты одежды и модульная совместимость','Полный редактор внешности и его реальные наборы вариантов; один мужской одетый body его не обеспечивает']}
J(OUT/'WIP_CHECKPOINT.json',{'status':'PRODUCTION STOPPED; сохранён WIP без приёмки и без FBX v4','sourceWip':rel(FP/'source/realism-fp-v4.blend'),'sourceSHA256':sha(FP/'source/realism-fp-v4.blend'),'contracts':[rel(FP/p) for p in ['MATERIALS.json','CAMERA_AND_SOCKETS.json','POSES.json','source/production-report.json','source/material-adjustments.json']],'existingWipPreviews':[rel(FP/'preview'/p) for p in ['v3-baseline-daylight.png','v4-fp-daylight.png','v4-grip-inspection.png']],'lastProductionProcess':'build_v4.py exit0; no production process left running','next':'Design-only actual-asset review here; implementation only after owner approval'})
bpy.ops.wm.open_mainfile(filepath=str(FP/'source/realism-fp-v4.blend'),use_scripts=False)
scene=bpy.context.scene;configure(scene,1440,810)
# Keep the verified source v4 daylight and color management. The previous
# close 450/160/250W area-light override washed out actual source colors.
arms=[bpy.data.objects[n] for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']];gun=[bpy.data.objects[n] for n in ['M700_Rifle_LOD0','M700_ReceiverRail']];root=bpy.data.objects['WeaponRoot'];rig=bpy.data.objects['FP_ArmsRig'];fp=bpy.data.objects['FP_Camera'];scene.camera=fp
fp.location=(0,0,0);fp.data.clip_start=.025;fp.data.sensor_fit='VERTICAL';fp.data.lens=fp.data.sensor_height/(2*math.tan(math.radians(70)/2))
render(scene,'fp_hip_existing_v4.png')
facts['renders']['fp_hip_existing_v4.png']={'kind':'FP hip, existing v4 WIP geometry/materials','verticalFovDegrees':math.degrees(fp.data.angle_y),'near':.025,'size':[1440,810],'productionChanges':False}
root_before=root.location.copy();rig_before=rig.location.copy();ads=bpy.data.objects['ADS'];bpy.context.view_layer.update();p=U(ads.matrix_world.translation);delta=Vector((-p.x,-p.y,0));root.location+=B(delta);rig.location+=B(delta);bpy.context.view_layer.update()
render(scene,'fp_ads_socket_review.png')
facts['renders']['fp_ads_socket_review.png']={'kind':'ADS socket alignment review only, same existing geometry','verticalFovDegrees':math.degrees(fp.data.angle_y),'near':.025,'commonRootShiftUnity':list(delta),'ADSafterShiftUnity':list(U(ads.matrix_world.translation)),'limitations':'Нет целика/оптического прицела и authored ADS clip; статичное совмещение уже существующего сокета с камерой. Производственная ADS/shoulder-эргономика не утверждена.'}
root.location=root_before;rig.location=rig_before;bpy.context.view_layer.update()
for o in arms:o.hide_render=True
bpy.data.objects['V4_DaylightSun'].rotation_euler=Vector((-.7,.3,-1.0)).to_track_quat('-Z','Y').to_euler()
scene.camera=camera('ReviewRifleSide',B((1.7,-.215,.629)),B((.17,-.215,.629)),ortho=1.25)
render(scene,'m700_side_existing_asset.png')
facts['renders']['m700_side_existing_asset.png']={'kind':'Orthographic right side of actual CC0 mesh, no imagined attachments','hiddenForReview':'arms only','weaponGeometryChanged':False}
for o in arms:o.hide_render=False
scene.camera=camera('ReviewMaterialCloseup',B((.80,.08,.32)),B((.15,-.20,.53)),48)
render(scene,'materials_existing_closeup.png')
facts['renders']['materials_existing_closeup.png']={'kind':'Existing wood/metal/fingerless glove/cloth material closeup','materialProductionChanged':False,'sourceVersion':'v4 WIP roughness, M700 original maps'}
facts['sources'].append({'id':'FP-v4-WIP','blend':rel(FP/'source/realism-fp-v4.blend'),'sha256':sha(FP/'source/realism-fp-v4.blend'),'geometry':metrics(arms+gun),'rigBones':{'FP_ArmsRig':len(rig.data.bones),'M700_WeaponRig':len(bpy.data.objects['M700_WeaponRig'].data.bones)},'rights':'Руки — заказная модель владельца, подтверждение23.10.2026; M700 Stein Games CC0 1.0','weaponLicense':rel(REPO/'assets-source/art-sample/realism-yard-v1/vendor/stein-m700/PROVENANCE.md'),'materialContract':rel(FP/'MATERIALS.json'),'textureSizes':'M700 C/MAOR/N исходные2K; ткань arm color/normal/MS4K, trim color1K, skin/gloves2K. Без upscaling.','limitations':['v4 FBX не экспортирован; source WIP','Оружие fixed magazine; нет смены выпадающего магазина','Реальный BOLT существует, полноценное движение кистей не готово','Rig48bones/8influences и native pose ещё требуют согласования/проверки']})
J(OUT/'ASSET_FACTS.json',facts)
# Existing prepared preview contains the real full source FBX and its restored
# original material graphs. It is opened read-only and never resaved.
charblend=CHAR/'preview/owner-kolya-v1-fbx-preview.blend';bpy.ops.wm.open_mainfile(filepath=str(charblend),use_scripts=False)
scene=bpy.context.scene;configure(scene,1320,1500,20)
body=[o for o in bpy.data.objects if o.type=='MESH' and len(o.data.vertices)>10000]
for view,pos in [('front',(4,0,1.05)),('three_quarter',(3.5,-2.3,1.30)),('back',(-4,0,1.05))]:
    scene.camera=camera('DesignReviewCharacter_'+view,pos,(0,0,.93),ortho=2.32)
    render(scene,'character_'+view+'_existing.png')
    facts['renders']['character_'+view+'_existing.png']={'kind':'Actual existing single male dressed mesh, unmodified bind pose','sourcePreview':rel(charblend),'view':view,'size':[1320,1500],'newVariant':False}
rigs=[o for o in bpy.data.objects if o.type=='ARMATURE']
facts['sources'].append({'id':'owner-kolya-v1','originalBlend':rel(CHAR/'source/VaranBan_KolyaGastroler/KolaGastroler.blend'),'originalSHA256':sha(CHAR/'source/VaranBan_KolyaGastroler/KolaGastroler.blend'),'renderedExistingPreview':rel(charblend),'previewSHA256':sha(charblend),'geometry':metrics(body),'previewRigBones':{o.name:len(o.data.bones) for o in rigs},'heightMetres':1.8488186,'previewRootScale':.01,'materials':10,'textureSizes':{'files':28,'2048x2048':21,'4096x4096':6,'1024x1024':1},'rights':'Владелец23.10.2026: «Наша/заказная модель, права есть»; публичная лицензия не заявлена','provenance':rel(CHAR/'ASSET_PASSPORT.md'),'providedVariants':1,'providedAnimations':0,'limitations':['Один мужской body в готовой одежде/капюшоне/противогазе, не набор сменной одежды','Полноценный редактор внешности/женское тело/другие лица не следуют из наличия этой модели','Нет готовых clips, LOD и подтверждённой модульной совместимости','Статичный asset review не является runtime или подтверждением деформаций']})
facts['renderSHA256']={str(p.relative_to(OUT)):sha(p) for p in sorted((OUT/'renders').glob('*.png'))}
J(OUT/'ASSET_FACTS.json',facts)
print('DESIGN_ACTUAL_ASSET_RENDERS_READY')
