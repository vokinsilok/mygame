from pathlib import Path
import re,json,hashlib
packet=Path(__file__).resolve().parent;repo=packet.parents[2]
source=repo/'assets-source/s4/actors-and-vehicles/vehicles'
complete_path=repo/'apps/unity/DevGame/Assets/DevGame/S4/Content/ActorsVehicles/v5/BallisticsFinalization/v1/COMPLETE.json'
complete=json.loads(complete_path.read_text());data=[];evidence=[]
for entry in complete['prefabs']:
 model=entry['model'];prefab=repo/'apps/unity/DevGame'/entry['prefab'];raw=prefab.read_text();asset=json.loads((source/model/'asset.json').read_text());blocks=re.split(r'^--- !u!(\d+) &(-?\d+)\s*\n',raw,flags=re.M)
 names={};parents={};transforms={};renderer_go={}
 for i in range(1,len(blocks),3):
  kind,identity,body=int(blocks[i]),blocks[i+1],blocks[i+2]
  if kind==1:
   match=re.search(r'^  m_Name: (.*)$',body,re.M)
   if match:names[identity]=match.group(1).strip('"')
  if kind==4:
   go=re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}',body,re.M);father=re.search(r'^  m_Father: \{fileID: (-?\d+)\}',body,re.M)
   if go and father:transforms[identity]=go.group(1);parents[go.group(1)]=father.group(1)
  if kind in (23,137):
   match=re.search(r'^  m_GameObject: \{fileID: (-?\d+)\}',body,re.M)
   if match:renderer_go[identity]=match.group(1)
 def path(go):
  chain=[]
  while go in names:
   chain.append(names[go]);father=parents.get(go,'0')
   if father=='0':break
   go=transforms[father]
  return '/'.join(reversed(chain[:-1]))
 actual={names[g]:path(g) for g in renderer_go.values()}
 lodnames=[lod['meshes'] for lod in asset['lods']]
 assert set(actual)==set(sum(lodnames,[])),(model,'source/actual renderer set drift')
 slots=sorted(x['slot'] for x in entry['parts']);assignment={}
 for part in entry['parts']:
  for query in part['queryPaths']:
   parent=query.rsplit('/',1)[0]
   matches=[name for name,p in actual.items() if p==parent]
   if matches:
    name=matches[0];assert name in lodnames[0];assert name not in assignment or assignment[name]==part['slot'];assignment[name]=part['slot']
 # Explicit source-authored attachment groups; exact names are resolved and frozen below, never guessed at runtime.
 attachments={'battery':['BatteryTerminal'],'engine':['CoolingFin','ExhaustPipe','EngineVent']}
 for slot,prefixes in attachments.items():
  if slot not in slots:continue
  for name in lodnames[0]:
   if any(name==prefix or name.startswith(prefix+'.') for prefix in prefixes):
    assert name not in assignment or assignment[name]==slot;assignment[name]=slot
 # All remaining original shell, cabin and trim meshes are body components; there is no seat-removal slot.
 for name in lodnames[0]:assignment.setdefault(name,'body')
 renderer_rows=[]
 for level,group in enumerate(lodnames):
  for name in group:
   base=name if level==0 else name.removesuffix('_LOD'+str(level))
   assert base in assignment,(model,name,'missing exact source LOD relation')
   renderer_rows.append({'Path':actual[name],'Slot':assignment[base],'Lod':level})
 data.append({'Model':model,'Slots':slots,'Renderers':renderer_rows})
 evidence.append({'model':model,'prefab':entry['prefab'],'prefabSha256':hashlib.sha256(prefab.read_bytes()).hexdigest(),'sourceAssetSha256':hashlib.sha256((source/model/'asset.json').read_bytes()).hexdigest(),'renderersPerLod':[len(x) for x in lodnames],'slots':slots,'noExternallyRenderedGeometry':[slot for slot in slots if not any(r['Slot']==slot for r in renderer_rows)],'querySlotCrosscheck':True})
