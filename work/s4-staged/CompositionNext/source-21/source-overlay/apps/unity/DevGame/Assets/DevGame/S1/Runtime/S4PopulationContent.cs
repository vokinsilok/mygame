using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.World.Population;
using DevGame.S1.Zone;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace DevGame.S1
{
    [Serializable] public sealed class S4PopulationDenBinding
    {
        public string AuthoredId,Profile;
        public Transform Origin;
        public Transform[] Migration=Array.Empty<Transform>();
        [Range(1,100)] public int Capacity=1;
    }
    [Serializable] public sealed class S4PopulationRoleBinding
    {
        public string Profile;
        public GameObject Prefab;
    }
    // Авторская сцена, не генератор. Пустые ссылки — явная причина блокировки S4 admission.
    public sealed class S4PopulationContent : MonoBehaviour
    {
        public LayerMask OpaqueLayers;
        public int NavMeshAreaMask=-1;
        public S4PopulationDenBinding[] Dens=Array.Empty<S4PopulationDenBinding>();
        public S4PopulationRoleBinding[] Roles=Array.Empty<S4PopulationRoleBinding>();
        [Tooltip("Подтверждённая отдельная content operation только для этого нового world UUID; не recovery switch.")]
        public string SeedWorld,SeedOperation;
        readonly Dictionary<NetworkManager,HashSet<GameObject>> registered=new Dictionary<NetworkManager,HashSet<GameObject>>();
        public IReadOnlyList<PopulationDen> ReadDens(IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            if(OpaqueLayers.value==0||NavMeshAreaMask==0||Dens==null||Dens.Length==0||Dens.Length>256)throw new InvalidDataException("S4_POPULATION_AUTHORED_DENS_REQUIRED");
            var result=new List<PopulationDen>();
            foreach(var d in Dens)
            {
                if(d==null||!Guid.TryParse(d.AuthoredId,out var id)||id==Guid.Empty||d.Origin==null||!profiles.ContainsKey(d.Profile)||d.Capacity<1||d.Capacity>100||d.Migration==null||d.Migration.Length>64||d.Migration.Any(t=>t==null))throw new InvalidDataException("S4_POPULATION_DEN_BINDING");
                foreach(var point in new[]{d.Origin}.Concat(d.Migration))
                    if(!NavMesh.SamplePosition(point.position,out var nav,.5f,NavMeshAreaMask)||Vector3.Distance(point.position,nav.position)>.5f)throw new InvalidDataException("S4_POPULATION_AUTHORED_NAVMESH_REQUIRED:"+d.AuthoredId);
                var path=new NavMeshPath();var previous=d.Origin.position;
                foreach(var point in d.Migration)
                {if(!NavMesh.CalculatePath(previous,point.position,NavMeshAreaMask,path)||path.status!=NavMeshPathStatus.PathComplete)throw new InvalidDataException("S4_POPULATION_MIGRATION_NAVMESH_REQUIRED:"+d.AuthoredId);previous=point.position;}
                result.Add(new PopulationDen{Id=id,Profile=d.Profile,Position=Point(d.Origin.position),Capacity=d.Capacity,Migration=d.Migration.Select(t=>Point(t.position)).ToList()});
            }
            if(result.Select(d=>d.Id).Distinct().Count()!=result.Count||profiles.Keys.Any(k=>!result.Any(d=>d.Profile==k)))throw new InvalidDataException("S4_POPULATION_ALL16_DENS_REQUIRED");
            return result;
        }
        public Dictionary<string,GameObject> ReadRoles(IReadOnlyDictionary<string,PopulationProfile> profiles,NetworkManager network)
        {
            if(Roles==null||Roles.Length!=profiles.Count||Roles.Any(r=>r==null||!profiles.ContainsKey(r.Profile))||Roles.Select(r=>r.Profile).Distinct().Count()!=profiles.Count)throw new InvalidDataException("S4_POPULATION_ALL16_MODELS_REQUIRED");
            var result=new Dictionary<string,GameObject>(StringComparer.Ordinal);
            foreach(var role in Roles)
            {
                var prefab=role.Prefab;
                if(prefab==null||!prefab.activeSelf||prefab.GetComponent<NetworkObject>()==null||prefab.GetComponent<S4PopulationReplica>()==null||!prefab.GetComponentsInChildren<Collider>(true).Any(c=>c.enabled&&!c.isTrigger&&(Physics.DefaultRaycastLayers&(1<<c.gameObject.layer))!=0&&(OpaqueLayers.value&(1<<c.gameObject.layer))!=0)||!prefab.GetComponentsInChildren<Renderer>(true).Any(r=>r is SkinnedMeshRenderer skinned?skinned.sharedMesh!=null:r.GetComponent<MeshFilter>()?.sharedMesh!=null)||prefab.GetComponentsInChildren<Rigidbody>(true).Any(body=>!body.isKinematic)||prefab.GetComponentsInChildren<NetworkBehaviour>(true).Any(b=>b.GetType().Name=="NetworkTransform"))throw new InvalidDataException("S4_POPULATION_REAL_PREFAB_REQUIRED:"+role.Profile);
                prefab.GetComponent<S4PopulationReplica>().ValidateContent(profiles[role.Profile]);
                result.Add(role.Profile,prefab);
            }
            // Список должен быть одинаковым в authored server/client build, до StartServer/StartClient.
            if(!registered.TryGetValue(network,out var known)){known=new HashSet<GameObject>();registered.Add(network,known);}
            foreach(var prefab in result.Values.Distinct())if(!known.Contains(prefab)){network.AddNetworkPrefab(prefab);known.Add(prefab);}
            return result;
        }
        public bool ConfirmedSeed(Guid world,out Guid operation)
        {operation=Guid.Empty;return Guid.TryParse(SeedWorld,out var configured)&&configured==world&&Guid.TryParse(SeedOperation,out operation)&&operation!=Guid.Empty;}
        public static string Signature(IEnumerable<PopulationDen> dens)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true))
            {foreach(var d in dens.OrderBy(d=>d.Id)){w.Write(d.Id.ToByteArray());w.Write(d.Profile);w.Write(d.Capacity);Write(w,d.Position);w.Write(d.Migration.Count);foreach(var p in d.Migration)Write(w,p);}w.Flush();using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));}
        }
        static void Write(BinaryWriter w,PopulationPoint p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
        public static PopulationPoint Point(Vector3 p)=>new PopulationPoint(p.x,p.y,p.z);
    }
}
