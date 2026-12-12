using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        const int MaximumNavigationPins=2048,MaximumNavigationTiles=192,MaximumNavigationPaths=2048;
        const double NavigationDeadlineSeconds=180;
        const float NavigationNeighborOverlapMetres=2;
        PopulationDen[] validatedDens;
        string validatedSignature,validatedManifestSha,validatedRevision;
        Guid validatedWorld;
        S4WorldBootstrap validatedBootstrap;
        bool navigationPreparing;
        readonly struct NavigationPin
        {
            public readonly Vector3 Position;
            public readonly float Radius;
            public NavigationPin(Vector3 position,float radius){Position=position;Radius=radius;}
        }

        // До первого ReadDens сервер ждёт настоящие collision/NavMesh tiles, а не только endpoints.
        // Запись мира/seed здесь не выполняется. Все lease принадлежат только этому preflight.
        public async Task PrepareNavigationAsync(S4WorldBootstrap bootstrap,IReadOnlyDictionary<string,PopulationProfile> profiles,CancellationToken token)
        {
            if(bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||bootstrap.Surface==null)
                throw new InvalidDataException("S4_POPULATION_NAVIGATION_BOOTSTRAP_REQUIRED");
            if(navigationPreparing)throw new InvalidOperationException("S4_POPULATION_NAVIGATION_ALREADY_PREPARING");
            if(validatedDens!=null)
            {
                if(validatedBootstrap!=bootstrap)throw new InvalidDataException("S4_POPULATION_NAVIGATION_SCOPE_CHANGED");
                token.ThrowIfCancellationRequested();ReadDens(profiles);return;
            }
            var surface=bootstrap.Surface;var leases=new List<Guid>();
            float preloadAtStart=surface.PreloadMeters;int residentLimitAtStart=surface.MaximumResidentScenes;
            double began=Time.realtimeSinceStartupAsDouble;
            navigationPreparing=true;
            try
            {
                void Check()
                {
                    token.ThrowIfCancellationRequested();
                    double elapsed=Time.realtimeSinceStartupAsDouble-began;
                    if(bootstrap==null||!bootstrap.Initialized||bootstrap.Stopping||surface==null||bootstrap.Surface!=surface)
                        throw new InvalidOperationException("S4_POPULATION_NAVIGATION_STOPPED");
                    if(!string.IsNullOrEmpty(surface.Failure))throw new InvalidOperationException("S4_POPULATION_NAVIGATION_TILE_FAILED");
                    if(surface.PreloadMeters!=preloadAtStart||surface.MaximumResidentScenes!=residentLimitAtStart)
                        throw new InvalidOperationException("S4_POPULATION_NAVIGATION_SURFACE_CHANGED");
                    if(!double.IsFinite(elapsed)||elapsed<0||elapsed>NavigationDeadlineSeconds)
                        throw new TimeoutException("S4_POPULATION_NAVIGATION_DEADLINE");
                }
                Check();
                var definitions=ReadAuthoredDens(profiles);
                string signature=GeometrySignature(definitions,profiles);
                Guid world=bootstrap.WorldId;string revision=bootstrap.Revision,manifestSha=bootstrap.ManifestSha256;
                float tile=surface.NavigationTileMeters;
                if(!float.IsFinite(tile)||tile<32||tile>4096||surface.MaximumResidentScenes<1)
                    throw new InvalidDataException("S4_POPULATION_NAVIGATION_SURFACE_REQUIRED");
                float step=Mathf.Min(tile*.5f,320),radius=step*.5f+NavigationNeighborOverlapMetres;
                int tileLimit=Math.Min(MaximumNavigationTiles,surface.MaximumResidentScenes);
                var plan=new List<NavigationPin>();var positions=new HashSet<Vector3>();var tiles=new HashSet<string>(StringComparer.Ordinal);
                void Add(Vector3 position)
                {
                    Check();
                    if(!positions.Add(position))return;
                    if(plan.Count>=MaximumNavigationPins)throw new InvalidDataException("S4_POPULATION_NAVIGATION_PIN_BUDGET");
                    surface.CollectNavigationTileIds(position,radius,tiles);
                    if(tiles.Count>tileLimit)throw new InvalidDataException("S4_POPULATION_NAVIGATION_TILE_BUDGET");
                    plan.Add(new NavigationPin(position,radius));
                }
                int paths=0;
                foreach(var den in definitions)
                {
                    var previous=Vector(den.Position);Add(previous);
                    foreach(var waypoint in NavigationRoute(den))
                    {
                        if(++paths>MaximumNavigationPaths)throw new InvalidDataException("S4_POPULATION_NAVIGATION_PATH_BUDGET");
                        var next=Vector(waypoint);double count=Math.Max(1,Math.Ceiling(Vector3.Distance(previous,next)/step));
                        if(count>MaximumNavigationPins)throw new InvalidDataException("S4_POPULATION_NAVIGATION_PIN_BUDGET");
                        int samples=(int)count;
                        for(int i=1;i<=samples;i++)Add(Vector3.Lerp(previous,next,i/(float)samples));
                        previous=next;
                    }
                }
                foreach(var pin in plan)
                {
                    Check();var lease=Guid.NewGuid();leases.Add(lease);surface.PinCollision(lease,pin.Position,pin.Radius);
                }
                for(;;)
                {
                    Check();bool ready=true;
                    foreach(var pin in plan)if(!surface.IsNavigationReady(pin.Position,pin.Radius)){ready=false;break;}
                    if(ready)break;
                    await Task.Delay(25,token); // Продолжение возвращается в Unity main context.
                }
                // Authored Transform/keys могли измениться во время await: не сохранять старую разметку молча.
                if(bootstrap.WorldId!=world||bootstrap.Revision!=revision||bootstrap.ManifestSha256!=manifestSha||
                    GeometrySignature(ReadAuthoredDens(profiles),profiles)!=signature)
                    throw new InvalidDataException("S4_POPULATION_NAVIGATION_CONTENT_CHANGED");
                foreach(var den in definitions)
                {
                    foreach(var point in new[]{den.Position}.Concat(den.Migration))
                    {
                        Check();var position=Vector(point);
                        if(!NavMesh.SamplePosition(position,out var nav,.5f,NavMeshAreaMask)||Vector3.Distance(position,nav.position)>.5f)
                            throw new InvalidDataException("S4_POPULATION_AUTHORED_NAVMESH_REQUIRED:"+den.Id);
                    }
                    var path=new NavMeshPath();var previous=Vector(den.Position);
                    foreach(var point in NavigationRoute(den))
                    {
                        Check();var next=Vector(point);
                        if(!NavMesh.CalculatePath(previous,next,NavMeshAreaMask,path)||path.status!=NavMeshPathStatus.PathComplete)
                            throw new InvalidDataException("S4_POPULATION_MIGRATION_NAVMESH_REQUIRED:"+den.Id);
                        previous=next;
                    }
                }
                Check();
                validatedDens=definitions.Select(d=>d.Copy()).ToArray();validatedSignature=signature;
                validatedBootstrap=bootstrap;validatedWorld=world;validatedRevision=revision;validatedManifestSha=manifestSha;
            }
            finally
            {
                if(surface!=null)foreach(var lease in leases)surface.ReleasePin(lease);
                navigationPreparing=false;
            }
        }
        public IReadOnlyList<PopulationDen> ReadDens(IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            var authored=ReadAuthoredDens(profiles);
            if(validatedDens==null)throw new InvalidDataException("S4_POPULATION_NAVIGATION_PREFLIGHT_REQUIRED");
            if(validatedBootstrap==null||!validatedBootstrap.Initialized||validatedBootstrap.Stopping||
                validatedBootstrap.WorldId!=validatedWorld||validatedBootstrap.Revision!=validatedRevision||
                validatedBootstrap.ManifestSha256!=validatedManifestSha||GeometrySignature(authored,profiles)!=validatedSignature)
                throw new InvalidDataException("S4_POPULATION_NAVIGATION_CONTENT_CHANGED");
            // Наружу не выдаются ни внутренний массив, ни изменяемые Migration списки snapshot.
            return Array.AsReadOnly(validatedDens.Select(d=>d.Copy()).ToArray());
        }
        List<PopulationDen> ReadAuthoredDens(IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            if(profiles==null||profiles.Count!=16||profiles.Any(p=>string.IsNullOrEmpty(p.Key)||p.Value==null||p.Value.Key!=p.Key))
                throw new InvalidDataException("S4_POPULATION_ALL16_PROFILES_REQUIRED");
            if(OpaqueLayers.value==0||NavMeshAreaMask==0||Dens==null||Dens.Length==0||Dens.Length>256)
                throw new InvalidDataException("S4_POPULATION_AUTHORED_DENS_REQUIRED");
            var result=new List<PopulationDen>();
            foreach(var d in Dens)
            {
                if(d==null||!Guid.TryParse(d.AuthoredId,out var id)||id==Guid.Empty||d.Origin==null||
                    string.IsNullOrEmpty(d.Profile)||!profiles.ContainsKey(d.Profile)||d.Capacity<1||d.Capacity>100||
                    d.Migration==null||d.Migration.Length>64||d.Migration.Any(t=>t==null))
                    throw new InvalidDataException("S4_POPULATION_DEN_BINDING");
                var points=new[]{d.Origin}.Concat(d.Migration).Select(t=>t.position).ToArray();
                if(points.Any(p=>!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)))
                    throw new InvalidDataException("S4_POPULATION_DEN_POSITION");
                result.Add(new PopulationDen{Id=id,Profile=d.Profile,Position=Point(points[0]),Capacity=d.Capacity,
                    Migration=points.Skip(1).Select(Point).ToList()});
            }
            if(result.Select(d=>d.Id).Distinct().Count()!=result.Count||profiles.Keys.Any(k=>!result.Any(d=>d.Profile==k)))
                throw new InvalidDataException("S4_POPULATION_ALL16_DENS_REQUIRED");
            return result;
        }
        string GeometrySignature(IEnumerable<PopulationDen> dens,IReadOnlyDictionary<string,PopulationProfile> profiles)
        {
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
            {
                writer.Write("S4_POPULATION_NAV_GEOMETRY_1");writer.Write(OpaqueLayers.value);writer.Write(NavMeshAreaMask);
                writer.Write(Signature(dens));writer.Write(profiles.Count);
                foreach(var key in profiles.Keys.OrderBy(k=>k,StringComparer.Ordinal))writer.Write(key);
                // Live health/speed/attacks и другие численные stats профиля не меняют authored geometry.
                writer.Flush();using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(stream.ToArray()));
            }
        }
        // Runtime циклически меняет MigrationIndex; проверить также последнюю точку -> первую.
        static IEnumerable<PopulationPoint> NavigationRoute(PopulationDen den)
        {
            foreach(var point in den.Migration)yield return point;
            if(den.Migration.Count>1)yield return den.Migration[0];
        }
        static Vector3 Vector(PopulationPoint point)=>new Vector3(point.X,point.Y,point.Z);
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
