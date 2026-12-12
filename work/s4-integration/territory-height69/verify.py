#!/usr/bin/env python3
"""Read-only source/input checks for height69; no Unity, physics or product-rule imitation."""
from pathlib import Path
import ast, hashlib, json, re
HERE=Path(__file__).resolve().parent
ROOT=next(p for p in HERE.parents if (p/'CURRENT.md').is_file() and (p/'apps/unity/DevGame').is_dir())
PROJECT=ROOT/'apps/unity/DevGame'
EDITOR=HERE/'proposed/apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
pins=json.loads((EDITOR/'S4TerritoryHeight69Pins.json').read_text())
for row in pins['Inputs']: assert sha(PROJECT/row['Path'])==row['Sha256'],row['Path']
helper=(EDITOR/'S4RepairTerritoryHeight69.cs').read_text()
assert 'const string PinsSha = "'+sha(EDITOR/'S4TerritoryHeight69Pins.json')+'"' in helper
old='Assets/DevGame/S4/OriginalWorld/original-002/Repairs/special-nav-046'
full=json.loads((PROJECT/old/'manifest-navigable.json').read_text());runtime=json.loads((PROJECT/old/'manifest-runtime.json').read_text());layout=json.loads((PROJECT/'Assets/DevGame/S4/AuthoringInputs/world-v4/zone-layout.json').read_text());cat=json.loads((PROJECT/full['NavigationSourceCatalog']).read_text())
assert full['Territories']==runtime['Territories'] and len(full['SourcePins'])==19695
assert sha(PROJECT/'Assets/DevGame/S4/AuthoringInputs/world-v4/zone-layout.json')==full['LayoutSha256']
assert len(pins['RelevantTiles'])==9 and len(pins['WalkableSources'])==27
for row in pins['WalkableSources']:
 catalogrow=next(c for c in cat['Tiles'] if c['Id']==row['Tile'])
 assert row['CatalogSourcePath']==catalogrow['SourcePath'] and row['CatalogSourceSha256']==catalogrow['Sha256']
 assert sha(PROJECT/row['CatalogSourcePath'])==row['CatalogSourceSha256']
 sources=json.loads((PROJECT/row['CatalogSourcePath']).read_text())['Sources']
 assert sum(s['Id']==row['Id'] for s in sources)==1
 assert row['Kind'] in ('Terrain','Road','Floor','Deck')
checks=[]
for t in full['Territories']:
 a=t['GroundAnchor'];b=t['MeasuredBounds'];lo=b['m_Center']['y']-b['m_Extent']['y'];hi=b['m_Center']['y']+b['m_Extent']['y']
 spec=next(s for s in layout['territories'] if s['id']==t['Id'])
 assert spec['radiusMeters']==t['RadiusMeters'] and t['MeasuredGroundSamples']==441
 assert sum(x*x*25+z*z*25<=t['RadiusMeters']**2 for x in range(-12,13) for z in range(-12,13))==441
 anchors=[s for s in full['Anchors'] if s['PlaceId']==t['PlaceId'] and s['Kind'] in ('place-ground','search-source-candidate') and (s['Position']['x']-a['x'])**2+(s['Position']['z']-a['z'])**2<=t['RadiusMeters']**2]
 checks.append({'id':t['Id'],'oldMinimumY':lo,'oldMaximumY':hi,'groundY':a['y'],'canonicalOffsets':[spec['minimumHeightOffset'],spec['maximumHeightOffset']],'oldMeasuredGroundSamples':441,'publicMeasuredSupports':len(anchors),'supportsOutsideOldY':[s['Id'] for s in anchors if s['Position']['y']<lo or s['Position']['y']>hi]})
bridge=next(t for t in checks if t['id']=='zone-territory-river-bridge');assert set(bridge['supportsOutsideOldY'])=={'river-bridge/ground','river-bridge/search-a','river-bridge/search-b'}
scene=PROJECT/'Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity';text=scene.read_text();bootstrapmeta=(PROJECT/'Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs.meta').read_text();guid=re.search(r'^guid: ([0-9a-f]{32})$',bootstrapmeta,re.M).group(1)
blocks=[b.group(0) for b in re.finditer(r'^--- !u!114 &[^\r\n]+\r?\n.*?(?=^--- !u!|\Z)',text,re.M|re.S) if 'guid: '+guid+',' in b.group(0)]
assert len(blocks)==1
assert blocks[0].count('  OriginalManifest: {fileID: 4900000, guid: f1bf20dc9939a4859b6dce582260fa18, type: 3}')==1
assert blocks[0].count('  ExpectedManifestSha256: 55345bcd4c89642324ba07ee8bb334cd04d8122d2092f5cee7145f8acc200ddb')==1
assert sha(scene)==sha(HERE/'preimages/ZoneWorld_S4.unity')=='8fbf7da176f7c67664c93de30b954169a855f27edb5e5e6de9ad67b9b998394f'
for row in pins['Inputs']: assert sha(PROJECT/row['Path'])==row['Sha256'],row['Path']
report={'status':'SOURCE_CHECKED_NOT_MEASURED','inputsPinned':len(pins['Inputs']),'walkableReferences':27,'relevantTiles':9,'gridPointsPerTerritory':441,'totalGridPoints':2646,'oldSourcePinEntriesPreserved':19695,'existingBootstrapBlocks':1,'sceneUnchanged':True,'territories':checks,'notVerified':['Unity API compilation','actual Collider.Raycast/ComputePenetration results','new measured bounds/hash','actual Contains/VisibleProgress probes (run only after actual measured points)','scene reimport/binding','game/native/T4']}
(HERE/'evidence/STATIC-CHECKS.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Source/input checks complete:25pins,27explicitwalkables,9tiles,6x441 grid plan, existing bridge defect reproduced as JSON geometry; Unity not run.')
