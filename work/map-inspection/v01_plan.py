"""Обратимый вариант границ V0.1 на основе исследованных геоданных."""

from pathlib import Path
import heapq
import json
import math

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[1] / 'docs/world/artifacts'
FONT = '/System/Library/Fonts/Supplemental/Arial.ttf'
BOLD = '/System/Library/Fonts/Supplemental/Arial Bold.ttf'
BOUNDS = (10800, 350, 15300, 4850)
POLYGON = [(13200,650),(14800,650),(14800,4500),(14200,4500),(13100,4500),(11400,4500),(11400,3000),(13000,2800)]


def inside(point: tuple, polygon: list) -> bool:
    x,z=point
    result=False
    for a,b in zip(polygon,polygon[1:]+polygon[:1]):
        if (a[1]>z)!=(b[1]>z) and x<(b[0]-a[0])*(z-a[1])/(b[1]-a[1])+a[0]:
            result=not result
    return result


def routes_from_roads(roads: list, start: tuple, destinations: list) -> list:
    segments=[]
    for road in roads:
        for line in road['lines']:
            for a,b in zip(line,line[1:]):
                dx,dz=b[0]-a[0],b[1]-a[1]
                lo,hi=0.,1.
                for origin,delta,minimum,maximum in [(a[0],dx,11000,15100),(a[1],dz,450,4400)]:
                    if delta==0:
                        if not minimum<=origin<=maximum:hi=-1
                    else:
                        t,u=sorted(((minimum-origin)/delta,(maximum-origin)/delta))
                        lo=max(lo,t);hi=min(hi,u)
                if lo<hi:
                    segments.append(((a[0]+lo*dx,a[1]+lo*dz),(a[0]+hi*dx,a[1]+hi*dz)))
    cuts=[[(0,a),(1,b)] for a,b in segments]
    # Плоские пересечения задают кандидаты связей, но не доказывают проезд мостов.
    for i,(a,b) in enumerate(segments):
        dx,dz=b[0]-a[0],b[1]-a[1]
        for j in range(i):
            c,d=segments[j];ex,ez=d[0]-c[0],d[1]-c[1]
            determinant=dx*ez-dz*ex
            if abs(determinant)<1e-8:continue
            rx,rz=c[0]-a[0],c[1]-a[1]
            t=(rx*ez-rz*ex)/determinant;u=(rx*dz-rz*dx)/determinant
            if 0<=t<=1 and 0<=u<=1:
                p=(a[0]+t*dx,a[1]+t*dz)
                cuts[i].append((t,p));cuts[j].append((u,p))
    graph={};coords={}
    def node(p: tuple) -> tuple:
        # Двухметровое округление устраняет малые зазоры между концами полилиний.
        key=(round(p[0]/2),round(p[1]/2));coords.setdefault(key,p);graph.setdefault(key,{})
        return key
    for values in cuts:
        values.sort()
        for (_,a),(_,b) in zip(values,values[1:]):
            ka,kb=node(a),node(b)
            if ka!=kb:
                weight=math.dist(a,b)
                graph[ka][kb]=min(graph[ka].get(kb,math.inf),weight)
                graph[kb][ka]=min(graph[kb].get(ka,math.inf),weight)
    # Короткие зазоры SHP считаем только предложенными соединениями; это не доказательство проезда.
    buckets={}
    for key,p in coords.items():
        bucket=(int(p[0]//50),int(p[1]//50))
        for dx in (-1,0,1):
            for dz in (-1,0,1):
                for other in buckets.get((bucket[0]+dx,bucket[1]+dz),[]):
                    distance=math.dist(p,coords[other])
                    if 0<distance<=45:
                        graph[key][other]=min(graph[key].get(other,math.inf),distance)
                        graph[other][key]=min(graph[other].get(key,math.inf),distance)
        buckets.setdefault(bucket,[]).append(key)
    components=[]
    remaining=set(graph)
    while remaining:
        seed=next(iter(remaining));stack=[seed];component=set()
        while stack:
            key=stack.pop()
            if key in component:continue
            component.add(key);remaining.discard(key)
            stack.extend(other for other in graph[key] if other not in component)
        components.append(component)
    # Отдельные подъездные/внутренние линии не соединяются выдуманными рёбрами.
    def nearest(p: tuple, component: set) -> tuple:
        return min(component,key=lambda key:(math.dist(coords[key],p),key))
    def shortest(a: tuple,b: tuple) -> dict:
        component=min(components,key=lambda group: math.dist(a,coords[nearest(a,group)])+math.dist(b,coords[nearest(b,group)]))
        initial,goal=nearest(a,component),nearest(b,component)
        distances={initial:0};parents={};queue=[(0,initial)]
        while queue:
            distance,key=heapq.heappop(queue)
            if distance!=distances[key]:continue
            if key==goal:break
            for other,weight in graph[key].items():
                cost=distance+weight
                if cost<distances.get(other,math.inf):
                    distances[other]=cost;parents[other]=key;heapq.heappush(queue,(cost,other))
        if goal not in distances:raise ValueError('Кандидат дорожного маршрута не связан')
        keys=[goal]
        while keys[-1]!=initial:keys.append(parents[keys[-1]])
        path=[coords[k] for k in keys[::-1]]
        return {'path':[list(a)]+path+[list(b)],'geometry_length_m':distances[goal],
                'endpoint_connector_m':[math.dist(a,path[0]),math.dist(b,path[-1])],
                'status':'предложение по плоскому графу SHP; зазоры до 45 м соединены условно; проходимость/мосты не проверены'}
    a=shortest(start,destinations[0]);b=shortest(destinations[0],destinations[1])
    return [dict(id='R1',name='Кордон → Свалка',**a),dict(id='R2',name='Свалка → Агропром',**b)]


def main() -> None:
    roads=json.loads((HERE/'roads.json').read_text())['roads']
    source=json.loads((HERE/'locations.json').read_text())['locations']
    named={p['name']:p for p in source}
    proposed=[
        dict(id='S1',name='Поселение и точка возврата',center=[13780,1120],radius=[145,125],kind='settlement'),
        dict(id='G1',name='Гараж',center=[13620,1100],radius=[45,45],kind='garage'),
        dict(id='H1',name='Мутанты: окраина Черевача',center=[13887,1714],radius=[170,130],kind='mutant'),
        dict(id='H2',name='Радиация: свалка техники',center=[13754,2387],radius=[150,150],kind='radiation'),
        dict(id='H3',name='Аномалия и артефакт',center=[13400,2130],radius=[110,110],kind='anomaly'),
        dict(id='H4',name='Пси: Южный Агропром',center=[12338,3425],radius=[200,150],kind='psi'),
    ]
    routes=routes_from_roads(roads,tuple(proposed[0]['center']),[tuple(named['Свалка']['position']),tuple(named['НИИ Агропром']['position'])])
    # Пешая петля намеренно не выдаётся за извлечённую дорогу.
    routes.append(dict(id='R3',name='Пеший выход к аномалии',path=[[13780,1120],[13520,1550],[13230,1820],[13270,2130],[13400,2130]],status='эскиз вне дорог; рельеф/коллизии/проходимость не проверены'))
    area=abs(sum(a[0]*b[1]-b[0]*a[1] for a,b in zip(POLYGON,POLYGON[1:]+POLYGON[:1])))/2
    if not all(inside(tuple(z['center']),POLYGON) for z in proposed):raise ValueError('Центр вне участка')
    outside={r['id']:sum(not inside(tuple(p),POLYGON) for p in r['path']) for r in routes}
    if any(outside.values()):raise ValueError(f'Маршрут выходит за границы: {outside}')
    plan=dict(version='MAP-003-v1',approval='awaiting-owner',coordinate_system='local X,Z metres',
              source='MAP-002 decoded terrain/roads/names',polygon=POLYGON,area_km2=area/1e6,
              proposed_zones=proposed,routes=routes,route_vertices_outside=outside,
              streaming='Размер production чанков не выбран; тестировать активный участок и минимум два соседних участка. Граница дизайна не граница серверного процесса.')
    (OUT/'v01-plan-v1.json').write_text(json.dumps(plan,ensure_ascii=False,indent=2))
    image=Image.new('RGB',(2400,2060),'#f4f1e9');draw=ImageDraw.Draw(image)
    f=lambda size,b=False:ImageFont.truetype(BOLD if b else FONT,size)
    left,top,side=100,230,1600
    xmin,zmin,xmax,zmax=BOUNDS
    def xy(x: float,z: float) -> tuple:
        return left+(x-xmin)/(xmax-xmin)*side,top+(zmax-z)/(zmax-zmin)*side
    terrain=np.load(HERE/'wrp-heights.npy')
    crop=np.flipud(terrain[int(zmin/10):int(zmax/10),int(xmin/10):int(xmax/10)])
    norm=np.clip((crop+5)/65,0,1)
    low=np.array([216,227,205]);high=np.array([165,158,137])
    rgb=low*(1-norm[...,None])+high*norm[...,None]
    gy,gx=np.gradient(crop,10);shade=np.clip(1-.18*gx+.25*gy,.70,1.12)
    image.paste(Image.fromarray(np.clip(rgb*shade[...,None],0,255).astype('uint8')).resize((side,side)),(left,top))
    overlay=Image.new('RGBA',image.size);od=ImageDraw.Draw(overlay)
    od.rectangle((left,top,left+side,top+side),fill=(240,239,231,155))
    od.polygon([xy(*p) for p in POLYGON],fill=(0,0,0,0))
    image=Image.alpha_composite(image.convert('RGBA'),overlay)
    draw=ImageDraw.Draw(image)
    for k in range(11000,15500,500):
        if k<xmin or k>xmax:continue
        x,_=xy(k,zmin);draw.line((x,top,x,top+side),fill='#a4afa1',width=1)
        draw.text((x-22,top+side+12),f'{k/1000:g}',font=f(20),fill='#52615a')
    for k in range(500,5000,500):
        _,y=xy(xmin,k);draw.line((left,y,left+side,y),fill='#a4afa1',width=1)
        draw.text((left-52,y-12),f'{k/1000:g}',font=f(20),fill='#52615a')
    for road in roads:
        for line in road['lines']:
            points=[xy(x,z) for x,z in line]
            # Отдельный слой обрежет дорожную геометрию рамкой карты.
            road_layer=Image.new('RGBA',(side,side));rd=ImageDraw.Draw(road_layer)
            rd.line([(x-left,y-top) for x,y in points],fill='#8a7e6e',width=2)
            image.paste(road_layer,(left,top),road_layer)
    draw=ImageDraw.Draw(image)
    boundary=[xy(*p) for p in POLYGON];draw.line(boundary+[boundary[0]],fill='#244c48',width=7)
    colors={'R1':'#2576a2','R2':'#da8a28','R3':'#387d60'}
    for route in routes:
        pts=[xy(*p) for p in route['path']]
        if route['id']=='R3':
            for a,b in zip(pts,pts[1:]):
                length=math.dist(a,b)
                for d in range(0,int(length),26):
                    t=d/length;u=min((d+15)/length,1)
                    draw.line((a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t,a[0]+(b[0]-a[0])*u,a[1]+(b[1]-a[1])*u),fill=colors['R3'],width=7)
        else:
            draw.line(pts,fill='#f7f2e7',width=14);draw.line(pts,fill=colors[route['id']],width=8)
    zone_colors={'mutant':(174,76,48,70),'radiation':(190,139,37,90),'anomaly':(55,131,157,85),'psi':(116,74,151,80),'settlement':(44,117,88,105),'garage':(44,117,88,100)}
    layer=Image.new('RGBA',image.size);zd=ImageDraw.Draw(layer)
    for zone in proposed:
        x,z=zone['center'];rx,rz=zone['radius'];bbox=(*xy(x-rx,z+rz),*xy(x+rx,z-rz))
        color=zone_colors[zone['kind']];zd.ellipse(bbox,fill=color,outline=(*color[:3],255),width=4)
    image=Image.alpha_composite(image,layer);draw=ImageDraw.Draw(image)
    labels={'S1':(-220,80),'G1':(-230,-45),'H1':(75,-20),'H2':(95,5),'H3':(-250,-65),'H4':(-185,85)}
    for zone in proposed:
        x,y=xy(*zone['center']);dx,dy=labels[zone['id']];cx,cy=x+dx,y+dy
        draw.line((x,y,cx,cy),fill='#394c46',width=2)
        draw.rounded_rectangle((cx-34,cy-22,cx+34,cy+22),radius=10,fill='#f9f5eb',outline='#394c46',width=2)
        draw.text((cx-24,cy-15),zone['id'],font=f(24,True),fill='#263e38')
    anchors=['Кордон','Свалка','НИИ Агропром','Деревня Черевач','Южный Агропром','Барахолка']
    shifts={'Кордон':(32,50),'Свалка':(38,-50),'НИИ Агропром':(-175,-65),'Деревня Черевач':(75,40),'Южный Агропром':(-220,-50),'Барахолка':(35,-38)}
    for name in anchors:
        x,y=xy(*named[name]['position']);dx,dy=shifts[name]
        draw.ellipse((x-5,y-5,x+5,y+5),fill='#263e38')
        draw.text((x+dx,y+dy),name,font=f(25,True),fill='#263e38',stroke_width=3,stroke_fill='#f5f2e9')
    # Метки маршрутов находятся рядом с соответствующими путями.
    for name,point in [('R1',(14110,1930)),('R2',(13200,4350)),('R3',(13130,1730))]:
        x,y=xy(*point);draw.rounded_rectangle((x-30,y-21,x+30,y+21),radius=8,fill=colors[name]);draw.text((x-20,y-15),name,font=f(23,True),fill='white')
    draw.text((100,45),'V0.1 / КОРДОН — СВАЛКА — АГРОПРОМ',font=f(41,True),fill='#253835')
    draw.text((100,108),'Вариант 1 • предложение для согласования • не игровая сборка',font=f(26),fill='#55635d')
    draw.text((100,155),f'Исходные: рельеф, дороги, названия. Предложены: граница, маршруты, поселение и угрозы.',font=f(24),fill='#55635d')
    x=1770;y=230
    entries=[('ГРАНИЦЫ',f(27,True),'#253835'),(f'Игровая область ≈ {area/1e6:.2f} км²',f(24),'#253835'),('Тёмный контур — граница V0.1',f(22),'#55635d'),('Приглушено — вне первой версии',f(22),'#55635d'),('',f(15),'#55635d'),('ПОСЕЛЕНИЕ',f(27,True),'#253835'),('S1  Старт / RP / торговец',f(24),'#253835'),('      Задания / личный контейнер',f(22),'#55635d'),('G1  Гараж / одна модель авто',f(24),'#253835'),('',f(15),'#55635d'),('МАРШРУТЫ',f(27,True),'#253835'),('R1  Кордон → Свалка',f(24),colors['R1']),('R2  Ветка к Агропрому',f(24),colors['R2']),('R3  Пеший выход к аномалии',f(24),colors['R3']),('',f(15),'#55635d'),('ОПАСНЫЕ ЗОНЫ',f(27,True),'#253835'),('H1  Один тип мутанта',f(24),'#a64c30'),('H2  Радиация / сбор добычи',f(24),'#9c7423'),('H3  Аномалия / артефакт',f(24),'#367c91'),('H4  Пси / исследование',f(24),'#795b9a'),('',f(15),'#55635d'),('ЦИКЛ ИГРОКА',f(27,True),'#253835'),('Подготовка → задание → выход',f(23),'#253835'),('→ добыча / угроза → возврат',f(23),'#253835'),('→ сдача / торговля / сохранение',f(23),'#253835')]
    for text,style,color in entries:
        draw.text((x,y),text,font=style,fill=color);y+=48 if text else 23
    y=max(y+20,1550)
    for text in ['Маршруты — кандидаты по SHP.', 'Мосты, коллизии и проходимость', 'проверим на Unity blockout.', '', 'Опасности не подтверждены', 'как расположенные здесь в DayZ.', '', 'MAP-003-v1 • awaiting-owner']:
        draw.text((x,y),text,font=f(21),fill='#6b756b');y+=34
    draw.rectangle((left,top,left+side,top+side),outline='#52615a',width=2)
    draw.text((left,top+side+57),'Локальные координаты X/Z, км • север ↑ • сетка 500 м',font=f(24),fill='#52615a')
    draw.text((left,1950),'Граница игрового дизайна ≠ граница чанка или серверного процесса.',font=f(23),fill='#52615a')
    draw.text((left,1990),'Для приёмки: участок + загрузка минимум двух соседних участков; их размер определит R&D.',font=f(22),fill='#52615a')
    image.convert('RGB').save(OUT/'v01-boundaries-v1.png')
    print(json.dumps({'area_km2':area/1e6,'routes':[{k:v for k,v in r.items() if k!='path'} for r in routes],'outside':outside},ensure_ascii=False))


if __name__=='__main__':
    main()
