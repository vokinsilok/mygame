"""Bounded production inspection of exported files; no Unity or gameplay tests."""
import bpy,json,sys
from pathlib import Path
OUT=Path(__file__).resolve().parent
models=json.loads((OUT/'MODELS.json').read_text());rows=[]
ONLY=set(sys.argv[sys.argv.index('--')+1:]) if '--' in sys.argv else set()
for name,row in models.items():
    if 'fbx' not in row:continue
    if ONLY and name not in ONLY:continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(OUT/row['fbx']))
    meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
    lod0=next(o for o in meshes if o.name==name+'_LOD0');lod1=next(o for o in meshes if o.name==name+'_LOD1')
    points=[lod0.matrix_world@v.co for v in lod0.data.vertices]
    lo=[min(p[i] for p in points) for i in range(3)];hi=[max(p[i] for p in points) for i in range(3)]
    expected=row['boundsBlenderZUp'];error=max(abs(a-b) for side,actual in [('min',lo),('max',hi)] for a,b in zip(actual,expected[side]))
    if error>.00002:raise ValueError(name+' FBX metric bounds changed '+str(error))
    fbx={'renderMeshes':len(meshes),'lod0Vertices':len(lod0.data.vertices),'lod1Vertices':len(lod1.data.vertices),'maxBoundsReadbackErrorMetres':error,'materialNames':sorted(m.name for m in lod0.data.materials if m)}
    bpy.ops.wm.open_mainfile(filepath=str(OUT/row['source']),use_scripts=False)
    missing=[bpy.path.abspath(im.filepath) for im in bpy.data.images if im.source=='FILE' and not Path(bpy.path.abspath(im.filepath)).is_file()]
    if missing:raise FileNotFoundError(name+' source texture references '+repr(missing))
    rows.append({'itemType':name,'fbxReadback':fbx,'sourceTextureReferencesResolved':True,'unityImported':False})
path=OUT/'EXPORT_INSPECTION.json'
if path.exists() and ONLY:
    old=json.loads(path.read_text())['rows'];rows=[r for r in old if r['itemType'] not in ONLY]+rows
path.write_text(json.dumps({'application':bpy.app.version_string,'rows':rows,'scope':'offline export/source reopen only; not gameplay or T3 gate'},ensure_ascii=False,indent=2)+'\n')
print('EXPORT_INSPECTION_READY',len(rows),flush=True)
