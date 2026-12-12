"""Версионирует новый статичный эталон и сохраняет происхождение каждого использованного ассета."""
from pathlib import Path
import json,hashlib,shutil
from PIL import Image,ImageDraw,ImageFont
R=Path('assets-source/visual-slice/characters');P=R/'realism-v1';D=Path('work/tools/human-realism/data');W=Path('work/visual-slice-characters/realism-v1');T=Path('work/tools/human-realism/downloads')
sha=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
(P/'source').mkdir(exist_ok=True);(P/'licenses').mkdir(exist_ok=True);(P/'source-assets').mkdir(exist_ok=True)
for name in ['build_realism.py','verify_realism.py','render_topology.py']:shutil.copyfile(W/name,P/'source'/name)
for a,b in [('LICENSE-2.0.18.md','MPFB-LICENSE.md'),('LICENSE.ASSETS.md','CC0-1.0-Universal.txt'),('LICENSE.CODE.md','MPFB-GPL-3.0.txt')]:shutil.copyfile(T/a,P/'licenses'/b)
selected=['skins/middleage_caucasian_male','eyes/high-poly','eyes/materials','eyebrows/eyebrow009','hair/short01','clothes/male_casualsuit05']
ledger=[]
for folder in selected:
 src=D/folder;dest=P/'source-assets'/folder;dest.mkdir(parents=True,exist_ok=True)
 # Воспроизводящие mesh/mhclo/mhmat; используемые PNG уже в textures.
 for f in sorted(src.iterdir()):
  if f.suffix in ['.obj','.mhclo','.mhmat']:
   if folder=='eyes/materials' and f.name!='brown.mhmat':continue
   shutil.copyfile(f,dest/f.name)
   ledger.append({'source':str(f.relative_to(D)),'stored':str((dest/f.name).relative_to(P)),'license':'CC0-1.0','sha256':sha(f),'license_evidence':'CC0 release header in selected mhclo/mhmat; official System Assets table'})
