"""Blender CPU2: source UV diagnosis and small standalone measured ground."""
import bpy
import hashlib
import json
import math
import time
from pathlib import Path
import numpy as np

ROOT=Path(__file__).resolve().parents[5]
OUT=Path(__file__).resolve().parents[1]
TEX=OUT/'textures'
EXPORT=OUT/'export';EXPORT.mkdir(exist_ok=True)
P=json.loads((OUT/'FIELD_PARAMETERS.json').read_text())
FBX=ROOT/'assets-source/art-sample/realism-yard-v1/environment/export/RealismYard_v1.fbx'
start=time.time()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def savejson(name,data):(OUT/name).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.context.scene.render.threads_mode='FIXED';bpy.context.scene.render.threads=2
source_sha=sha(FBX)
bpy.ops.import_scene.fbx(filepath=str(FBX),use_image_search=False)
diagnosis=[]
for name in ['GEO_Ground_HeroYard','GEO_Ground_GateApproach']:
    ob=bpy.data.objects[name];me=ob.data;layer=me.uv_layers.active
    errors=[];uvs=[]
    for li,loop in enumerate(me.loops):
        p=ob.matrix_world@me.vertices[loop.vertex_index].co
        expected=((p.x+16)/32,(-p.y+16)/32)
        uv=layer.data[li].uv
        errors.append(max(abs(uv[0]-expected[0]),abs(uv[1]-expected[1])))
        uvs.append(tuple(uv))
    diagnosis.append({'mesh':name,'uvLayer':layer.name,'loops':len(errors),'maxAtlasUVError':max(errors),
        'uvRange':[[min(v[k] for v in uvs),max(v[k] for v in uvs)] for k in range(2)],
        'mapping':'UV0=((yardX+16)/32,(yardZ+16)/32); v4 _MacroTex ST=1,0 applies correctly on hero mesh. Approach extends below V0, so v4 Repeat wrongly wraps the atlas there.'})
savejson('UV_DIAGNOSIS.json',{'sourceFBX_SHA256':source_sha,'ground':diagnosis,
    'v4ReadyMaterial':'MacroTex and MacroMask are assigned; both ST scale1/offset0; macro color sRGB and mask Linear, alpha preserved.',
    'finding':'Hero-yard UV0 and ST are valid; absence of prominent puddles is not proven as a UV0 failure. V4 wetness>.4 covers only2.207% and >.6 only0.381%. GateApproach has V<0 and Repeat: concrete bounded sampling defect, fixed by saturate(rawAtlas) in v5.',
    'v5Fix':'Explicit raw UV0 for macro; derive physical detail from authored32m atlas instead of worldXZ; clamp atlas; therefore placement/rotation/ST do not move material off the mesh. Stronger wetness field + damp color + compacted normal/geometry.'})
assert all(a['maxAtlasUVError']<1e-5 for a in diagnosis),diagnosis
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)

def image(path):
    im=bpy.data.images.load(str(path),check_existing=False);im.colorspace_settings.name='Non-Color'
    a=np.empty(im.size[0]*im.size[1]*4,dtype=np.float32);im.pixels.foreach_get(a)
    return a.reshape(im.size[1],im.size[0],4)
h=image(TEX/'Gravel_Displacement_FilteredForMesh_2048.png')[:,:,0]
fields=image(TEX/'Ground_CompactionWetness_512.png')
low,high=[float(np.quantile(h,q)) for q in [.025,.975]]
def bilinear(a,u,v,repeat=False):
    height,width=a.shape[:2]
    u=u%1 if repeat else min(.999999,max(0,u))
    v=v%1 if repeat else min(.999999,max(0,v))
    xf=u*width-.5;yf=v*height-.5
    x0=math.floor(xf);y0=math.floor(yf);fx=xf-x0;fy=yf-y0
    def at(x,y):return a[y%height,x%width] if repeat else a[min(height-1,max(0,y)),min(width-1,max(0,x))]
    return (at(x0,y0)*(1-fx)+at(x0+1,y0)*fx)*(1-fy)+(at(x0,y0+1)*(1-fx)+at(x0+1,y0+1)*fx)*fy
def height_at(x,z):
    data=bilinear(fields,(x+16)/32,(z+16)/32)
    measured=float(bilinear(h,x/2.25,z/2.25,True))
    measured=min(1,max(0,(measured-low)/max(.001,high-low)))
    comp,wet=float(data[0]),float(data[3])
    relief=.008+.020*measured*(1-.75*comp)*(1-.90*wet)
    edge=min(1,max(0,(16-max(abs(x),abs(z)))/.45))
    return -.036+edge*(.002+relief)
