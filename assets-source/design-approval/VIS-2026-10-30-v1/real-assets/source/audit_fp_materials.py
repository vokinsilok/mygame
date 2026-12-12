"""Read-only audit of source image bindings/color spaces and daylight setup."""
import bpy,json,hashlib
from pathlib import Path
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3]
FP=REPO/'assets-source/art-sample/realism-yard-v1/first-person-v4'
bpy.ops.wm.open_mainfile(filepath=str(FP/'source/realism-fp-v4.blend'),use_scripts=False)
contract=json.loads((FP/'MATERIALS.json').read_text());report={'sourceBlendSHA256':hashlib.sha256((FP/'source/realism-fp-v4.blend').read_bytes()).hexdigest(),'materials':[]}
for entry in contract['materials']:
    ma=bpy.data.materials[entry['materialName']];nodes=ma.node_tree.nodes;sh=next(n for n in nodes if n.type=='BSDF_PRINCIPLED');images=[]
    for n in nodes:
        if n.type!='TEX_IMAGE' or not n.image:continue
        im=n.image;path=Path(bpy.path.abspath(im.filepath,library=im.library)).resolve();roles=[r for r,p in entry['maps'].items() if (REPO/p).resolve()==path]
        images.append({'image':im.name,'path':str(path.relative_to(REPO)),'rolesMatchedToContract':roles,'exists':path.is_file(),'size':list(im.size),'colorSpace':im.colorspace_settings.name,'sha256':hashlib.sha256(path.read_bytes()).hexdigest() if path.is_file() else None,'outputsLinked':[f'{l.from_socket.name}->{l.to_node.type}.{l.to_socket.name}' for s in n.outputs for l in s.links]})
    report['materials'].append({'materialName':ma.name,'images':images,'shaderInputs':{key:[f'{l.from_node.type}.{l.from_socket.name}' for l in sh.inputs[key].links] for key in ['Base Color','Metallic','Roughness','Normal']},'allLinks':[f'{l.from_node.type}.{l.from_socket.name}->{l.to_node.type}.{l.to_socket.name}' for l in ma.node_tree.links]})
s=bpy.context.scene;report['sourceColorManagement']={'viewTransform':s.view_settings.view_transform,'look':s.view_settings.look,'exposure':s.view_settings.exposure,'gamma':s.view_settings.gamma,'displayDevice':s.display_settings.display_device,'compositingEnabled':s.use_nodes}
report['sourceLights']=[{'name':o.name,'type':o.data.type,'energy':o.data.energy,'color':list(o.data.color),'scale':list(o.scale)} for o in bpy.data.objects if o.type=='LIGHT']
report['sourceWorldNodes']=[{'type':n.type,'color':list(n.inputs['Color'].default_value) if n.type=='BACKGROUND' else None,'strength':n.inputs['Strength'].default_value if n.type=='BACKGROUND' else None} for n in s.world.node_tree.nodes]
report['reviewPriorOverride']={'type':'Three broad close area lights replaced original daylight','areasWatts':[450,160,250],'worldStrength':.55,'noMaterialNodeEditingInReviewScript':True,'exposureNotChangedByReviewScript':True}
(OUT/'source/fp-material-light-audit.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'materials':[{ 'name':m['materialName'],'images':[(i['rolesMatchedToContract'],i['colorSpace'],i['exists']) for i in m['images']],'shader':m['shaderInputs']} for m in report['materials']],'color':report['sourceColorManagement'],'lights':report['sourceLights']},ensure_ascii=False))