json_literal=json.dumps({'Models':data},separators=(',',':'),ensure_ascii=False).replace('"','""')
header='''using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Exact generated data from frozen authored LOD names + actual post-ballistic prefab paths.
    // No runtime nearest-part, suffix classification or guessed renderer name fallback.
    public static class S4VehicleVisiblePartsCatalog
    {
        public const string DamageShaderAsset="Assets/DevGame/S4/Resources/S4VehiclePartsRemains.shader";
        public const string DamageShaderResource="S4VehiclePartsRemains";
        [Serializable]sealed class Document{public Model[] Models;}
        [Serializable]sealed class Model{public string Model;public string[] Slots;public Row[] Renderers;}
        [Serializable]sealed class Row{public string Path,Slot;public int Lod;}
        public sealed class Binding
        {
            public string ModelId;public string[] Slots;public Renderer[] Renderers;public int[] RendererSlots;public ulong Layout;
        }
        static Document document;
        public static void ValidatePrefab(GameObject root){Bind(root);}
        public static Shader RequireDamageShader(){var shader=Resources.Load<Shader>(DamageShaderResource);if(shader==null)throw new InvalidOperationException("S4_VISIBLE_PARTS_DAMAGE_SHADER_MISSING");return shader;}
        public static Binding Bind(GameObject root)
        {
            if(root==null)throw new ArgumentNullException(nameof(root));
            if(document==null)document=JsonUtility.FromJson<Document>(Data);
            var group=root.GetComponent<LODGroup>();var rig=root.GetComponent<S4VehicleBallisticRig>();
            if(group==null||rig==null||group.GetLODs().Length!=3)throw new InvalidOperationException("S4_VISIBLE_PARTS_REAL_RIG_LOD3_REQUIRED");
            var lods=group.GetLODs();var actual=new Dictionary<string,Renderer>(StringComparer.Ordinal);
            for(int i=0;i<3;i++)foreach(var r in lods[i].renderers)
            {if(r==null||!r.transform.IsChildOf(root.transform)||r.sharedMaterials.Any(m=>m==null))throw new InvalidOperationException("S4_VISIBLE_PARTS_RENDERER_REQUIRED");actual.Add(Path(root.transform,r.transform),r);}
            if(root.GetComponentsInChildren<Renderer>(true).Length!=actual.Count)throw new InvalidOperationException("S4_VISIBLE_PARTS_UNDECLARED_RENDERER");
            var matches=document.Models.Where(m=>m.Renderers.Length==actual.Count&&m.Renderers.All(r=>actual.ContainsKey(r.Path))).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("S4_VISIBLE_PARTS_UNKNOWN_MATRIX");var model=matches[0];
            var slots=rig.Parts.Select(p=>p.SlotId).OrderBy(s=>s,StringComparer.Ordinal).ToArray();if(!slots.SequenceEqual(model.Slots))throw new InvalidOperationException("S4_VISIBLE_PARTS_SLOT_MATRIX");
            var byPath=model.Renderers.ToDictionary(r=>r.Path,StringComparer.Ordinal);
            for(int i=0;i<3;i++)foreach(var r in lods[i].renderers)if(byPath[Path(root.transform,r.transform)].Lod!=i)throw new InvalidOperationException("S4_VISIBLE_PARTS_LOD_MEMBERSHIP");
            foreach(var part in rig.Parts)foreach(var shape in part.QueryShapes)
            {var renderer=shape.GetComponentInParent<Renderer>(true);if(renderer!=null&&(!actual.ContainsValue(renderer)||byPath[Path(root.transform,renderer.transform)].Slot!=part.SlotId))throw new InvalidOperationException("S4_VISIBLE_PARTS_QUERY_SLOT_MISMATCH");}
            return new Binding{ModelId=model.Model,Slots=slots,Layout=S4VehiclePublicParts.LayoutFor(model.Model,slots),Renderers=model.Renderers.Select(r=>actual[r.Path]).ToArray(),RendererSlots=model.Renderers.Select(r=>Array.IndexOf(slots,r.Slot)).ToArray()};
        }
        static string Path(Transform root,Transform node){var names=new List<string>();for(var t=node;t!=root;t=t.parent){if(t==null)throw new InvalidOperationException("S4_VISIBLE_PARTS_PATH_OUTSIDE_ROOT");names.Add(t.name);}names.Reverse();return string.Join("/",names);}
        const string Data=@"'''
# C# forbids a member with the same name as its enclosing type.
header=header.replace('sealed class Model{public string Model;','sealed class ModelSpec{public string Model;').replace('public Model[] Models','public ModelSpec[] Models')
out=packet/'proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleVisiblePartsCatalog.cs';out.write_text(header+json_literal+'";\n    }\n}\n')
(packet/'MAPPING-EVIDENCE.json').write_text(json.dumps({'schema':'devgame-vehicle-visible-parts-mapping-v1','ballisticCompleteSha256':hashlib.sha256(complete_path.read_bytes()).hexdigest(),'models':evidence,'runtimeFallback':'none; exact paths/LOD membership/query-slot checks','prefabsMutated':False},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'models':len(data),'renderers':sum(len(x['Renderers'])for x in data),'prefabsMutated':False}))
