"""Обогащает manifest офлайн фактами FBX/файлов; ничего не импортирует в Unity."""
import hashlib,json,math,sys,importlib.util
from pathlib import Path
OUT=Path(__file__).resolve().parent

def sha(path):
 h=hashlib.sha256()
 with path.open('rb') as f:
  for block in iter(lambda:f.read(1048576),b''):h.update(block)
 return h.hexdigest()

def finalize():
 spec=importlib.util.spec_from_file_location('inspect_fbx_hands',OUT/'inspect_fbx.py');mod=importlib.util.module_from_spec(spec);spec.loader.exec_module(mod)
 fbx=[mod.inspect(OUT/'exports'/f'FP_{side}Hand_3LOD.fbx') for side in ['Left','Right']]
 (OUT/'fbx_geometry_inspection.json').write_text(json.dumps(fbx,ensure_ascii=False,indent=2)+'\n')
 path=OUT/'manifest.json';d=json.loads(path.read_text());d['state']='Экспортировано; офлайн просмотрено; Unity/игра не проверены';d['asset']='S3 FP-руки в перчатках';d['unityVerified']=False
 d['limitations']=['Нет skeleton, finger skinning и отдельной анимации пальцев: текущие LeftArm/RightArm transforms двигают всю руку.','Рукав и перчатка остаются одной сеткой/материалом; модульное переодевание не произведено.','Сохранён открытый C-хват. Посадка еды/бутылки/медпакета и окклюзия требуют проверки в Unity.','Анатомические опоры приближённые. После импорта сверить wrist origin, оси и масштаб предметов.','Left: один микроконтакт с 4 смежными гранями, boundaryEdges0; Right: nonManifoldEdges0. Детали в offlineInspection.','Локальный source albedo-дефект Left исправлен UV-проекцией на соседнюю кожу; в макрокадре возможен светлый atlas-переход.','Экспорт и офлайн рендер не равны Unity-импорту, проверке в игре или принятию владельцем.']
 for h in d['hands'].values():h['customNormals']='Пересчитаны от конечной геометрии после анатомического поворота; tangent-space normal texture сохранена'
 d['offlineInspection']={'fbxGeometryFile':'fbx_geometry_inspection.json','boundaryEdges':{'Left':[0,0,0],'Right':[0,0,0]},'nonManifoldEdges':{'Left':[1,1,1],'Right':[0,0,0]},'knownContact':{'hand':'Left','canonicalRegion':'Основание пальцев/край перчатки','centerMetres':[.004277741,-.000111458,.089270759],'lengthMetres':.0000892,'adjacentFaces':4,'visibleGapObserved':False},'units':'Во всех 3LOD FBX raw geometry совпадает с canonical metre bounds; UnitScaleFactor=100, +Y-up/+Z-distal, UV0/normal channels присутствуют','skinUvRepair':{'LeftSourceFaces':152,'LeftLodFaces':[10,4,1],'centerMetres':[.0256,.0152,.176],'radiusMetres':.007,'sourceBitmapEdited':False},'gameplay':'Не запускался'}
 d['productionScript']={'path':'produce_hands.py','sha256':sha(OUT/'produce_hands.py'),'blender':'4.5.15 LTS','threads':2}
 files=[OUT/'FPHands_Production.blend']+sorted((OUT/'exports').glob('*'))+sorted((OUT/'textures').glob('*'))+sorted((OUT/'renders').glob('*.png'))
 d['files']=[{'path':str(p.relative_to(OUT)),'bytes':p.stat().st_size,'sha256':sha(p)} for p in files if p.is_file()]
 path.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
 return d
if __name__=='__main__':finalize()
