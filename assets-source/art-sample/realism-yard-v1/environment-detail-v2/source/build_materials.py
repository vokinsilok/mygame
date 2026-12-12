"""Small physical-PBR derivative. Reads frozen source; writes only this package.
Requires Pillow; does not use Unity, Blender, or generated image enlargement.
"""
from pathlib import Path
import json
import hashlib
from PIL import Image, ImageOps

ROOT = Path(__file__).resolve().parents[5]
OUT = Path(__file__).resolve().parents[1]
FROZEN = ROOT / 'assets-source/art-sample/realism-yard-v1/environment'
TEX = OUT / 'textures'
TEX.mkdir(parents=True, exist_ok=True)
if (OUT / 'FREEZE.json').exists():
    raise RuntimeError('Frozen material derivative: make a new explicit revision.')

def path(p):
    return str(p.resolve().relative_to(ROOT))

def scalar(p, size=None):
    im = Image.open(p).convert('L')
    if size and im.size != size:
        im = im.resize(size, Image.Resampling.LANCZOS)
    return im

def rough_range(lo, hi):
    return [round(255 * (lo + (hi-lo) * i/255)) for i in range(256)]

def save_scalar(name, im):
    p = TEX / (name + '.png')
    im.save(p)
    return p

def packed(name, rough, metallic=None):
    zero = Image.new('L', rough.size, 0)
    p = TEX / (name + '_MetallicSmoothness.png')
    Image.merge('RGBA', (metallic if metallic else zero, zero, zero,
                         ImageOps.invert(rough))).save(p)
    return p

def oxide_mask(p):
    # Frozen packed R = .12 + .42*(1-wear), encoded 31..138 in eight bits.
    # Decode the original mask to retain alignment with the frozen albedo.
    channel = Image.open(p).convert('RGBA').getchannel('R')
    return channel.point([round(255*max(0,min(1,(138-i)/107))) for i in range(256)])

ground = FROZEN / 'vendor/gravel_floor'
ground_rough = scalar(ground / 'gravel_floor_rough_2k.jpg')
ground_pack = packed('Ground_GravelFloor', ground_rough)

photo_paint = scalar(FROZEN / 'vendor/rusty_painted_metal/rusty_painted_metal_rough_2k.jpg', (1024, 1024))
paint_wear = oxide_mask(FROZEN / 'textures/TealPaint_MetallicSmoothness.png')
ochre_wear = oxide_mask(FROZEN / 'textures/OchrePaint_MetallicSmoothness.png')
paint = photo_paint.point(rough_range(.54, .66))
oxide = photo_paint.point(rough_range(.80, .92))
paint_rough = Image.composite(oxide, paint, paint_wear)
paint_rough_path = save_scalar('Paint_Dielectric_Roughness', paint_rough)
paint_pack = packed('Paint_Dielectric', paint_rough)

if paint_wear.tobytes() == ochre_wear.tobytes():
    ochre_rough_path, ochre_pack = paint_rough_path, paint_pack
else:
    ochre_rough = Image.composite(oxide, paint, ochre_wear)
    ochre_rough_path = save_scalar('Ochre_Dielectric_Roughness', ochre_rough)
    ochre_pack = packed('Ochre_Dielectric', ochre_rough)

# Roof keeps genuine 2048px photographic roughness. Only the old macro oxide
# mask is resampled from 1024px; this is not an enlarged 1K detail map.
roof_photo = scalar(ROOT / 'assets-source/visual-slice/environment/realism-v1-r5/textures/rusty_metal_02_Roughness.png')
roof_wear = oxide_mask(FROZEN / 'textures/RoofZinc_MetallicSmoothness.png')
roof_wear = roof_wear.point([round(255*max(0,min(1,(i/255-.03)/.70))) for i in range(256)])
roof_wear = roof_wear.resize(roof_photo.size, Image.Resampling.BICUBIC)
roof_zinc_rough = roof_photo.point(rough_range(.70, .83))
roof_oxide_rough = roof_photo.point(rough_range(.86, .96))
roof_rough = Image.composite(roof_oxide_rough, roof_zinc_rough, roof_wear)
roof_metal = roof_wear.point([round(.85*(255-i)) for i in range(256)])
roof_rough_path = save_scalar('Roof_WeatheredZinc_Roughness', roof_rough)
roof_pack = packed('Roof_WeatheredZinc', roof_rough, roof_metal)

