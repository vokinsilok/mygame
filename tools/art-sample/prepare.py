#!/usr/bin/env python3
"""Prepare only this sample's package and isolated Unity project; never touch the game."""
from __future__ import annotations
import argparse, hashlib, json, shutil
from pathlib import Path
from PIL import Image, ImageOps

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'assets-source/art-sample/realism-yard-v1'
PACKAGE=ROOT/'packages/com.devgame.realism-sample'
CONTENT=PACKAGE/'Content'
PROJECT=ROOT/'work/art-sample/PreviewProject'

def save_json(path, value):
    path.parent.mkdir(parents=True,exist_ok=True)
    text=json.dumps(value,ensure_ascii=False,indent=2)+'\n'
    if not path.exists() or path.read_text()!=text:path.write_text(text)

def copy_changed(source,target):
    if not target.exists() or source.stat().st_size!=target.stat().st_size or hashlib.sha256(source.read_bytes()).digest()!=hashlib.sha256(target.read_bytes()).digest():
        shutil.copyfile(source,target)

def resolve_map(value, folder):
    if not value:return None
    p=Path(value)
    options=[p] if p.is_absolute() else [ROOT/p,folder/p]
    for candidate in options:
        if candidate.is_file():
            actual=candidate.resolve()
            if not actual.is_relative_to(ROOT):raise ValueError('Source outside workspace: '+str(actual))
            return actual
    raise FileNotFoundError(str(value))

copied={}
def copy_asset(source, role='data'):
    if source is None:return ''
    digest=hashlib.sha256(source.read_bytes()).hexdigest()
    key=(digest,role)
    if key not in copied:
        name=f'{role}_{digest[:12]}_{source.name}'
        target=CONTENT/'Textures'/name
        target.parent.mkdir(parents=True,exist_ok=True)
        if not target.exists() or hashlib.sha256(target.read_bytes()).hexdigest()!=digest:shutil.copyfile(source,target)
        copied[key]=str(target.relative_to(ROOT))
    return copied[key].replace('packages/','Packages/',1)

