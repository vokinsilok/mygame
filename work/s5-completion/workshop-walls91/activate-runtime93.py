from pathlib import Path
import hashlib,json,re,shutil
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent;H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
plan=json.loads((D/'COPLANAR93.json').read_text());verified=json.loads((D/'COPLANAR93-VERIFIED.json').read_text());assert verified['meshCount']==10
O=P/'Assets/DevGame/S1/Resources/S5WorkshopWalls93';assert not O.exists();O.mkdir(parents=True)
archive=D/'baked-coplanar93';archive.mkdir(exist_ok=False);bindings=[]
for row in plan['meshes']:
 src=P/row['new'];assert H(src)==row['newSha256'];shutil.copy2(src,archive/src.name);shutil.copy2(Path(str(src)+'.meta'),archive/(src.name+'.meta'))
 dest=O/src.name;src.rename(dest);Path(str(src)+'.meta').rename(Path(str(dest)+'.meta'));assert H(dest)==row['newSha256']
 original=next(x for x in plan['sourceRows'] if x['path']==row['old']);name=re.search(r'(?m)^  m_Name: (.+)$',(P/row['old']).read_text())[1]
 bindings.append({'scene':Path(row['scene']).stem,'sourceMeshName':name,'sourceVertices':original['vertices'],'sourceIndices':original['triangles']*3,'source':row['old'],'sourceSha256':row['oldSha256'],'resource':str(dest.relative_to(P)),'resourceKey':'S5WorkshopWalls93/'+dest.stem,'resourceSha256':H(dest),'resourceGuid':row['newGuid'],'resourceVertices':row['afterTriangles']*3})
data={'status':'BOUNDED_CLIENT_VISUAL_MESH_REPLACEMENT_BINDINGS','bindings':bindings,'coplanarPlanSha256':H(D/'COPLANAR93.json'),'geometryVerificationSha256':H(D/'COPLANAR93-VERIFIED.json'),'actualEditorRenderSha256':H(D/'preview-r8/RESULT.json'),'sourceScenesOrPhysicsOrLightsOrMaterialsChanged':False}
(D/'RUNTIME-BINDINGS93.json').write_text(json.dumps(data,indent=2)+'\n')
before=D/'runtime93-before';before.mkdir(exist_ok=False)
p=P/'Assets/DevGame/S1/Runtime/S3ApprovedRenderProfile.cs';shutil.copy2(p,before/p.name);old=p.read_text();quality=old[old.index('            // На маленьком'):old.index('            applied = camera;')+len('            applied = camera;')]
entries='\n'.join('            new WallBinding('+','.join(json.dumps(x) if isinstance(x,str) else str(x) for x in [b['scene'],b['sourceMeshName'],b['sourceVertices'],b['sourceIndices'],b['resourceKey']])+'),' for b in bindings)
source='''using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1
{
    public sealed class S3ApprovedRenderProfile : MonoBehaviour
    {
        Camera applied;
        Scene workshopScene;
        public Scene WorkshopScene=>workshopScene;
        public int WorkshopWallRepairCount { get {int count=0;foreach(var pair in workshopWalls)if(pair.Key!=null&&pair.Key.sharedMesh==pair.Value.Replacement)count++;return count;} }
        sealed class WallOverride {public Mesh Original,Replacement;}
        readonly Dictionary<MeshFilter,WallOverride> workshopWalls=new Dictionary<MeshFilter,WallOverride>();
#if !UNITY_SERVER
        readonly struct WallBinding
        {
            public readonly string Scene,Source,Resource;public readonly int Vertices,Indices;
            public WallBinding(string scene,string source,int vertices,int indices,string resource){Scene=scene;Source=source;Vertices=vertices;Indices=indices;Resource=resource;}
        }
        static readonly WallBinding[] WallBindings={
ENTRIES
        };
        bool wallsInitialized;
        void Awake(){workshopScene=gameObject.scene;}
        void OnEnable(){SceneManager.sceneLoaded+=WallSceneLoaded;SceneManager.sceneUnloaded+=WallSceneUnloaded;}
        void WallSceneLoaded(Scene scene,LoadSceneMode mode){var game=GetComponent<S1Game>();if(game!=null&&!game.IsDedicated&&game.S4WorldProfile)ApplyWorkshopWalls(scene);}
        void WallSceneUnloaded(Scene scene){var gone=new List<MeshFilter>();foreach(var pair in workshopWalls)if(pair.Key==null)gone.Add(pair.Key);foreach(var key in gone)workshopWalls.Remove(key);}
        void ApplyWorkshopWalls(Scene scene)
        {
            if(!scene.IsValid()||!scene.isLoaded)return;
            bool selected=false;foreach(var b in WallBindings)if(scene.name==b.Scene){selected=true;break;}if(!selected)return;
            foreach(var root in scene.GetRootGameObjects())foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null||workshopWalls.ContainsKey(filter)||filter.GetComponent<MeshRenderer>()==null)continue;
                foreach(var binding in WallBindings)
                {
                    var original=filter.sharedMesh;
                    if(scene.name!=binding.Scene||original.name!=binding.Source||original.vertexCount!=binding.Vertices||original.subMeshCount!=1||original.GetIndexCount(0)!=(uint)binding.Indices)continue;
                    var matrix=filter.transform.localToWorldMatrix;bool identity=true;for(int a=0;a<4;a++)for(int b=0;b<4;b++)if(Mathf.Abs(matrix[a,b]-(a==b?1:0))>1e-6f)identity=false;if(!identity)continue;
                    var replacement=Resources.Load<Mesh>(binding.Resource);if(replacement==null){Debug.LogError("S5_WORKSHOP_REPAIR_RESOURCE_MISSING");continue;}
                    // MeshFilter only: materials, lights, author assets and MeshCollider stay untouched.
                    workshopWalls.Add(filter,new WallOverride{Original=original,Replacement=replacement});filter.sharedMesh=replacement;break;
                }
            }
        }
        void Update()
        {
            var game=GetComponent<S1Game>();if(game==null||game.IsDedicated)return;
            if(game.S4WorldProfile&&!wallsInitialized){for(int i=0;i<SceneManager.sceneCount;i++)ApplyWorkshopWalls(SceneManager.GetSceneAt(i));wallsInitialized=true;}
            if(game.LocalPlayer==null)return;var camera=game.LocalPlayer.GetComponentInChildren<Camera>();if(camera==null||camera==applied)return;
QUALITY
        }
        void OnDisable()
        {
            SceneManager.sceneLoaded-=WallSceneLoaded;SceneManager.sceneUnloaded-=WallSceneUnloaded;
            foreach(var pair in workshopWalls)if(pair.Key!=null&&pair.Key.sharedMesh==pair.Value.Replacement)pair.Key.sharedMesh=pair.Value.Original;
            workshopWalls.Clear();wallsInitialized=false;applied=null;
        }
#endif
    }
}
'''.replace('ENTRIES',entries).replace('QUALITY',quality)
p.write_text(source)
p=P/'Assets/DevGame/S3/Verification/S3GameplayProbe.cs';shutil.copy2(p,before/p.name);s=p.read_text();needle='            result["workshop_scene"]=';assert s.count(needle)==1;s=s.replace(needle,'            result["workshop_wall_repair_count"]=game.GetComponent<S3ApprovedRenderProfile>()?.WorkshopWallRepairCount??0;\n'+needle);p.write_text(s)
print(json.dumps({'clientVisualResources':len(bindings),'runtimeBindingsSha256':H(D/'RUNTIME-BINDINGS93.json'),'authorScenesLightsMaterialsCollisionOrDataChanged':False,'lagCompensationActivated':False}))
