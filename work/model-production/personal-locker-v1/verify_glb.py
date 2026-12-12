import json,struct
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
b=(P/'export/PersonalLocker_v2.glb').read_bytes(); magic,version,total=struct.unpack_from('<4sII',b); assert magic==b'glTF' and version==2 and total==len(b)
n,typ=struct.unpack_from('<II',b,12); g=json.loads(b[20:20+n]); nodes=g['nodes']; pivot=next(x for x in nodes if x.get('name')=='Door_Pivot'); assert len(pivot['children'])>50
assert not any(x.get('name','').startswith('COL_') or x.get('name')=='Studio_floor' for x in nodes)
prims=[p for m in g['meshes'] for p in m['primitives']]; assert all('TEXCOORD_0' in p['attributes'] and 'NORMAL' in p['attributes'] for p in prims)
assert all('POSITION' in p['attributes'] for p in prims)
paint=next(m for m in g['materials'] if m['name']=='M_PaintedSteel'); assert 'baseColorTexture' in paint['pbrMetallicRoughness']; assert 'metallicRoughnessTexture' in paint['pbrMetallicRoughness']; assert 'normalTexture' in paint
assert all('bufferView' in im for im in g['images'])
report={'version':'sample-v2','glb_integrity':'passed','nodes':len(nodes),'mesh_count':len(g['meshes']),'triangles':sum(g['accessors'][p['indices']]['count']//3 for p in prims),'door_children':len(pivot['children']),'uv_normals_all_primitives':True,'pbr_embedded':True,'studio_and_collision_excluded':True,'door_pivot_gltf':pivot.get('translation'),'unity_import':'not-verified','independent_review':'pending'}
(P/'EXPORT_CHECKS_v2.json').write_text(json.dumps(report,indent=2)); print(json.dumps(report,indent=2))