def material_entries(path, overrides=None):
    raw=json.loads(path.read_text())
    entries=raw.get('materials',raw)
    if isinstance(entries,dict):entries=[dict(v,materialName=k) for k,v in entries.items()]
    result=[]
    for original in entries:
        row=dict(original)
        key=row.get('materialName',row.get('name'))
        old_maps=dict(row.get('maps',{}));patch=(overrides or {}).get(key,{})
        row.update({k:v for k,v in patch.items() if k!='maps'})
        row['maps']=dict(old_maps,**patch.get('maps',{}))
        name=row.get('materialName',row.get('name'))
        if not name:raise ValueError('Missing materialName in '+str(path))
        maps=row.get('maps',{})
        def source(*names):
            for key in names:
                if maps.get(key):return resolve_map(maps[key],path.parent)
            return None
        base=source('BaseColor','baseColor','albedo');normal=source('Normal','normal');ao=source('AO','Occlusion','ao')
        packed=source('MetallicSmoothness')
        rough=source('Roughness','roughness');metal=source('Metallic','Metalness','metallic')
        orm=source('ORM','orm');ra=source('Packed','RA','RMA')
        if packed is None and (rough or metal or orm or ra):
            first=rough or metal or orm or ra
            with Image.open(first) as image:size=image.size
            def channel(file,index=None,default=0):
                if file is None:return Image.new('L',size,default)
                with Image.open(file) as image:
                    value=image.convert('RGBA').getchannel(index) if index else image.convert('L')
                    return value.resize(size,Image.Resampling.LANCZOS)
            if orm:
                rough_image=channel(orm,'G');metal_image=channel(orm,'B')
            elif ra:
                channels=row.get('channels',{})
                if not channels.get('roughness') or not channels.get('metallic'):
                    raise ValueError('Explicit channels required for packed material '+name)
                rough_image=channel(ra,channels['roughness']);metal_image=channel(ra,channels['metallic'])
            else:
                rough_image=channel(rough,default=round(row.get('roughness',.65)*255))
                metal_image=channel(metal,default=round(row.get('metallic',0)*255))
            target=CONTENT/'Packed'/f'{path.parent.name}_{name}_MetallicSmoothness.png'
            target.parent.mkdir(parents=True,exist_ok=True)
            Image.merge('RGBA',(metal_image,Image.new('L',size,0),Image.new('L',size,0),ImageOps.invert(rough_image))).save(target)
            packed=target
        color=row.get('baseColor',row.get('base_color_tint',[1,1,1,1]))
        if len(color)==3:color=color+[1]
        macro=resolve_map(row.get('macroTexture'),path.parent)
        macro_mask=resolve_map(row.get('macroMaskTexture',old_maps.get('MetallicSmoothness')),path.parent) if macro else None
        macro_mean=[1,1,1]
        if macro:
            with Image.open(macro) as image:
                channels=image.convert('RGB').resize((256,256)).split()
                macro_mean=[]
                for channel in channels:
                    hist=channel.histogram();n=sum(hist)
                    macro_mean.append(sum(count*((v/255)/12.92 if v/255<=.04045 else ((v/255+.055)/1.055)**2.4) for v,count in enumerate(hist))/n)
        result.append(dict(name=name,color=color,textureScale=row.get('textureScale',[1,1]),metallic=row.get('metallic',0),roughness=row.get('roughness',row.get('roughness_fallback',.65)),normalStrength=row.get('normalStrength',row.get('normal_strength',1)),alphaMode=row.get('alphaMode',row.get('alpha_mode','Opaque')),cutoff=row.get('cutoff',row.get('alphaCutoff',.42)),emission=row.get('emissionColor',[0,0,0,1]),tileMeters=row.get('tileMeters',0),macroMean=macro_mean,macroTexture=copy_asset(macro,'color'),macroMask=copy_asset(macro_mask,'mask'),baseTexture=copy_asset(base,'color'),normalTexture=copy_asset(normal,'normal'),maskTexture=copy_asset(packed,'mask'),aoTexture=copy_asset(ao,'ao')))
        if name=='Building_WeatheredPlaster' and patch:
            for field,map_name,role in [('cleanBaseTexture','BaseColor','color'),('cleanNormalTexture','Normal','normal'),('cleanMaskTexture','MetallicSmoothness','mask'),('cleanAoTexture','AO','ao')]:
                result[-1][field]=copy_asset(resolve_map(old_maps.get(map_name),path.parent),role)
    return result

