"""Публикует однозначную привязку слотов по сохранённому графу исходника."""
import json
import struct
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
source=json.loads((ROOT/'evidence/source_blend_inventory.json').read_text())
fbx=json.loads((ROOT/'evidence/fbx_inventory.json').read_text())
mesh=next(obj for obj in fbx['objects'] if obj['type']=='MESH')
materials={material['name']:material for material in source['materials']}
images={image['name']:image for image in source['images']}
textures={path.name:path for path in (ROOT/'source').rglob('*.png')}
bindings=[]
for slot in mesh['materials']:
 material=materials[slot['material']]
 tree=material['node_tree']; nodes={node['name']:node for node in tree['nodes']}
 def image_for_target(target):
  link=next(link for link in tree['links'] if link['to']=='Principled BSDF' and link['input']==target)
  if target=='Base Color': return nodes[link['from']]['image']
  normal_node_name=link['from']
  normal_link=next(candidate for candidate in tree['links'] if candidate['to']==normal_node_name and candidate['input']=='Color')
  return nodes[normal_link['from']]['image']
 packed_node=next(node for node in tree['nodes'] if node['type']=='ShaderNodeSeparateColor')
 packed_image_link=next(link for link in tree['links'] if link['to']==packed_node['name'])
 packed=nodes[packed_image_link['from']]['image']
 channel_links=[link for link in tree['links'] if link['from']==packed_node['name'] and link['to']=='Principled BSDF']
 channel_map={link['input']: {'Red':'R','Green':'G','Blue':'B'}[link['output']] for link in channel_links}
 def texture(name):
  p=textures[name]; raw=p.read_bytes()[:29]
  return {'file':p.relative_to(ROOT).as_posix(),'width':struct.unpack('>I',raw[16:20])[0],'height':struct.unpack('>I',raw[20:24])[0],'bit_depth':raw[24],'png_color_type':raw[25], 'source_colorspace':images[name]['colorspace']}
 binding={'slot':slot['slot'],'material':slot['material'],'triangle_count':slot['faces'],'base_color':texture(image_for_target('Base Color')),'normal':texture(image_for_target('Normal')),'packed':texture(packed),'roughness_channel':channel_map['Roughness'],'metallic_channel':channel_map['Metallic'],'occlusion_channel':None,'blue_semantics':'unknown; not connected in source node graph','alpha_semantics':'unknown; not connected in source node graph','normal_space':'TANGENT','normal_strength':1.0,'normal_green_inverted_in_graph':False,'base_alpha_connected':False,'source_shader_alpha':1.0,'texture_wrap':'REPEAT','provenance':'evidence/source_blend_inventory.json exact node links'}
 bindings.append(binding)
output={'asset_id':'owner-kolya-v1','binding_version':1,'baseline':'Source Blender node graph restored on original FBX','not_unity_verified':True,'bindings':bindings,'unity_conversion':{'base_color':'sRGB on; Opaque, alpha unused by source graph','normal':'Normal map import; sRGB off; source graph has no green inversion; target tangent convention requires visual verification','packed':'sRGB off; sample as linear data; preserve alpha until meaning is established','metallic_smoothness':'For Standard metallic layout set output R = source metallic channel; output A = 1 - source roughness channel; leave metallic scalar=1 and smoothness scale=1','occlusion':'No source graph occlusion link; use neutral occlusion=1, do not guess B or alpha','uv':'One UVMap; source range U 0.002..7, V 0.000488..1.980957; preserve repeat wrapping'}}
(ROOT/'MATERIAL_BINDING.json').write_text(json.dumps(output,ensure_ascii=False,indent=2)+'\n')
lines=['# Привязка материалов owner-kolya-v1','', 'Версия 1, CHAR-OWNER-001. Фактический граф `KolaGastroler.blend` восстановлен для исходного FBX; это baseline для Unity. Имена RMA/RA/SRC не интерпретировались по соглашениям. Машиночитаемый контракт: `MATERIAL_BINDING.json`; исходные узлы/связи: `evidence/source_blend_inventory.json`.','', '| FBX slot | Material | Base Color (sRGB) | Tangent Normal (Non-Color) | Packed (Non-Color) | Roughness | Metallic |', '|---|---|---|---|---|---|---|']
for b in bindings:
 lines.append(f"| {b['slot']} | `{b['material']}` | `{Path(b['base_color']['file']).name}` | `{Path(b['normal']['file']).name}` | `{Path(b['packed']['file']).name}` | {b['roughness_channel']} | {b['metallic_channel']} |")