materials = [
    {'materialName':'Yard_GravelWet', 'maps':{
        'BaseColor':path(ground/'gravel_floor_diff_2k.jpg'),
        'Normal':path(ground/'gravel_floor_nor_gl_2k.png'),
        'Roughness':path(ground/'gravel_floor_rough_2k.jpg'),
        'AO':path(ground/'gravel_floor_ao_2k.jpg'),
        'MetallicSmoothness':path(ground_pack)},
     'metallic':0, 'tileMeters':2.25,
     'macroTexture':path(FROZEN/'textures/YardGround_BaseColor.png')},
    {'materialName':'Prop_FadedTealPaint', 'maps':{
        'Roughness':path(paint_rough_path), 'MetallicSmoothness':path(paint_pack)},
     'metallic':0, 'roughness':.62},
    {'materialName':'Prop_FadedOchrePaint', 'maps':{
        'Roughness':path(ochre_rough_path), 'MetallicSmoothness':path(ochre_pack)},
     'metallic':0, 'roughness':.62},
    {'materialName':'Building_RustedGalvanizedRoof', 'maps':{
        'Roughness':path(roof_rough_path), 'MetallicSmoothness':path(roof_pack)},
     'roughness':.80}
]
(OUT/'MATERIAL_OVERRIDES.json').write_text(json.dumps({'materials':materials}, ensure_ascii=False, indent=2)+'\n')

map_stats = {}
for p in sorted(TEX.glob('*.png')):
    im = Image.open(p)
    map_stats[path(p)] = {'size':list(im.size), 'mode':im.mode,
                         'channelRanges':im.getextrema(),
                         'bytes':p.stat().st_size,
                         'sha256':hashlib.sha256(p.read_bytes()).hexdigest()}
inputs = [ground/'gravel_floor_diff_2k.jpg', ground/'gravel_floor_nor_gl_2k.png',
          ground/'gravel_floor_rough_2k.jpg', ground/'gravel_floor_ao_2k.jpg',
          FROZEN/'textures/YardGround_BaseColor.png',
          FROZEN/'textures/TealPaint_MetallicSmoothness.png',
          FROZEN/'textures/OchrePaint_MetallicSmoothness.png',
          FROZEN/'textures/RoofZinc_MetallicSmoothness.png',
          FROZEN/'vendor/rusty_painted_metal/rusty_painted_metal_rough_2k.jpg',
          ROOT/'assets-source/visual-slice/environment/realism-v1-r5/textures/rusty_metal_02_Roughness.png']
(OUT/'MAP_CHANNELS.json').write_text(json.dumps({'pathBase':'repo-root',
    'newMaps':map_stats,
    'inputFiles':[{'path':path(p),'sha256':hashlib.sha256(p.read_bytes()).hexdigest()} for p in inputs],
    'interpretation':{'Roughness':'L linear','MetallicSmoothness':'R metallic, G/B zero, A 1-roughness; all linear',
                      'BaseColor':'sRGB','Normal':'OpenGL +Y tangent normal, linear','AO':'linear'}}, ensure_ascii=False, indent=2)+'\n')
print(json.dumps({'overrideBindings':len(materials), 'newMaps':len(map_stats),
                  'sharedPaintMaps':ochre_pack==paint_pack,
                  'sizes':{p.name:Image.open(p).size for p in TEX.glob('*.png')}},ensure_ascii=False))
