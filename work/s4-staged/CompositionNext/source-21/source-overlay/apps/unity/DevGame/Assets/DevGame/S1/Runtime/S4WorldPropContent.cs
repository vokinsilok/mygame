using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4WorldPropBinding
    {
        public string AuthoredId, ModelId, ModelSha256, CollisionLodEvidenceSha256, Provenance;
        public GameObject Prefab;
        public Transform Spawn;
        [Range(.01f,40)] public float Mass=1;
        [Range(.05f,2)] public float Radius=.35f;
    }
    // Только ссылки на произведённые авторские prefab. Этот компонент ничего не генерирует в сцене.
    public sealed class S4WorldPropContent : MonoBehaviour
    {
        public S4WorldPropBinding[] Props=Array.Empty<S4WorldPropBinding>();
        public string SeedWorld, SeedOperation;
        readonly HashSet<NetworkManager> registered=new HashSet<NetworkManager>();
        static S4WorldPropContent active;
        public IReadOnlyList<S4WorldPropBinding> Read(NetworkManager network)
        {
            if(Props==null||Props.Length==0||Props.Length>512)throw new InvalidDataException("S4_WORLD_PROP_AUTHORED_CONTENT_REQUIRED");
            var ids=new HashSet<Guid>();
            foreach(var p in Props)
            {
                if(p==null||!Guid.TryParse(p.AuthoredId,out var id)||id==Guid.Empty||!ids.Add(id)||!Guid.TryParse(p.ModelId,out var model)||model==Guid.Empty||!Sha(p.ModelSha256)||!Sha(p.CollisionLodEvidenceSha256)||string.IsNullOrWhiteSpace(p.Provenance)||p.Provenance.Length>512||p.Spawn==null||!Finite(p.Spawn.position)||!Finite(p.Mass)||p.Mass<=0||p.Mass>40||!Finite(p.Radius)||p.Radius<.05f||p.Radius>2)throw new InvalidDataException("S4_WORLD_PROP_AUTHORING_BINDING");
                var root=p.Prefab;
                if(root==null||!root.activeSelf||root.GetComponent<NetworkObject>()==null||root.GetComponent<S4WorldPropReplica>()==null||root.GetComponentsInChildren<Rigidbody>(true).Length!=1||root.GetComponent<Rigidbody>()==null||root.GetComponentsInChildren<NetworkBehaviour>(true).Any(b=>b.GetType().Name=="NetworkTransform"))throw new InvalidDataException("S4_WORLD_PROP_REAL_PREFAB_REQUIRED");
                if(root.GetComponentsInChildren<MonoBehaviour>(true).Any(c=>!(c is NetworkObject)&&!(c is S4WorldPropReplica)))throw new InvalidDataException("S4_WORLD_PROP_SINGLE_GAMEPLAY_OWNER_REQUIRED");
                var body=root.GetComponent<Rigidbody>();var colliders=root.GetComponentsInChildren<Collider>(true);
                if(!body.isKinematic||!body.useGravity||Math.Abs(body.mass-p.Mass)>.001f||colliders.Length==0||!colliders.Any(c=>c.enabled&&!c.isTrigger)||colliders.Any(c=>c is MeshCollider mesh&&!mesh.convex)||colliders.Any(c=>c.enabled&&!c.isTrigger&&(Physics.DefaultRaycastLayers&(1<<c.gameObject.layer))==0))throw new InvalidDataException("S4_WORLD_PROP_PHYSICS_AUTHORING_REQUIRED");
                if(!Meshes(root).Any()||root.GetComponentsInChildren<Renderer>(true).Any(r=>r.sharedMaterials.Any(m=>m==null)))throw new InvalidDataException("S4_WORLD_PROP_MODEL_REQUIRED");
                var lod=root.GetComponent<LODGroup>();if(lod==null||lod.GetLODs().Length<2||lod.GetLODs().Any(l=>l.renderers==null||l.renderers.Length==0||l.renderers.Any(r=>r==null)))throw new InvalidDataException("S4_WORLD_PROP_LOD_REQUIRED");
                if(colliders.Where(c=>c.enabled&&!c.isTrigger).Any(c=>Vector3.Distance(c.bounds.center,root.transform.position)+c.bounds.extents.magnitude>p.Radius+.01f))throw new InvalidDataException("S4_WORLD_PROP_RADIUS_MUST_ENCLOSE_COLLISION");
                if(root.transform.localScale!=Vector3.one||p.Spawn.lossyScale!=Vector3.one)throw new InvalidDataException("S4_WORLD_PROP_METRE_SCALE_REQUIRED");
                // Spawn — отдельный data anchor. Клонируемый декор/коллайдер на нём запрещён.
                if(p.Spawn.GetComponentsInChildren<Renderer>(true).Length!=0||p.Spawn.GetComponentsInChildren<Collider>(true).Length!=0||p.Spawn.GetComponentInParent<NetworkObject>()!=null)throw new InvalidDataException("S4_WORLD_PROP_SPAWN_MUST_BE_DATA_ANCHOR");
            }
            if(active!=null&&active!=this)throw new InvalidDataException("S4_WORLD_PROP_MULTIPLE_CATALOGUES");active=this;
            if(network==null)throw new ArgumentNullException(nameof(network));
            if(registered.Add(network))foreach(var prefab in Props.Select(p=>p.Prefab).Distinct())network.AddNetworkPrefab(prefab);
            return Props;
        }
        public bool ConfirmedSeed(Guid world,out Guid operation)
        {operation=Guid.Empty;return Guid.TryParse(SeedWorld,out var configured)&&configured==world&&Guid.TryParse(SeedOperation,out operation)&&operation!=Guid.Empty;}
        public string Signature()
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true))
            {foreach(var p in Props.OrderBy(p=>p.AuthoredId,StringComparer.Ordinal)){w.Write(Guid.Parse(p.AuthoredId).ToByteArray());w.Write(Guid.Parse(p.ModelId).ToByteArray());w.Write(p.ModelSha256);w.Write(p.CollisionLodEvidenceSha256);w.Write(p.Provenance);w.Write(p.Mass);w.Write(p.Radius);Write(w,p.Spawn.position);var q=p.Spawn.rotation;w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}w.Flush();using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));}
        }
        // Вызывается streamer до collision-ready. Один dynamic model не остаётся baked static collider.
        // Проверяется и исходный spawn: после переноса prop сохранённый декор не клонируется заново.
        public static bool StaticTileIsValid(GameObject root)
        {
            if(root.GetComponentsInChildren<S4WorldPropReplica>(true).Length!=0)return false;
            if(active==null)return false;
            foreach(var p in active.Props)
            {
                var meshes=new HashSet<Mesh>(Meshes(p.Prefab).Concat(p.Prefab.GetComponentsInChildren<MeshCollider>(true).Select(c=>c.sharedMesh).Where(m=>m!=null)));
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                    if(filter.sharedMesh!=null&&meshes.Contains(filter.sharedMesh))return false;
                foreach(var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))if(renderer.sharedMesh!=null&&meshes.Contains(renderer.sharedMesh))return false;
                foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))if(collider.sharedMesh!=null&&meshes.Contains(collider.sharedMesh))return false;
                foreach(var collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if(collider.enabled&&!collider.isTrigger&&p.Prefab.GetComponentsInChildren<Collider>(true).Any(authored=>authored.enabled&&!authored.isTrigger&&SameAuthoredBounds(collider.bounds,authored.bounds,p.Prefab.transform,p.Spawn)))return false;
                    if(collider.enabled&&!collider.isTrigger&&collider.bounds.SqrDistance(p.Spawn.position)<p.Radius*p.Radius&&collider.GetComponentsInChildren<MeshFilter>(true).Any(f=>f.sharedMesh!=null&&meshes.Contains(f.sharedMesh)))return false;
                }
            }
            return true;
        }
        static bool SameAuthoredBounds(Bounds actual,Bounds authored,Transform prefab,Transform spawn)
        {
            var matrix=spawn.localToWorldMatrix*prefab.worldToLocalMatrix;var expected=new Bounds(matrix.MultiplyPoint3x4(authored.center),Vector3.zero);
            for(int bits=0;bits<8;bits++){var corner=authored.center+Vector3.Scale(authored.extents,new Vector3((bits&1)==0?-1:1,(bits&2)==0?-1:1,(bits&4)==0?-1:1));expected.Encapsulate(matrix.MultiplyPoint3x4(corner));}
            return Vector3.Distance(actual.center,expected.center)<.005f&&Vector3.Distance(actual.extents,expected.extents)<.005f;
        }
        static IEnumerable<Mesh> Meshes(GameObject root)=>root.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Concat(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh)).Where(m=>m!=null);
        static bool Sha(string s)=>s!=null&&s.Length==64&&s.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static bool Finite(Vector3 v)=>Finite(v.x)&&Finite(v.y)&&Finite(v.z);
        static void Write(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        void OnDestroy(){if(active==this)active=null;}
    }
}
