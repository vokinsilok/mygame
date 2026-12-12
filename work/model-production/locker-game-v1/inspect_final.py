"""Финальный учёт фактически используемых material submeshes и non-render коллизий."""
import bpy,json
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
counts=json.loads((P/'checks/BUILD_COUNTS.json').read_text())
for row in counts['meshes']:
 o=bpy.data.objects[row['name']]; used=sorted(set(p.material_index for p in o.data.polygons)); row['nonEmptyMaterialSubmeshes']=len(used); row['materialTriangles']={o.data.materials[i].name:sum(len(p.vertices)-2 for p in o.data.polygons if p.material_index==i) for i in used}
for level in range(3): counts['lodTotals'][f'LOD{level}']['nonEmptyMaterialSubmeshes']=sum(r['nonEmptyMaterialSubmeshes'] for r in counts['meshes'] if r['lod']==level)
counts['note']='Материал/submesh учтён по непустым группам faces. Это не измеренный draw/pass count Unity.'
(P/'checks/BUILD_COUNTS.json').write_text(json.dumps(counts,ensure_ascii=False,indent=2))
cols=[o for o in bpy.data.objects if o.name.startswith('COL_')]; assert len(cols)==13 and all(o.hide_render for o in cols)
checks={'collisionBoxes':len(cols),'allCollisionMeshesNonRender':all(o.hide_render for o in cols),'allCollisionMeshesViewportHidden':all(o.hide_get() for o in cols),'editablePartsNonRender':all(o.hide_render for o in bpy.data.collections['EDITABLE_ApprovedParts'].objects if o.type=='MESH'),'visibleRenderMeshes':[o.name for o in bpy.data.objects if o.type=='MESH' and o.name.startswith('Locker_') and not o.hide_render],'physicsAcceptance':'not-verified'}
assert checks['editablePartsNonRender']; assert len(checks['visibleRenderMeshes'])==2
(P/'checks/SOURCE_INSPECTION.json').write_text(json.dumps(checks,indent=2)); print(json.dumps(checks,indent=2))