lines.extend(['','Все PNG расположены в `source/VaranBan_KolyaGastroler/Textures/`; точные подкаталоги и размеры приведены в JSON. Файлы RGBA8. Tor/leg: 4096²; остальные наборы 2048², отдельно `T_thr_01_D.png` 1024².','', 'Важные особенности исходника:','', '- `MI_fac_20_00_a`: RA подключён R→Metallic, G→Roughness. Это отличается от остальных материалов и сохранено намеренно как фактическое поведение автора; предполагаемую ошибку нельзя исправлять догадкой.','- `MI_han_01_a_01`: SRC подключён R→Roughness, G→Metallic. Иное значение букв SRC из графа не устанавливается.','- `MI_thr_01_a`: Base Color взят из `T_thr_01_D.png`, Normal и packed действительно переиспользуют набор tor. Отдельных thr N/RMA архив не содержит.','- Во всех десяти графах B/alpha packed не подключены. Их назначение неизвестно. AO в графе отсутствует, нельзя автоматически использовать B как AO. Альфа D тоже не подключена, Principled Alpha=1; материал соответствует Opaque baseline.','- Source normal напрямую RGB→Normal Map, tangent, strength=1, без инверсии G. Конвенция исходной normal относительно Unity ещё не доказана; проверить направленным светом, не угадывать по имени файла.','- Одна UVMap, координаты выходят за 0..1 (U до7; V до1.980957). Текстурные узлы используют Repeat; Clamp нарушит исходную раскладку.','', 'Для Unity Standard metallic: сформировать новую карту с R=указанный Metallic, A=1−указанный Roughness; читать исходный packed линейно (sRGB off), значения Metallic/Smoothness scale=1. Для другого шейдера использовать его явный контракт с теми же значениями. AO оставить нейтральным1. Не использовать импортированные FBX-материалы как доказательство PBR: FBX сохранил D/N и автоматически связал alpha D, но не сохранил packed-логику исходного графа.','', 'Неустановленные семантики проверяются конкретно: получить авторский экспортный preset/описание packing либо просмотреть отдельные R/G/B/A на UV и сравнить материал с исходным графом при одинаковом свете. До этого B/alpha сохраняются в файлах без назначения шейдеру.','', 'Unity должен проверить фактически декодированные каналы после импорта, normal orientation, Repeat, отсутствие потери alpha и кадр при одинаковом свете. Техническая готовность графа не является Unity/игровой приёмкой.'])
(ROOT/'MATERIAL_BINDING.md').write_text('\n'.join(lines)+'\n')
source_bones=next(obj for obj in source['objects'] if obj['type']=='ARMATURE')['bones']
fbx_bones=next(obj for obj in fbx['objects'] if obj['type']=='ARMATURE')['bones']
original={bone['name'] for bone in source_bones}
rig={'source_blend_bones':source_bones,'fbx_bones':fbx_bones,'additional_fbx_bones':[bone['name'] for bone in fbx_bones if bone['name'] not in original],'actions_source':source['actions'],'actions_fbx':fbx['actions'],'weights':mesh['weights'],'vertex_groups':mesh['vertex_groups']}
(ROOT/'evidence/RIG_AND_CLIPS.json').write_text(json.dumps(rig,ensure_ascii=False,indent=2)+'\n')
(ROOT/'RIG_AND_CLIPS.md').write_text('# Скелет и клипы owner-kolya-v1\n\nИсходный .blend:130 bones. FBX:200 bones; дополнительные70 имеют суффикс `_end` и отсутствуют среди vertex groups. Mesh имеет '+str(len(mesh['vertex_groups']))+' vertex groups. Иерархия и полный список: `evidence/RIG_AND_CLIPS.json`.\n\nКлипы/actions:0 в обоих файлах. Диапазон сцены1–250 при24fps — диапазон timeline, не анимационный клип.\n\n0 непривязанных вершин, суммы весов1.0–1.0000000987, максимум8 influences/vertex. Unity ограничение4 influences будет изменять skinning; исходный rig не перерабатывался. Retarget/Humanoid mapping, sockets, движения и Unity-деформация ещё не проверены. Дополнительные end bones нельзя удалять из оригинала; решение на стороне importer фиксируется отдельно.\n\n| FBX bone | Parent |\n|---|---|\n'+'\n'.join(f"| `{bone['name']}` | `{bone['parent'] or 'ROOT'}` |" for bone in fbx_bones)+'\n')
print('MATERIAL_BINDING_STABLE',len(bindings),'slots')
