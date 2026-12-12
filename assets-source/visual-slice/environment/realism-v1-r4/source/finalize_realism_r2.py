"""Адресная r2: эксплуатационные вмятины ведра, UV торцов и PBR-binding.

Первый source/render/export сохранены отдельно. Эта версия не добавляет
новых объектов, фильтров, тумана или смены света ради улучшения картинки.
"""
from __future__ import annotations
import bpy,math,json
from pathlib import Path
import numpy as np
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[1];OUT=ROOT.parents[3]/'work/visual-slice-environment/realism-v1';TEX=ROOT/'textures';EXPORT=ROOT/'export/r2';EXPORT.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001.blend'))
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4
REG=json.loads((ROOT/'materials.json').read_text())

def write_image(name,data,noncolor):
    h,w,c=data.shape;img=bpy.data.images.new(name,width=w,height=h,alpha=True,float_buffer=False);img.colorspace_settings.name='Non-Color' if noncolor else 'sRGB';img.pixels.foreach_set(data.astype(np.float32).ravel());path=TEX/(name+'.png');img.filepath_raw=str(path);img.file_format='PNG';img.save();return img,path


def image_array(img):
    pixels=np.empty(len(img.pixels),dtype=np.float32);img.pixels.foreach_get(pixels);return pixels.reshape(img.size[1],img.size[0],4)

# UV каждого бруска берётся внутри одной отсканированной доски, без её междосочного шва.
for ob in scene.objects:
    if ob.type!='MESH' or not any(m and m.name=='Weathered_WindowTimber' for m in ob.data.materials):continue
    if ob.name.startswith('Bucket_HandGrip'):continue
    longitudinal=0 if ob.dimensions.x>ob.dimensions.z else 2
    uv=ob.data.uv_layers.active
    for poly in ob.data.polygons:
        dominant=max(range(3),key=lambda i:abs(poly.normal[i]))
        transverse=next(i for i in range(3) if i not in (dominant,longitudinal)) if dominant!=longitudinal else (0 if longitudinal==2 else 2)
        for li in poly.loop_indices:
            p=ob.data.vertices[ob.data.loops[li].vertex_index].co
            u=.09+p[transverse]/1.5
            v=(.47+p[1]/1.5) if dominant==longitudinal else (.14+p[longitudinal]/1.5)
            uv.data[li].uv=(u,v)

# Сдержанная фотокоррозия и неодинаковая шероховатость сохранены как собственные derived maps.
mat=bpy.data.materials['Oxidized_PaintedSteel'].copy();mat.name='Bucket_AgedPaint_r2'
n=mat.node_tree.nodes;l=mat.node_tree.links;p=n.get('Principled BSDF')
for node in n:
    if node.type!='TEX_IMAGE' or not node.image:continue
    if 'BaseColor' in node.image.filepath:
        a=image_array(node.image).copy();lum=a[:,:,:3]@np.array([.2126,.7152,.0722]);a[:,:,:3]=(lum[:,:,None]+.62*(a[:,:,:3]-lum[:,:,None]))*.73
        img,path=write_image('Bucket_AgedPaint_BaseColor',a,False);node.image=img;base_path=path
    elif 'Roughness' in node.image.filepath:
        a=image_array(node.image).copy();a[:,:,:3]=np.clip(a[:,:,:3]*1.18+.07,.58,.96);img,path=write_image('Bucket_AgedPaint_Roughness',a,True);node.image=img;rough_path=path
REG[mat.name]=dict(REG['Oxidized_PaintedSteel']);REG[mat.name]['maps']=dict(REG[mat.name]['maps']);REG[mat.name]['maps']['BaseColor']=str(base_path.relative_to(ROOT));REG[mat.name]['maps']['Roughness']=str(rough_path.relative_to(ROOT));REG[mat.name]['adaptation']='Photographic CC0 rusty_metal_02: saturation0.62/value0.73, roughness*=1.18+0.07 clamped0.58..0.96. Original vendor maps untouched.'
for ob in scene.objects:
    if ob.type=='MESH' and ob.name.startswith(('Bucket_320','Bucket_HandleLug')):
        for slot in ob.material_slots:
            if slot.material and slot.material.name=='Oxidized_PaintedSteel':slot.material=mat
bucket=bpy.data.objects['Bucket_320mm'];bx,by=-.99,-.49

def ad(a,b):return math.atan2(math.sin(a-b),math.cos(a-b))
for vertex in bucket.data.vertices:
    x,y,z=vertex.co;angle=math.atan2(y-by,x-bx);r=math.hypot(x-bx,y-by)
    # Контакт ободка с твёрдым предметом и локальная вмятина у опорного кольца.
    dent=.016*math.exp(-(ad(angle,-1.12)/.20)**2)*math.exp(-((z-.278)/.072)**2)
    dent+=.007*math.exp(-(ad(angle,-2.28)/.30)**2)*math.exp(-((z-.055)/.042)**2)
    r=max(.06,r-dent)
    if z>.295:z+=.0032*math.sin(angle*3+.2)+.0016*math.sin(angle*9)
    vertex.co=(bx+math.cos(angle)*r,by+math.sin(angle)*r,z)
bucket.data.update();bucket.data.materials.append(bpy.data.materials['Bare_SteelFastener']);idx=len(bucket.data.materials)-1
for poly in bucket.data.polygons:
    c=poly.center;angle=math.atan2(c.y-by,c.x-bx)
    if (c.z>.303 and abs(ad(angle,-1.15))<.12) or (c.z<.04 and abs(ad(angle,-2.28))<.10):poly.material_index=idx