base=Path('work/tools/human-realism/profile/extensions/user_default/mpfb/data/3dobjs/base.obj');shutil.copyfile(base,P/'source-assets/HM08-base.obj')
ledger.append({'source':'MPFB 2.0.18 bundled data/3dobjs/base.obj','stored':'source-assets/HM08-base.obj','license':'CC0-1.0','sha256':sha(base),'license_evidence':'MPFB LICENSE section C; LICENSE.ASSETS.md'})
provenance={'task':'REALISM-CHAR-001','date':'2026-10-22','tool':{'name':'MPFB','version':'2.0.18','blender':'4.5.15 LTS','url':'https://extensions.blender.org/download/sha256:c075b3e9b94b8e5556a5f03f4653602d02ea306de08126e8f55ed6dee28a2dad/add-on-mpfb-v2.0.18.zip','sha256':sha(T/'mpfb-2.0.18.zip'),'published_hash_verified':True,'min_blender':'4.2.0','isolated_resources':'work/tools/human-realism/profile','code_license':'GPL-3.0-or-later','asset_license':'CC0-1.0'},'system_pack':{'urls':['https://files2.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip','https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip'],'sha256_observed':sha(T/'makehuman_system_assets_cc0.zip'),'published_checksum_available':False,'zip_crc_verified':True,'evidence_url':'https://static.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html'},'assets':ledger,'original_texture_ledger':json.loads((P/'author-build.json').read_text())['textures'],'our_contribution':['Параметры и малые morph targets лица/телосложения, масштаб до 1.8 м','Сборка/fit проверенных CC0 частей и статичного export','UV-перекраска нижней рубашки в charcoal, оттенок волос','Собственные micro normal/roughness/metallic-smoothness карты и материалная настройка','Толщина краёв ткани, отдельная tear-film/cornea аппроксимация','Студия, реальные рендеры/топология, проверки/передача'],'not_our_original_sculpt':['HM08 base topology','Core skin diffuse','Core eyes/eyebrows/hair/clothes meshes and source texture maps'],'references':{'approved_concept':'assets-source/visual-proposals/VIS-DIR-001/char-v1/CHAR-001-v1-turnaround.png','official_tarkov_page':'https://store.steampowered.com/app/3932890/Escape_from_Tarkov/','image_access_limit':'Официальный сайт вернул 403; primary Steam page прочитана, media URLs не отобразились через web tool. Визуальное сопоставление с недоступными официальными кадрами не заявляется; нужен отдельный доступный первичный просмотр через куратора.'}}
(P/'PROVENANCE.json').write_text(json.dumps(provenance,ensure_ascii=False,indent=2))
bindings=[
 {'material':'RealismMale_Source.body','shader':'Standard','mode':'Opaque','albedo':'textures/middleage_lightskinned_male_diffuse.png','normal':'textures/DevGame_skin_micro_normal.png','normal_scale':.35,'metallic_smoothness':'textures/DevGame_skin_metallic_smoothness.png','note':'Standard не воспроизводит SSS Cycles; проверить цвет/шероховатость в целевом свете'},
 {'material':'RealismMale_Source.high-poly','shader':'Standard','mode':'Opaque','albedo':'textures/brown_eye.png','smoothness':.78},
 {'material':'RealismMale_Source.eyebrow009','shader':'Standard','mode':'Cutout','albedo':'textures/eyebrow009.png','cutoff':.3,'smoothness':.3,'double_sided_required':True},
 {'material':'RealismMale_Source.short01','shader':'Standard','mode':'Cutout','albedo':'textures/DevGame_short01_darkbrown_albedo.png','cutoff':.3,'smoothness':.2,'double_sided_required':True,'note':'Выбор Cull/карточек проверяет интегратор на Built-in; новый renderer не требуется'},
 {'material':'RealismMale_Source.male_casualsuit05','shader':'Standard','mode':'Opaque','albedo':'textures/DevGame_casual05_charcoal_shirt_diffuse.png','normal':'textures/male_casualsuit05_normal.png','normal_scale':1,'occlusion':'textures/male_casualsuit05_ao.png','metallic_smoothness':'textures/DevGame_jacket_metallic_smoothness.png'},
 {'material':'DevGame_Cornea_TearFilm_Approx','shader':'Standard (Specular setup)','mode':'Transparent','color_rgba':[1,1,1,.025],'specular_rgb':[.025,.025,.025],'smoothness':.965,'note':'Явный fallback тонкой tear-film оболочки без рефракции. Не оставлять default opaque FBX material: он закроет глаз. До настройки допустимо скрыть только cornea export mesh, оставив sclera/iris. Это не проверенный Unity shader.'}
]
(P/'MATERIAL_BINDING.json').write_text(json.dumps({'renderer':'Unity Built-in','verified_in_unity':False,'albedo_sRGB':True,'data_maps_linear':True,'normal_import_type':'NormalMap','metallic_smoothness_channels':'R=metallic, A=1-roughness','bindings':bindings},ensure_ascii=False,indent=2))
# Сравнение — три явно названные стадии, без заявления одинаковой студии между старыми/новыми изображениями.
canvas=Image.new('RGB',(2200,1150),'#192026');dr=ImageDraw.Draw(canvas);font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',25)
items=[(Path('assets-source/visual-proposals/VIS-DIR-001/char-v1/CHAR-001-v1-turnaround.png'),'Утверждённое 2D-направление'),(R/'v2/male/male_head_detail.png','Отклонённая 3D v2'),(P/'portrait.png','Новая MPFB-based 3D-проба')]
for i,(path,label) in enumerate(items):
 im=Image.open(path).convert('RGB');im.thumbnail((700,970));x=i*733;canvas.paste(im,(x+(733-im.width)//2,90));dr.text((x+15,25),label,font=font,fill='#f0e9d8')
dr.text((20,1090),'Студии различаются. Справа — реальный Blender render; это не Unity screenshot и не owner approval.',font=font,fill='#bdc9ce')
canvas.save(P/'comparison-concept-rejected-new.png')
# Временный backup исходника и лишние прежние текстуры остаются в work, не среди импорта.
backup=P/'REALISM-CHAR-001-source.blend1'
if backup.exists():shutil.move(str(backup),str(W/'history-before-final'/'latest-source-backup.blend1'))
print('Provenance entries',len(ledger),'material bindings',len(bindings))