def excluded(x,z):return any(a<=x<=c and b<=z<=d for a,b,c,d in P['staticExclusionsXZ_m'])

mat=bpy.data.materials.new('Yard_GravelWet')
mat.diffuse_color=(.38,.38,.36,1)
objects=[];spacing=.125;count=64
for cz in range(4):
    for cx in range(4):
        x0=-16+cx*8;z0=-16+cz*8
        vv=[];ff=[]
        for j in range(count+1):
            for i in range(count+1):
                x=x0+i*spacing;z=z0+j*spacing
                vv.append((x,-z,height_at(x,z)))
        for j in range(count):
            for i in range(count):
                x=x0+(i+.5)*spacing;z=z0+(j+.5)*spacing
                if excluded(x,z):continue
                a=j*(count+1)+i
                ff.append((a,a+count+1,a+count+2,a+1))
        if not ff:continue
        used=sorted({i for f in ff for i in f});remap={old:new for new,old in enumerate(used)}
        verts=[vv[i] for i in used];faces=[tuple(remap[i] for i in f) for f in ff]
        me=bpy.data.meshes.new(f'GroundRelief_8m_{cx}_{cz}')
        me.from_pydata(verts,[],faces);me.update()
        uv=me.uv_layers.new(name='YardAtlas32m');detail=me.uv_layers.new(name='DetailMetres2_25m')
        for polygon in me.polygons:
            polygon.use_smooth=True
            for li in polygon.loop_indices:
                p=me.vertices[me.loops[li].vertex_index].co
                uv.data[li].uv=((p.x+16)/32,(-p.y+16)/32)
                detail.data[li].uv=(p.x/2.25,-p.y/2.25)
        ob=bpy.data.objects.new('GEO_Ground_V5_Relief_'+f'{cx}_{cz}',me)
        bpy.context.scene.collection.objects.link(ob);me.materials.append(mat);objects.append(ob)
bpy.context.scene.unit_settings.system='METRIC';bpy.context.scene.unit_settings.scale_length=1
bpy.ops.object.select_all(action='DESELECT')
for ob in objects:ob.select_set(True)
bpy.context.preferences.filepaths.save_version=0
blend=OUT/'source/GroundRelief_v5.blend';bpy.ops.wm.save_as_mainfile(filepath=str(blend))
export=EXPORT/'GroundRelief_32m_v5.fbx'
bpy.ops.export_scene.fbx(filepath=str(export),use_selection=True,object_types={'MESH'},apply_unit_scale=True,
    apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=False,
    mesh_smooth_type='FACE',use_tspace=True,path_mode='RELATIVE',embed_textures=False,add_leaf_bones=False,bake_anim=False)
reports=[]
for ob in objects:
    ob.data.calc_loop_triangles()
    reports.append({'node':ob.name,'vertices':len(ob.data.vertices),'triangles':len(ob.data.loop_triangles),
                    'heightRange_m':[min(v.co.z for v in ob.data.vertices),max(v.co.z for v in ob.data.vertices)],
                    'normalsUpMinimum':min(p.normal.z for p in ob.data.polygons)})
assert max(r['vertices'] for r in reports)<65535
assert all(r['normalsUpMinimum']>0 for r in reports)
assert sha(FBX)==source_sha
savejson('GEOMETRY.json',{'mesh':str(export.relative_to(ROOT)),'sha256':sha(export),'bytes':export.stat().st_size,
    'editableSource':str(blend.relative_to(ROOT)),'coordinateSpace':'Unity metres X/Z/height, authored Blender(X,-Z,H), same export axes as original yard',
    'tileMeters':2.25,'gridMeters':spacing,'heightFilteredInputQuantiles025_975':[low,high],
    'sourceFBXUnchanged':True,'collision':'none; visual relief only. Existing gameplay collision retained by integrator.',
    'water':'No water meshes; integrator must cut supplied16chunks against S2waterBounds. Existing S2 surface must not be covered.',
    'groundIntegration':'Replace/disable GEO_Ground_HeroYard renderer under these meshes; retain its gameplay collider. Exclude building, service steps, ramp/drain already cut. Outer boundary meets source hero height-.036m.',
    'chunks':reports,'totalVertices':sum(r['vertices'] for r in reports),'totalTriangles':sum(r['triangles'] for r in reports),
    'seconds':round(time.time()-start,3),'status':'Source geometry written and upward normals controlled; Unity/import/render not performed'})
print('V5 geometry',sum(r['vertices'] for r in reports),'verts',sum(r['triangles'] for r in reports),'triangles',export.stat().st_size,'bytes')
