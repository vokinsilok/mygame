"""Package the rendered source previews and produce a contact sheet with alpha QA."""
import hashlib
import json
import re
from pathlib import Path
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parent
ROOT = OUT.parents[2]
ENUM_PATH = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs'
enum_body = re.search(r'enum S1ItemTemplate\s*:\s*byte\s*\{([^}]+)', ENUM_PATH.read_text()).group(1)
ids, next_id = {}, 0
for token in enum_body.split(','):
    parts = token.strip().split('=')
    if len(parts) == 2:
        next_id = int(parts[1])
    ids[parts[0].strip()] = next_id
    next_id += 1
report = json.loads((OUT / 'RENDER_REPORT.json').read_text())
order = ['Food', 'Water', 'Bandage', 'Medkit', 'RepairKit', 'ArmorVest', 'Helmet', 'M700']
entries, qa = [], []
sheet = Image.new('RGB', (1024, 584), (31, 34, 35))
draw = ImageDraw.Draw(sheet)
for i, name in enumerate(order):
    record = report[name]
    if record['template'] != ids[name]:
        raise ValueError('Changed template ID: ' + name)
    path = OUT / record['output']
    im = Image.open(path)
    if im.mode != 'RGBA' or im.size != (512, 512):
        raise ValueError('Not RGBA 512: ' + name)
    alpha = im.getchannel('A')
    mask = alpha.point(lambda a: 255 if a >= 128 else 0)
    visible_bounds = mask.getbbox()
    border_max = max(alpha.crop(box).getextrema()[1] for box in [(0, 0, 512, 1), (0, 511, 512, 512), (0, 0, 1, 512), (511, 0, 512, 512)])
    hist = alpha.histogram()
    item_qa = {'itemType': name, 'size': list(im.size), 'mode': im.mode,
               'visibleBoundsAlpha128': visible_bounds, 'alphaRange': alpha.getextrema(),
               'transparentPixels': hist[0], 'borderMaximumAlpha': border_max}
    if hist[0] == 0 or border_max > 10 or not visible_bounds:
        raise ValueError('Transparency or clipping requires visual repair: ' + name)
    qa.append(item_qa)
    entries.append({'itemType': name, 'templateId': ids[name], 'status': 'ready_source_preview',
                    'png': record['output'], 'sha256': hashlib.sha256(path.read_bytes()).hexdigest(),
                    'quality': record['quality'], 'source': record['geometry'],
                    'runtimeImported': False, 'inGameVerified': False})
    x, y = (i % 4) * 256, (i // 4) * 292
    # Dark, neutral contact sheet is QA only; runtime uses the untouched RGBA PNG.
    tile = im.resize((256, 256), Image.Resampling.LANCZOS)
    sheet.paste(tile, (x, y), tile)
    draw.text((x + 12, y + 263), name + ' / template ' + str(ids[name]), fill=(218, 222, 216))
sheet.save(OUT / 'CONTACT_SHEET.png', optimize=True)
entries.append({'itemType': 'Ammo308', 'templateId': ids['Ammo308'], 'status': 'missing_source',
                'png': None, 'quality': 'no_model_found_in_assigned_sources',
                'reason': 'Отдельной модели .308 нет в S2 Models/Generated и source v4 M700; рендер не подменён AI или новой геометрической заглушкой.',
                'runtimeImported': False, 'inGameVerified': False})
manifest = {'schemaVersion': 1, 'packId': 'item-previews-v1', 'pathBase': 'this-directory',
            'templateEnum': 'DevGame.S1.S1ItemTemplate', 'templateSource': str(ENUM_PATH.relative_to(ROOT)),
            'imageFormat': {'format': 'PNG', 'width': 512, 'height': 512, 'channels': 'RGBA', 'alpha': 'straight', 'colorSpace': 'sRGB'},
            'render': {'application': 'Blender 4.5.15 LTS', 'engine': 'Cycles CPU', 'threads': 2, 'samples': 32,
                       'camera': 'orthographic', 'background': 'transparent', 'denoising': True},
            'entries': entries,
            'unlistedTemplates': 'No fallback mapping: preserve explicit missing-preview state for every unlisted template.'}
for name, value in [('ICONS.json', manifest), ('IMAGE_QA.json', {'images': qa, 'visualReview': 'VISUAL_REVIEW.md'})]:
    (OUT / name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')
hash_lines = []
for path in sorted(OUT.rglob('*')):
    if path.is_file() and path.name not in {'SHA256SUMS', 'render.log', 'inspection.log'}:
        hash_lines.append(hashlib.sha256(path.read_bytes()).hexdigest() + '  ' + str(path.relative_to(OUT)))
(OUT / 'SHA256SUMS').write_text('\n'.join(hash_lines) + '\n')
print('PACK_READY', len(order), 'RGBA512 previews;', 'Ammo308 missing_source')
