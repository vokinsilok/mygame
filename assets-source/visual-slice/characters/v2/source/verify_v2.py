"""Авторская проверка v2: исходники, PBR, экспорт и метрические пропорции."""
import bpy,json,sys,math
from pathlib import Path
from mathutils import Vector
ROOT=Path.cwd()/'assets-source/visual-slice/characters'
variants=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ['male','female']
reports=[]
for variant in variants:
    p=ROOT/'v2'/variant
    bpy.ops.wm.open_mainfile(filepath=str(p/(variant+'.blend')))
    ob=bpy.data.objects[variant+'_ClothedBody'];rig=bpy.data.objects['DevGameRig_v1']
    finite=all(all(math.isfinite(c) for c in v.co) and all(math.isfinite(c) for c in v.normal) for v in ob.data.vertices)
    weight_errors=[v.index for v in ob.data.vertices if abs(sum(g.weight for g in v.groups)-1)>1e-5]
    assert finite and not weight_errors
    head_id=ob.vertex_groups['Head'].index;neck_id=ob.vertex_groups['Neck'].index
    hv=[v.co for v in ob.data.vertices if any(g.group==head_id and g.weight>.99 for g in v.groups)]
    nv=[v.co for v in ob.data.vertices if any(g.group==neck_id and g.weight>.99 for g in v.groups) and v.co.z>(1.51*(1.7/1.8 if variant=='female' else 1))]
    box=lambda vs:{'min':[min(v[i] for v in vs) for i in range(3)],'max':[max(v[i] for v in vs) for i in range(3)]}
    maps=[]
    for mat in ob.data.materials:
        for kind in ['albedo','normal','roughness','metallic_smoothness']:
            f=p/(mat.name+'_'+kind+'.png');assert f.is_file()
            im=bpy.data.images.get(mat.name+'_'+kind);assert im
            maps.append({'material':mat.name,'kind':kind,'path':str(f.relative_to(ROOT)),'size':list(im.size)})
        assert any(n.type=='NORMAL_MAP' for n in mat.node_tree.nodes)
        assert not any(n.type in ['TEX_NOISE','BUMP'] for n in mat.node_tree.nodes)
    source={'finite':finite,'weight_errors':weight_errors,'max_influences':max(sum(g.weight>0 for g in v.groups) for v in ob.data.vertices),'head_group_bounds_m':box(hv),'exposed_neck_group_bounds_m':box(nv),'vertices':len(ob.data.vertices),'triangles':sum(len(p.vertices)-2 for p in ob.data.polygons),'materials':len(ob.data.materials),'maps':maps,'rig_bones':len(rig.data.bones)}
    assert source['rig_bones']==22
    bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(p/(variant+'.fbx')))
    meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];rigs=[o for o in bpy.context.scene.objects if o.type=='ARMATURE']
    assert len(meshes)==1 and len(rigs)==1 and len(rigs[0].data.bones)==22
    m=meshes[0];coords=[m.matrix_world@Vector(c) for c in m.bound_box];bounds=box(coords)
    assert abs(bounds['min'][2])<.001 and 1.6<bounds['max'][2]<1.9
    assert m.data.uv_layers
    missing=[i.filepath for i in bpy.data.images if i.source=='FILE' and not Path(bpy.path.abspath(i.filepath)).is_file()];assert not missing
    actions=[a.name for a in bpy.data.actions];assert any('Idle' in a for a in actions)
    report={'variant':variant,'source':source,'fbx':{'meshes':len(meshes),'bones':len(rigs[0].data.bones),'bounds_m':bounds,'actions':actions,'missing_textures':missing,'uv':True},'unity_verified':False}
    (p/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2));reports.append(report)
print(json.dumps([{'variant':r['variant'],'vertices':r['source']['vertices'],'triangles':r['source']['triangles'],'max_influences':r['source']['max_influences'],'fbx_ok':True} for r in reports]))