def prepare(first_person='first-person', version='ART001-v1',vegetation=None,optic=False):
    all_materials=[];models=[];hashes={}
    for part in ['environment','first-person']:
        folder=SOURCE/(first_person if part=='first-person' else part)
        override_path=SOURCE/'environment-detail-v2/MATERIAL_OVERRIDES.json'
        overrides={}
        if part=='environment' and version!='ART001-v1' and override_path.exists():
            overrides={x['materialName']:x for x in json.loads(override_path.read_text())['materials']}
        if part=='environment' and version.startswith('ART001-v4'):
            for patch in json.loads((SOURCE/'environment-detail-v4/MATERIAL_OVERRIDES.json').read_text())['materials']:
                key=patch['materialName'];previous=overrides.get(key,{})
                overrides[key]=dict(previous,**patch)
                overrides[key]['maps']=dict(previous.get('maps',{}),**patch.get('maps',{}))
        all_materials.extend(material_entries(folder/'MATERIALS.json',overrides))
        candidates=sorted((folder/'export').glob('*.fbx'))
        if not candidates:raise FileNotFoundError('No FBX export: '+part)
        eligible=[p for p in candidates if 'yard' in p.stem.lower()] if part=='environment' else [p for p in candidates if 'optic' not in p.stem.lower()]
        if len(eligible)!=1:raise ValueError('Expected one explicit base FBX for '+part+': '+str(eligible))
        selected=eligible[0]
        dest=CONTENT/part/selected.name;dest.parent.mkdir(parents=True,exist_ok=True);copy_changed(selected,dest)
        models.append(dict(kind=part,path=str(dest.relative_to(ROOT)).replace('packages/','Packages/',1)))
        hashes[str(selected.relative_to(ROOT))]=hashlib.sha256(selected.read_bytes()).hexdigest()
    if optic:
        folder=SOURCE/first_person;contract=folder/'OPTIC_PROPOSED.json'
        all_materials.extend(material_entries(contract))
        source=folder/'export/optic-1x-proposed.fbx';target=CONTENT/'first-person'/source.name
        copy_changed(source,target);models.append(dict(kind='optic',path=str(target.relative_to(ROOT)).replace('packages/','Packages/',1)))
        hashes[str(source.relative_to(ROOT))]=hashlib.sha256(source.read_bytes()).hexdigest()
    if version.startswith('ART001-v4'):
        source=SOURCE/'environment-detail-v4/stone-diagnostic/GravelScatter_OutwardNormals_v1.fbx';target=CONTENT/'environment'/source.name
        copy_changed(source,target);models.append(dict(kind='gravel',path=str(target.relative_to(ROOT)).replace('packages/','Packages/',1)))
        hashes[str(source.relative_to(ROOT))]=hashlib.sha256(source.read_bytes()).hexdigest()
    if vegetation:
        folder=SOURCE/vegetation
        all_materials.extend(material_entries(folder/'MATERIALS.json'))
        for kind,name in [('vegetation','TreePrefab.fbx'),('vegetation-lod1','TreePrefab_LOD1.fbx')]:
            source=folder/'exports'/name
            target=CONTENT/'vegetation'/name;target.parent.mkdir(parents=True,exist_ok=True);copy_changed(source,target)
            models.append(dict(kind=kind,path=str(target.relative_to(ROOT)).replace('packages/','Packages/',1)))
            hashes[str(source.relative_to(ROOT))]=hashlib.sha256(source.read_bytes()).hexdigest()
    sky=SOURCE/'sky-v3/kloofendal_48d_partly_cloudy_8k.hdr' if version!='ART001-v1' and version!='ART001-v2' else ROOT/'assets-source/visual-slice/environment/realism-v1-r6/vendor/kloofendal_48d_partly_cloudy/kloofendal_48d_partly_cloudy_2k.hdr'
    sky_path=copy_asset(sky,'hdr')
    save_json(CONTENT/'ImportManifest.json',dict(version=version,materials=all_materials,models=models,sky=sky_path,boltAction=first_person in ('first-person-v3','first-person-v4'),optic=optic))
    copy_changed(SOURCE/'environment/PLACEMENT.json',CONTENT/'EnvironmentPlacement.json')
    save_json(SOURCE/'IMPORT_SOURCE_HASHES.json',hashes)
    (PROJECT/'Assets').mkdir(parents=True,exist_ok=True)
    save_json(PROJECT/'Packages/manifest.json',{'dependencies':{'com.devgame.realism-sample':'file:'+str(PACKAGE),'com.unity.modules.physics':'1.0.0','com.unity.modules.animation':'1.0.0','com.unity.modules.imageconversion':'1.0.0','com.unity.modules.imgui':'1.0.0','com.unity.modules.audio':'1.0.0','com.unity.modules.screencapture':'1.0.0','com.unity.modules.jsonserialize':'1.0.0'}})
    p=PROJECT/'ProjectSettings/ProjectVersion.txt';p.parent.mkdir(parents=True,exist_ok=True)
    p.write_text('m_EditorVersion: 6000.3.27f1\nm_EditorVersionWithRevision: 6000.3.27f1 (672d562a42a7)\n')
    print(json.dumps({'project':str(PROJECT),'materials':len(all_materials),'models':models,'unique_maps':len(copied),'source_hashes':hashes},ensure_ascii=False))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('--first-person',default='first-person');parser.add_argument('--version',default='ART001-v1');parser.add_argument('--vegetation');parser.add_argument('--optic',action='store_true');args=parser.parse_args();prepare(args.first_person,args.version,args.vegetation,args.optic)
