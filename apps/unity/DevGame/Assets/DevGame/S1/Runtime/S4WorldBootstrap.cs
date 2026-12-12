using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.Prototype.Core;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1
{
    // Узкий S1 read-contract JSON. S4.WorldContent уже зависит от S1; обратной assembly reference нет.
    [Serializable] public sealed class S4BootstrapManifest
    {
        public string Schema, Revision, GeometryState;
        public S4SurfaceManifest Surface;
        public S4BootstrapAnchor[] Anchors;
        public string[] BuildScenes;
    }
    [Serializable] public sealed class S4BootstrapAnchor
    {
        public string Id, Kind, CollisionScene;
        public Vector3 Position;
        public bool GeometricallyMeasured;
    }

    // Явно привязывается к НОВОМУ derivative bootstrap. Не производит/не импортирует/не seed-ит мир.
    [DisallowMultipleComponent]
    public sealed class S4WorldBootstrap : MonoBehaviour
    {
        public TextAsset OriginalManifest;
        public string ExpectedRevision, ExpectedManifestSha256, InitialArrivalAnchorId;
        public S4SurfaceStreaming Surface { get; private set; }
        public S4PhysicsSpaces PhysicsSpaces { get; private set; }
        public Guid WorldId { get; private set; }
        public string Revision { get; private set; }
        public string ManifestSha256 { get; private set; }
        public bool Initialized { get; private set; }
        public bool Stopping { get; private set; }
        public bool IsShutdownComplete => Stopping && (Surface == null || Surface.IsShutdownComplete) && (PhysicsSpaces == null || PhysicsSpaces.IsShutdownComplete);
        public string GeometryGeneration { get; private set; }
        S4BootstrapManifest manifest;
        Scene authoredScene;

        internal void CaptureAuthoredScene()
        {
            var source=gameObject.scene;
            if(Initialized||Stopping||authoredScene.IsValid()||!source.IsValid()||!source.isLoaded||string.IsNullOrEmpty(source.path))
                throw new InvalidOperationException("S4_AUTHORED_SCENE_CAPTURE_INVALID");
            authoredScene=source;
        }

        public void Initialize(Guid world, bool dedicated)
        {
            if (Initialized)
            {
                if (Stopping || WorldId != world) throw new InvalidOperationException("S4_BOOTSTRAP_SCOPE_CHANGED");
                return;
            }
            if (Stopping || world == Guid.Empty || OriginalManifest == null ||
                string.IsNullOrWhiteSpace(ExpectedRevision) || ExpectedRevision.Length > 128 || !HashText(ExpectedManifestSha256))
                throw new InvalidOperationException("S4_AUTHORED_MANIFEST_REQUIRED");
            byte[] bytes = OriginalManifest.bytes;
            if (bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024) throw new InvalidOperationException("S4_MANIFEST_SIZE");
            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(digest, ExpectedManifestSha256, StringComparison.Ordinal)) throw new InvalidOperationException("S4_MANIFEST_HASH_MISMATCH");
            var parsed = JsonUtility.FromJson<S4BootstrapManifest>(Encoding.UTF8.GetString(bytes));
            if (parsed == null || parsed.Schema != "devgame-original-world-v1" || parsed.Revision != ExpectedRevision ||
                parsed.GeometryState != "generated-pending-T4" || parsed.Surface == null ||
                !Guid.TryParse(parsed.Surface.WorldId, out var declared) || declared != world ||
                parsed.Surface.Tiles == null || parsed.Surface.Tiles.Length != checked(parsed.Surface.Columns * parsed.Surface.Rows) ||
                parsed.Surface.Tiles.Length == 0 || parsed.BuildScenes == null || parsed.BuildScenes.Length > 33000 ||
                parsed.Surface.Tiles.Any(t => t == null || t.ContentRevision != parsed.Revision || string.IsNullOrEmpty(t.VisualScene)))
                throw new InvalidOperationException("S4_AUTHORED_MANIFEST_INVALID");
            var installed = new HashSet<string>(parsed.BuildScenes, StringComparer.Ordinal);
            if (!authoredScene.IsValid() || !authoredScene.isLoaded || !installed.Contains(authoredScene.path)) throw new InvalidOperationException("S4_DERIVATIVE_BOOTSTRAP_NOT_DECLARED");
            foreach (var tile in parsed.Surface.Tiles)
                if (!installed.Contains(tile.CollisionScene) || !installed.Contains(tile.VisualScene) ||
                    !Application.CanStreamedLevelBeLoaded(tile.CollisionScene) || !Application.CanStreamedLevelBeLoaded(tile.VisualScene))
                    throw new InvalidOperationException("S4_AUTHORED_SCENES_NOT_INSTALLED");
            // Старый generic Python bootstrap/global inventory не участвует в S4. Любое его присутствие — blocker.
            // The persistent root is not included in SceneManager.sceneCount after NGO moves it.
            foreach (var root in Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .SelectMany(scene=>scene.GetRootGameObjects()).Concat(new[]{transform.root.gameObject}).Distinct())
                {
                    if (root.GetComponentsInChildren<PrototypeWorldState>(true).Length != 0 ||
                        root.GetComponentsInChildren<MonoBehaviour>(true).Any(b => b != null && b.GetType().FullName == "DevGame.Prototype.Composition.PrototypeBootstrap"))
                        throw new InvalidOperationException("S4_LEGACY_GLOBAL_GROUND_PROJECTION_FORBIDDEN");
                    // В bootstrap остаются services/ссылки; единственный static collision owner — tile loader.
                    foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                        if (collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy)
                            throw new InvalidOperationException("S4_LEGACY_BOOTSTRAP_COLLISION_PRESENT");
                }
            Surface = GetComponent<S4SurfaceStreaming>() ?? gameObject.AddComponent<S4SurfaceStreaming>();
            PhysicsSpaces = GetComponent<S4PhysicsSpaces>() ?? gameObject.AddComponent<S4PhysicsSpaces>();
            GeometryGeneration = Guid.NewGuid().ToString("N");
            PhysicsSpaces.Initialize(world, GeometryGeneration, gameObject.scene, dedicated);
            Surface.Initialize(parsed.Surface, world, dedicated); // ДО restore motors/physics users.
            manifest = parsed; WorldId = world; Revision = parsed.Revision; ManifestSha256 = digest;
            Initialized = true;
            // Controller сохраняется вместе с AsyncOperation, в том числе при смене bootstrap scene.
            DontDestroyOnLoad(transform.root.gameObject);
        }
        public void BindRemoteGeometryGeneration(string generation)
        {
            if(!Initialized||Stopping)throw new InvalidOperationException("S4_CLIENT_GEOMETRY_NOT_INITIALIZED");
            PhysicsSpaces.BindRemoteGeneration(generation);GeometryGeneration=generation;
        }
        public Vector3 InitialArrival()
        {
            if (!Initialized || string.IsNullOrWhiteSpace(InitialArrivalAnchorId) || manifest.Anchors == null)
                throw new InvalidOperationException("S4_AUTHORED_ARRIVAL_REQUIRED");
            var found = manifest.Anchors.Where(a => a != null && a.Id == InitialArrivalAnchorId).ToArray();
            if (found.Length != 1 || !found[0].GeometricallyMeasured || found[0].Kind != "player-arrival-candidate" ||
                !manifest.Surface.Tiles.Any(t => t.CollisionScene == found[0].CollisionScene))
                throw new InvalidOperationException("S4_AUTHORED_ARRIVAL_INVALID");
            return found[0].Position;
        }
        public Vector3 PreparedSpawnArrival(string placeId)
        {
            if (!Initialized || Stopping || manifest.Anchors == null ||
                (placeId != "zastava" && placeId != "depot" && placeId != "station"))
                throw new InvalidOperationException("S4_PREPARED_SPAWN_REQUIRED");
            var found = manifest.Anchors.Where(a => a != null && a.Id == placeId + "/spawn" && a.Kind == "player-arrival-candidate").ToArray();
            if (found.Length != 1 || !found[0].GeometricallyMeasured ||
                !manifest.Surface.Tiles.Any(t => t.CollisionScene == found[0].CollisionScene))
                throw new InvalidOperationException("S4_PREPARED_SPAWN_INVALID");
            return found[0].Position;
        }
        public bool CollisionReady(string space, Vector3 point, float radius)
        {
            if (!Initialized || Stopping) return false;
            if (space == S4InterestIndex.Surface) return Surface.IsCollisionReady(point, radius);
            if (!TryRoom(space, out var room) || !PhysicsSpaces.RoomReady(room)) return false;
            return GetComponent<S3WorldPresentation>()?.IsRoomCollisionReady(room, point, radius) ?? false;
        }
        public bool RoomGeometryReady(string space)
        {
            return Initialized&&!Stopping&&TryRoom(space,out var room)&&PhysicsSpaces.RoomReady(room)&&
                (GetComponent<S3WorldPresentation>()?.IsRoomGeometryReady(room)??false);
        }
        public void Pin(Guid id, string space, Vector3 point, float radius)
        {
            if (!Initialized || Stopping) throw new InvalidOperationException("S4_BOOTSTRAP_NOT_RUNNING");
            if (space == S4InterestIndex.Surface) Surface.PinCollision(id, point, radius);
            else if (!TryRoom(space, out _)) throw new InvalidOperationException("S4_PHYSICS_SPACE");
        }
        public void Release(Guid id) { if (Surface != null) Surface.ReleasePin(id); }
        public IPrototypeWorldStreaming ForSpace(Func<string> authoritativeSpace) => new ScopedStreaming(this, authoritativeSpace);
        public void BeginShutdown()
        {
            if (Stopping) return; Stopping = true;
            if (Surface != null) Surface.BeginShutdown();
            PhysicsSpaces?.BeginShutdown();
        }
        void OnDestroy()
        {
            if (Surface != null && Initialized && !IsShutdownComplete)
                Debug.LogError("S4_CONTROLLER_DESTROYED_BEFORE_ASYNC_UNLOAD_COMPLETE");
        }
        public static string Space(Guid room) => room == Guid.Empty ? S4InterestIndex.Surface : "bunker:" + room.ToString("N");
        public static bool TryRoom(string space, out Guid room)
        { room = Guid.Empty; return space != null && space.StartsWith("bunker:", StringComparison.Ordinal) && Guid.TryParseExact(space.Substring(7), "N", out room) && room != Guid.Empty; }
        static bool HashText(string value) => value != null && value.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        sealed class ScopedStreaming : IPrototypeWorldStreaming
        {
            readonly S4WorldBootstrap owner; readonly Func<string> scope;
            public ScopedStreaming(S4WorldBootstrap owner, Func<string> scope) { this.owner = owner; this.scope = scope ?? throw new ArgumentNullException(nameof(scope)); }
            public bool IsCollisionReady(Vector3 point, float radius) => owner != null && owner.CollisionReady(scope(), point, radius);
            // Пользователь не может перезаписать общий список targets или остановить чужие physics users.
            public void SetTargets(IReadOnlyList<Transform> values) { }
            public void BeginShutdown() { }
            public bool IsShutdownComplete => owner == null || owner.IsShutdownComplete;
        }
    }
}