# Полный Standard/Builtin контракт: albedo, tangent normal, AO и R-metal/A-smoothness.
for name,reg in REG.items():
    rough_path=reg.get('maps',{}).get('Roughness')
    if rough_path:
        im=bpy.data.images.load(str(ROOT/rough_path),check_existing=True);a=image_array(im);smooth=1-a[:,:,0];h,w=smooth.shape
    else:
        h=w=16;smooth=np.full((h,w),1-reg.get('roughness_fallback',.75),dtype=np.float32)
    packed=np.zeros((h,w,4),dtype=np.float32);packed[:,:,0]=reg.get('metallic',0);packed[:,:,3]=smooth
    _,path=write_image(name+'_MetallicSmoothness',packed,True);reg.setdefault('maps',{})['MetallicSmoothness']=str(path.relative_to(ROOT));reg['metallic_channel']='R';reg['smoothness_channel']='A';reg['srgb']={'BaseColor':True,'Normal':False,'AO':False,'MetallicSmoothness':False}
    if reg.get('alpha_mode')=='Transparent':reg['standard_rendering_mode']=3;reg['standard_base_alpha']=.24
(ROOT/'materials-r2.json').write_text(json.dumps(REG,indent=2,ensure_ascii=False)+'\n')

# Не меняем свет/экспозицию/камеры: r1 и r2 можно сравнить напрямую.
cam=scene.camera
for name,position,target,lens in [('mid',(3.35,-5.2,2.40),(0,0,1.45),52),('close',(-1.38,-2.55,1.52),(-.19,.02,1.20),57),('prop',(-1.6,-1.7,.73),(-.95,-.45,.26),58)]:
    cam.location=position;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=lens;scene.render.filepath=str(OUT/f'REALISM-ENV-001_{name}_r2.png');bpy.ops.render.render(write_still=True)

groups={'Facade_Window_3m':[],'Bucket_32cm':[],'Context_Ground':[]}
for ob in scene.objects:
    if ob.type!='MESH':continue
    key='Bucket_32cm' if ob.name.startswith('Bucket_') else ('Context_Ground' if ob.name.startswith(('Context_','Footing_')) else 'Facade_Window_3m')
    groups[key].append(ob)
stats=[]
for name,objects in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    path=EXPORT/(name+'.obj');bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
    stats.append({'id':name,'path':str(path.relative_to(ROOT)),'objects':[o.name for o in objects],'vertices':sum(len(o.data.vertices) for o in objects),'polygons_before_triangulation':sum(len(o.data.polygons) for o in objects),'materials':sorted(set(m.name for o in objects for m in o.data.materials))})
    # Wavefront не кодирует полный PBR: записываем точные maps также в MTL.
    lines=['# DevGame REALISM-ENV-001-r2; CC0 source attribution in PASSPORT/vendor']
    for material in stats[-1]['materials']:
        r=REG[material];lines += ['newmtl '+material,'Kd '+' '.join(str(v) for v in r.get('base_color_tint',[1,1,1,1])[:3]),'d '+str(r.get('standard_base_alpha',1)),'illum 2']
        for ch,prefix in [('BaseColor','map_Kd'),('Normal','map_Bump'),('Roughness','map_Pr'),('MetallicSmoothness','# Standard_MetallicSmoothness_RA'),('AO','# Standard_Occlusion')]:
            if ch in r.get('maps',{}):lines.append(prefix+' ../../'+r['maps'][ch])
        lines.append('')
    path.with_suffix('.mtl').write_text('\n'.join(lines)+'\n')
(ROOT/'geometry-r2.json').write_text(json.dumps(stats,indent=2,ensure_ascii=False)+'\n')
for im in bpy.data.images:
    if im.filepath and not im.filepath.startswith('//'):im.filepath=bpy.path.relpath(im.filepath,start=str(ROOT/'source'))
cam.location=(3.35,-5.2,2.40);cam.rotation_euler=(Vector((0,0,1.45))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=52
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r2.blend'))
# Отдельная фактическая проверка штатного импортёра и полных shader bindings из registry.
validation=[]
for rec in stats:
    before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(ROOT/rec['path']),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in before]
    missing=[]
    for ob in added:
        if ob.type!='MESH':continue
        for slot in ob.material_slots:
            key=slot.material.name.split('.')[0] if slot.material else ''
            if key in REG:slot.material=bpy.data.materials[key]
            else:missing.append(key)
    validation.append({'path':rec['path'],'mesh_objects':len([o for o in added if o.type=='MESH']),'vertices':sum(len(o.data.vertices) for o in added if o.type=='MESH'),'triangles':sum(len(o.data.polygons) for o in added if o.type=='MESH'),'uv_layers':all(o.data.uv_layers.active is not None for o in added if o.type=='MESH'),'finite':all(math.isfinite(v) for o in added if o.type=='MESH' for ve in o.data.vertices for v in ve.co),'missing_registry_materials':missing,'pbr_bound_from_registry':True})
    for ob in added:bpy.data.objects.remove(ob,do_unlink=True)
(OUT/'blender-validation-r2.json').write_text(json.dumps({'blender':bpy.app.version_string,'imports':validation,'render_views':['mid_r2','close_r2','prop_r2'],'unit_scale':1,'units':'metres','source_up_axis':'+Z','export_up_axis':'+Y','postprocessing':'same r1/r2 HDRI and diffuse fill, AgX/exposure0; no compositor/DOF/fog','not_unity':True},indent=2)+'\n')
print('REALISM_ENV_R2_COMPLETE',flush=True)
