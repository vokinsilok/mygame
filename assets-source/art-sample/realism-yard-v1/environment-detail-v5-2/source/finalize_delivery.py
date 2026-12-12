"""Record the bounded source delivery; never writes active Unity assets."""
import hashlib
import json
import shutil
from pathlib import Path

ROOT=Path(__file__).resolve().parents[5]
OUT=Path(__file__).resolve().parents[1]
ACTIVE=ROOT/'apps/unity/DevGame/Assets/DevGame/S3/Content/Approved/EnvironmentV5'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def rel(p):return p.relative_to(ROOT).as_posix()
def savejson(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
fields=json.loads((OUT/'FIELD_PARAMETERS.json').read_text())
geo=json.loads((OUT/'GEOMETRY.json').read_text())
geo['water']='No new water meshes; supplied32m yard has empty intersection with S2water x[-10,0]/z[28,39]. Retain active GateApproach water-cut and existing S2 surface.'
savejson(OUT/'GEOMETRY.json',geo)
shutil.copyfile(ACTIVE/'SourceContract/WALL_UV3_CONTRACT.md',OUT/'WALL_UV3_CONTRACT.md')
files=[]
for path,suffix,encoding in [
 ('textures/Ground_PhotoGravel_BaseColor_2048.png','Textures/Ground_PhotoGravel_BaseColor_2048.png','sRGB / Repeat'),
 ('textures/Ground_CompactedGrayGravel_Normal.png','Textures/Ground_CompactedGrayGravel_Normal.png','NormalMap OpenGL / Linear / Repeat'),
 ('textures/Ground_MacroColor_512.png','Textures/Ground_MacroColor_512.png','sRGB / Clamp'),
 ('textures/Ground_CompactionWetness_512.png','Textures/Ground_CompactionWetness_512.png','Linear RGBA / Clamp / retain alpha'),
 ('textures/Wall_PhotoWeatheringColor_1024.png','Textures/Wall_PhotoWeatheringColor_1024.png','sRGB / Clamp'),
 ('textures/Wall_SourceAwareWeatheringMask_1024.png','Textures/Wall_SourceAwareWeatheringMask_1024.png','Linear RGBA / Clamp / retain alpha'),
 ('shaderdelta/GroundDetailV5.shader','Shaders/GroundDetailV5.shader','same shader name'),
 ('shaderdelta/WallWeatheringV5.shader','Shaders/WallWeatheringV5.shader','same shader name'),
 ('export/GroundRelief_32m_v5.fbx','Models/GroundRelief_32m_v5.fbx','same16node names / UV0 atlas32m / metre basis / noCollider')]:
    p=OUT/path;before=ACTIVE/suffix
    files.append({'source':rel(p),'activeTargetSuffix':suffix,'bytes':p.stat().st_size,'sha256':sha(p),
                  'previousActiveSHA256':sha(before),'changed':sha(p)!=sha(before),'import':encoding})
savejson(OUT/'DELIVERY.json',{'version':'5.2','pathBase':'repo-root','activePayloadWritten':False,'unityInvoked':False,
    'runtimeFiles':len(files),'files':files,
    'groundMaterialParameters':{'_TileMeters':6.75,'_BumpScale':.85,'_MacroMean':fields['groundMacroMeanLinearRGB'],
      '_DetailMean':fields['groundDetailMeanLinearRGB'],'_AtlasSizeMeters':32,'_AtlasMinMeters':[-16,-16,0,0]},
    'wallMaterialParameters':{'_WeatheringMean':fields['wallColorMeanLinearRGB'],'_WeatheringEnabled':1},
    'retainedGroundMaps':['Ground_CompactedGrayGravel_Roughness.png','Ground_CompactedGrayGravel_MetallicSmoothness.png','Ground_CompactedGrayGravel_AO.png'],
    'preserve':'Existing GUID/meta, importer basis and negative-X Yard transform, UV3 wall meshes, clean/worn PBR, exclusions, GateApproach water-cut and gameplay collider',
    'suggestedRendererDisable':['GEO_Ground_GravelScatter_0','GEO_Ground_GravelScatter_1','GEO_Ground_GravelScatter_2'],
    'scatterReason':'Old0.018–0.075m scatter at−.035m becomes partly buried by relief and reads as dark angular top faces; no replacement layer supplied.'})
manifest=[{'file':p.relative_to(OUT).as_posix(),'bytes':p.stat().st_size,'sha256':sha(p)}
          for p in sorted(OUT.rglob('*')) if p.is_file() and p.name!='MANIFEST_SHA256.json']
savejson(OUT/'MANIFEST_SHA256.json',{'version':'5.2','files':manifest})
print('Delivery v5.2:',len(files),'runtime files;',geo['totalVertices'],'vertices /',geo['totalTriangles'],'triangles;',len(geo['chunks']),'chunks')
print('FBX SHA:',geo['sha256'])
