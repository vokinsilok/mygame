"""Обзор и атлас фактических отметок карты, без художественной реконструкции."""

from pathlib import Path
from collections import Counter, defaultdict
import csv
import json
import math

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[1] / 'docs/world/artifacts'
FONT = '/System/Library/Fonts/Supplemental/Arial.ttf'
BOLD = '/System/Library/Fonts/Supplemental/Arial Bold.ttf'
SIZE = 20480


def font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(BOLD if bold else FONT, size)


def point_segment_distance(point: list, a: list, b: list) -> float:
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = dx * dx + dz * dz
    t = max(0, min(1, ((point[0] - a[0]) * dx + (point[1] - a[1]) * dz) / length)) if length else 0
    return math.hypot(point[0] - a[0] - t * dx, point[1] - a[1] - t * dz)


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    locations = json.loads((HERE / 'locations.json').read_text())['locations']
    roads_data = json.loads((HERE / 'roads.json').read_text())
    roads = roads_data['roads']
    extra = {'Лиманск', 'Армейские склады', 'Скадовск', 'Завод Янтарь', 'Химзавод', 'Научная станция Рассвет'}
    chosen = [p for p in locations if p['type'] == 'NameCityCapital' or p['name'] in extra]
    chosen.sort(key=lambda p: (-p['position'][1], p['position'][0], p['class']))
    for i, place in enumerate(chosen, 1):
        place['overview_id'] = i
    numbers = {p['class']: p['overview_id'] for p in chosen}
    for i, place in enumerate(locations, 1):
        place['location_id'] = i
    # GeoJSON здесь содержит локальные метры, а не WGS84. Не выдавать за RFC7946.
    geometry = {'coordinate_system': 'local metric X,Z; not RFC7946/WGS84',
                'world_size_m': SIZE, 'source': 'MGStalkerMap_World.pbo',
                'roads': [{'record': r['record'], 'attributes': r['attributes'], 'lines': r['lines']} for r in roads],
                'locations': locations}
    (OUT / 'map-data.json').write_text(json.dumps(geometry, ensure_ascii=False, separators=(',', ':')))
    with (OUT / 'locations.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow(['location_id', 'overview_id', 'class', 'name', 'type', 'x_m', 'z_m'])
        for place in locations:
            writer.writerow([place['location_id'], numbers.get(place['class'], ''), place['class'], place['name'], place['type'], *place['position']])

    duplicates = defaultdict(list)
    for p in locations:
        duplicates[tuple(p['position'])].append(p['name'])
    summary = {'locations': len(locations), 'overview_locations': len(chosen),
               'types': dict(Counter(p['type'] for p in locations)),
               'same_position_groups': [v for v in duplicates.values() if len(v) > 1],
               'roads': roads_data['records'], 'polyline_length_m': roads_data['total_polyline_length_m']}
    (HERE / 'overview-summary.json').write_text(json.dumps(summary, ensure_ascii=False, indent=2))

    def render(bounds: tuple, width: int, height: int, all_labels: bool = False) -> Image.Image:
        image = Image.new('RGB', (width, height), '#f4f1e9')
        draw = ImageDraw.Draw(image)
        left, top, side = 110, 180, min(height - 350, width - (820 if not all_labels else 140))
        xmin, zmin, xmax, zmax = bounds
        def xy(x: float, z: float) -> tuple[float, float]:
            return left + (x - xmin) / (xmax - xmin) * side, top + (zmax - z) / (zmax - zmin) * side
        draw.text((left, 40), 'MG STALKER MAP', font=font(44, True), fill='#253835')
        subtitle = 'Обзор исходной геометрии • 20,48 × 20,48 км' if not all_labels else f'Атлас отметок • X {xmin/1000:g}–{xmax/1000:g}, Z {zmin/1000:g}–{zmax/1000:g} км'
        draw.text((left, 103), subtitle, font=font(25), fill='#55635d')
        draw.rectangle((left, top, left + side, top + side), fill='#e3e8dc')
        # Высотный слой подключается только при наличии проверенного декодированного растра.
        terrain_path = HERE / 'wrp-heights.npy'
        if terrain_path.exists():
            terrain = np.load(terrain_path)
            step = SIZE / terrain.shape[0]
            crop = terrain[int(zmin / step):int(zmax / step), int(xmin / step):int(xmax / step)]
            if crop.size:
                values = np.flipud(crop)
                low, high = np.percentile(terrain, [2, 98])
                norm = np.clip((values - low) / max(high-low, 1), 0, 1)
                stops = np.array([[190,207,197],[217,224,194],[199,194,156],[169,160,140]], dtype=float)
                scaled = norm * 3
                index = np.minimum(scaled.astype(int), 2)
                frac = (scaled-index)[...,None]
                rgb = stops[index] * (1-frac) + stops[index+1] * frac
                gy, gx = np.gradient(values, step)
                shade = np.clip((1 - .22*gx + .30*gy), .60, 1.15)
                rgb = np.clip(rgb * shade[...,None], 0, 255).astype('uint8')
                image.paste(Image.fromarray(rgb).resize((side,side)), (left,top))
                draw = ImageDraw.Draw(image)
        for k in range(int(xmin // 2000)*2000, int(xmax)+1, 2000):
            a,b=xy(k,zmin),xy(k,zmax)
            draw.line((a,b),fill='#aab3a7',width=1)
            draw.text((a[0]-14,top+side+13),f'{k/1000:g}',font=font(20),fill='#52615a')
        for k in range(int(zmin // 2000)*2000, int(zmax)+1, 2000):
            a,b=xy(xmin,k),xy(xmax,k)
            draw.line((a,b),fill='#aab3a7',width=1)
            draw.text((left-56,a[1]-12),f'{k/1000:g}',font=font(20),fill='#52615a')
        # Рисование на отдельном слое обрезает дороги и подписи рамкой участка.
        layer = Image.new('RGBA',(side,side))
        ld=ImageDraw.Draw(layer)
        for road in roads:
            for line in road['lines']:
                pts=[(xy(x,z)[0]-left,xy(x,z)[1]-top) for x,z in line]
                if len(pts)>1:
                    ld.line(pts,fill='#795b3c',width=2 if not all_labels else 3)
        image.paste(layer,(left,top),layer)
        draw=ImageDraw.Draw(image)
        for place in locations:
            x,z=place['position']
            if not (xmin<=x<=xmax and zmin<=z<=zmax):continue
            px,py=xy(x,z)
            draw.ellipse((px-2,py-2,px+2,py+2),fill='#386a67')
            if all_labels:
                label=str(place['location_id'])
                draw.text((px+4,py-9),label,font=font(18,True),fill='#163f42',stroke_width=2,stroke_fill='#f4f1e9')
        if not all_labels:
            # Одинаковые координаты получают разнесённые маркеры с выносками.
            positions=defaultdict(int)
            for place in chosen:
                px,py=xy(*place['position'])
                repeat=positions[tuple(place['position'])];positions[tuple(place['position'])]+=1
                cx,cy=px+(32 if repeat else 0),py+(30 if repeat else 0)
                if repeat:draw.line((px,py,cx,cy),fill='#263c39',width=2)
                draw.ellipse((cx-17,cy-17,cx+17,cy+17),fill='#244c48',outline='#f4f1e9',width=2)
                text=str(place['overview_id']);box=draw.textbbox((0,0),text,font=font(18,True))
                draw.text((cx-(box[2]-box[0])/2,cy-12),text,font=font(18,True),fill='white')
            lx=left+side+65
            draw.text((lx,top),'Основные отметки',font=font(29,True),fill='#253835')
            draw.text((lx,top+47),'Имена и координаты из config.bin',font=font(20),fill='#55635d')
            for i,p in enumerate(chosen):
                yy=top+101+i*34
                draw.text((lx,yy),f"{p['overview_id']:02d}",font=font(21,True),fill='#244c48')
                draw.text((lx+46,yy),p['name'],font=font(21),fill='#253835')
            yy=top+side-120
            draw.line((lx,yy,lx+45,yy),fill='#795b3c',width=4)
            draw.text((lx+60,yy-12),'Дороги: все категории SHP',font=font(20),fill='#55635d')
            draw.text((lx,yy+34),'Точки: все 285 отметок конфигурации',font=font(20),fill='#55635d')
            draw.text((lx,yy+69),'Нумерация — только для этой схемы',font=font(20),fill='#55635d')
        draw.rectangle((left,top,left+side,top+side),outline='#52615a',width=2)
        draw.text((left,top+side+57),'X → восток, Z → север • координаты в километрах • сетка 2 км',font=font(22),fill='#52615a')
        draw.text((left,height-49),'Исследовательская схема • не финальный визуал Unity • 22.10.2026',font=font(19),fill='#6e786f')
        return image

    render((0,0,SIZE,SIZE),2600,2000).save(OUT/'map-overview.png')
    for row in range(2):
        for col in range(2):
            bounds=(col*10240,row*10240,(col+1)*10240,(row+1)*10240)
            render(bounds,1900,2050,True).save(OUT/f'map-sector-{col}-{row}.png')
    print(json.dumps(summary,ensure_ascii=False))


if __name__ == '__main__':
    main()
