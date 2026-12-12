from pathlib import Path
import json,shapely,numpy as np
S=Path(__file__).parent/'top-envelope-r3.py';g={'__file__':str(S)};exec(compile(S.read_text().split('for i,poly in enumerate(cp):')[0],str(S),'exec'),g)
x=json.loads((S.parent/'TOP-ENVELOPE-r3.json').read_text())
for i in [14669,14670]:
 print('source',i,'triangle',g['cs'][i].tolist(),'polygon',g['cp'][i].wkt)
 p=next(p for p in x['parts'] if p['source']==i);geo=shapely.from_wkb(p['wkb']);print('visible',geo.wkt,'valid',geo.is_valid,'area',geo.area)
 j=14670 if i==14669 else 14669;c=g['above'](j,i);print('above',c.wkt if c is not None else None);print('sourceOverlap',shapely.intersection(g['cp'][i],g['cp'][j]).area)
 # Other raw source triangles that actually cover the middle of the problematic cell.
pt=shapely.Point(-24.4,.4);ix=g['ct'].query(pt,predicate='intersects');print('middle covering sourceIds',ix.tolist());print('middle heights',(g['planes'][ix,:2]@np.array([pt.x,pt.y])+g['planes'][ix,2]).tolist())
