using System;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1
{
    [Serializable]
    public sealed class S4SurfaceTile
    {
        public string Id, ContentRevision, CollisionScene, VisualScene;
        public int X, Z;
        public float MinimumY = -256, MaximumY = 2048;
    }

    [Serializable]
    public sealed class S4SurfaceManifest
    {
        public string WorldId;
        public Vector2 Origin = new Vector2(-10240, -10240);
        public float TileMeters = 640;
        public int Columns = 32, Rows = 32;
        public S4SurfaceTile[] Tiles = Array.Empty<S4SurfaceTile>();
    }

    // Статические collision/visual сцены одной поверхности; бункеры сохраняют отдельную загрузку и допуск.
    // Ни одного SQL/HTTP вызова, генерации карты, NetworkObject или переноса authority между процессами.
    public sealed class S4SurfaceStreaming : MonoBehaviour, IPrototypeWorldStreaming
    {
        public float PreloadMeters = 220, RetainMeters = 400, UnloadGraceSeconds = 20;
        public int MaximumResidentScenes = 256, MaximumConcurrentOperations = 2;
        public string Failure { get; private set; }
        public string FailureScenePath { get; private set; }
        public bool IsShutdownComplete => stopping && operations == 0 && ResidentScenes == 0;
        public int ResidentScenes { get; private set; }
        public float NavigationTileMeters=>initialized&&!stopping?manifest.TileMeters:0;

        sealed class Part
        {
            public string Path;
            public Scene Scene;
            public AsyncOperation Operation;
            public S4SurfaceTileContent Content;
            public bool Owned, Ready, Failed, Unloading;
        }
        sealed class Tile
        {
            public S4SurfaceTile Definition;
            public Part Collision, Visual;
            public Bounds Bounds;
            public bool Wanted, Retained;
            public double LastRetained;
            public float Distance;
        }
        readonly struct Pin
        {
            public readonly Vector3 Position;
            public readonly float Radius;
            public Pin(Vector3 position, float radius) { Position = position; Radius = radius; }
        }

        readonly List<Transform> targets = new List<Transform>();
        readonly Dictionary<Guid, Pin> pins = new Dictionary<Guid, Pin>();
        readonly List<Tile> tiles = new List<Tile>();
        readonly List<Tile> ordered = new List<Tile>();
        readonly Dictionary<long, Tile> grid = new Dictionary<long, Tile>();
        S4SurfaceManifest manifest;
        Guid worldScope;
        string geometryGeneration;
        bool dedicated, initialized, stopping;
        bool visualsEnabled=true;
        readonly Dictionary<Renderer,bool> hiddenSurfaceRenderers=new Dictionary<Renderer,bool>();
        readonly Dictionary<Terrain,Vector2Int> hiddenSurfaceTerrains=new Dictionary<Terrain,Vector2Int>();
        public void SetVisualsEnabled(bool value)
        {
            visualsEnabled=value;
            foreach(var tile in tiles){ApplyVisualVisibility(tile.Collision);ApplyVisualVisibility(tile.Visual);}
            foreach(var renderer in new List<Renderer>(hiddenSurfaceRenderers.Keys))if(renderer==null)hiddenSurfaceRenderers.Remove(renderer);
            foreach(var terrain in new List<Terrain>(hiddenSurfaceTerrains.Keys))if(terrain==null)hiddenSurfaceTerrains.Remove(terrain);
        }
        void ApplyVisualVisibility(Part part)
        {
            if(dedicated||!part.Scene.IsValid()||!part.Scene.isLoaded)return;
            foreach(var root in part.Scene.GetRootGameObjects())foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if(!visualsEnabled){if(!hiddenSurfaceRenderers.ContainsKey(renderer))hiddenSurfaceRenderers.Add(renderer,renderer.forceRenderingOff);renderer.forceRenderingOff=true;}
                else if(hiddenSurfaceRenderers.TryGetValue(renderer,out bool original)){renderer.forceRenderingOff=original;hiddenSurfaceRenderers.Remove(renderer);}
            }
            foreach(var root in part.Scene.GetRootGameObjects())foreach(var terrain in root.GetComponentsInChildren<Terrain>(true))
            {
                if(!visualsEnabled){if(!hiddenSurfaceTerrains.ContainsKey(terrain))hiddenSurfaceTerrains.Add(terrain,new Vector2Int(terrain.drawHeightmap?1:0,terrain.drawTreesAndFoliage?1:0));terrain.drawHeightmap=false;terrain.drawTreesAndFoliage=false;}
                else if(hiddenSurfaceTerrains.TryGetValue(terrain,out var original)){terrain.drawHeightmap=original.x!=0;terrain.drawTreesAndFoliage=original.y!=0;hiddenSurfaceTerrains.Remove(terrain);}
            }
        }
        int operations;
        double nextSchedule;

        public void Initialize(S4SurfaceManifest source, Guid world, bool isDedicated)
        {
            if (initialized || stopping || source == null || world == Guid.Empty ||
                !Guid.TryParse(source.WorldId, out var declared) || declared != world ||
                !Finite(source.Origin.x) || !Finite(source.Origin.y) || !Finite(source.TileMeters) ||
                source.TileMeters < 32 || source.TileMeters > 4096 || source.Columns < 1 || source.Rows < 1 ||
                source.Columns > 1024 || source.Rows > 1024 || source.Tiles == null || source.Tiles.Length > 16384 ||
                Mathf.Abs(source.Origin.x) > 10000000 || Mathf.Abs(source.Origin.y) > 10000000)
                throw new InvalidOperationException("S4_SURFACE_MANIFEST");
            ValidateSettings();
            var prepared = new List<Tile>(); var keys = new HashSet<long>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in source.Tiles)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.ContentRevision) ||
                    entry.Id.Length > 128 || entry.ContentRevision.Length > 128 || !ids.Add(entry.Id) ||
                    entry.X < 0 || entry.X >= source.Columns || entry.Z < 0 || entry.Z >= source.Rows ||
                    !Finite(entry.MinimumY) || !Finite(entry.MaximumY) || entry.MaximumY <= entry.MinimumY ||
                    entry.MinimumY < -32768 || entry.MaximumY > 32768 ||
                    !ScenePath(entry.CollisionScene) || !paths.Add(entry.CollisionScene) ||
                    !string.IsNullOrEmpty(entry.VisualScene) && (!ScenePath(entry.VisualScene) || !paths.Add(entry.VisualScene)) ||
                    !keys.Add(Key(entry.X, entry.Z))) throw new InvalidOperationException("S4_SURFACE_TILE");
                var definition = new S4SurfaceTile { Id = entry.Id, ContentRevision = entry.ContentRevision,
                    CollisionScene = entry.CollisionScene, VisualScene = entry.VisualScene, X = entry.X, Z = entry.Z,
                    MinimumY = entry.MinimumY, MaximumY = entry.MaximumY };
                var tile = new Tile { Definition = definition, Collision = new Part { Path = entry.CollisionScene },
                    Visual = new Part { Path = entry.VisualScene }, Bounds = new Bounds(
                        new Vector3(source.Origin.x + (entry.X + .5f) * source.TileMeters,
                            (entry.MinimumY + entry.MaximumY) * .5f, source.Origin.y + (entry.Z + .5f) * source.TileMeters),
                        new Vector3(source.TileMeters, entry.MaximumY - entry.MinimumY, source.TileMeters)) };
                prepared.Add(tile);
            }
            // Полная валидация предшествует мутации; дальнейшие правки исходного manifest не меняют снимок.
            manifest = new S4SurfaceManifest { WorldId = source.WorldId, Origin = source.Origin,
                TileMeters = source.TileMeters, Columns = source.Columns, Rows = source.Rows };
            dedicated = isDedicated;
            worldScope = world; geometryGeneration = Guid.NewGuid().ToString("N");
            foreach (var tile in prepared) { tiles.Add(tile); grid.Add(Key(tile.Definition.X, tile.Definition.Z), tile); }
            initialized = true;
        }

        public void SetTargets(IReadOnlyList<Transform> values)
        {
            targets.Clear();
            if (values == null || stopping) return;
            for (int i = 0; i < values.Count; i++) if (values[i] != null) targets.Add(values[i]);
        }

        // Эфемерная lease для места прибытия/длинного sweep. Она не перемещает тело и не даёт collision-ready до загрузки.
        public void PinCollision(Guid lease, Vector3 position, float radius)
        {
            if (lease == Guid.Empty || stopping || !Finite(position) || !Finite(radius) || radius < 0 || radius > 4096)
                throw new ArgumentException("S4_SURFACE_PIN");
            pins[lease] = new Pin(position, radius);
        }
        public void ReleasePin(Guid lease) => pins.Remove(lease);

        public bool IsCollisionReady(Vector3 position, float radius)
        {
            if (!initialized || stopping || !Finite(position) || !Finite(radius) || radius < 0 || radius > 4096) return false;
            int x0 = Cell(position.x - radius, manifest.Origin.x), x1 = Cell(position.x + radius, manifest.Origin.x);
            int z0 = Cell(position.z - radius, manifest.Origin.y), z1 = Cell(position.z + radius, manifest.Origin.y);
            if (x0 < 0 || z0 < 0 || x1 >= manifest.Columns || z1 >= manifest.Rows) return false;
            // Проверяем все плитки пересекаемого footprint, включая стык. Дыра manifest никогда не считается землёй.
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                if (!grid.TryGetValue(Key(x, z), out var tile) || !tile.Collision.Ready ||
                    tile.Collision.Unloading || tile.Collision.Content==null || !tile.Collision.Content.NavigationReady ||
                    !tile.Collision.Scene.IsValid() || !tile.Collision.Scene.isLoaded ||
                    position.y - radius < tile.Definition.MinimumY || position.y + radius > tile.Definition.MaximumY) return false;
            return true;
        }

        // Горизонтальный corridor footprint: большой preload radius не означает сферу под землёй.
        public bool IsNavigationReady(Vector3 position,float radius)
        {
            if(!initialized||stopping||!Finite(position)||!Finite(radius)||radius<0||radius>4096)return false;
            int x0=Cell(position.x-radius,manifest.Origin.x),x1=Cell(position.x+radius,manifest.Origin.x);
            int z0=Cell(position.z-radius,manifest.Origin.y),z1=Cell(position.z+radius,manifest.Origin.y);
            if(x0<0||z0<0||x1>=manifest.Columns||z1>=manifest.Rows)return false;
            for(int x=x0;x<=x1;x++)for(int z=z0;z<=z1;z++)
                if(!grid.TryGetValue(Key(x,z),out var tile)||!tile.Collision.Ready||tile.Collision.Unloading||
                    tile.Collision.Content==null||!tile.Collision.Content.NavigationReady||
                    !tile.Collision.Scene.IsValid()||!tile.Collision.Scene.isLoaded||
                    position.y<tile.Definition.MinimumY||position.y>tile.Definition.MaximumY)return false;
            return true;
        }
        // Считает также соседей, которые штатный Schedule загрузит из-за PreloadMeters.
        // Отверстие/out-of-world внутри обязательного footprint не маскируется clamp-ом preload.
        public void CollectNavigationTileIds(Vector3 position,float radius,ISet<string> destination)
        {
            if(!initialized||stopping||destination==null||!Finite(position)||!Finite(radius)||radius<0||radius>4096)
                throw new InvalidOperationException("S4_NAVIGATION_FOOTPRINT");
            ValidateSettings();
            int x0=Cell(position.x-radius,manifest.Origin.x),x1=Cell(position.x+radius,manifest.Origin.x);
            int z0=Cell(position.z-radius,manifest.Origin.y),z1=Cell(position.z+radius,manifest.Origin.y);
            if(x0<0||z0<0||x1>=manifest.Columns||z1>=manifest.Rows)
                throw new InvalidOperationException("S4_NAVIGATION_CORRIDOR_OUTSIDE_WORLD");
            for(int x=x0;x<=x1;x++)for(int z=z0;z<=z1;z++)
                if(!grid.ContainsKey(Key(x,z)))throw new InvalidOperationException("S4_NAVIGATION_CORRIDOR_TILE_MISSING");
            float preload=radius+PreloadMeters;
            x0=Mathf.Max(0,Cell(position.x-preload,manifest.Origin.x));x1=Mathf.Min(manifest.Columns-1,Cell(position.x+preload,manifest.Origin.x));
            z0=Mathf.Max(0,Cell(position.z-preload,manifest.Origin.y));z1=Mathf.Min(manifest.Rows-1,Cell(position.z+preload,manifest.Origin.y));
            for(int x=x0;x<=x1;x++)for(int z=z0;z<=z1;z++)
                if(grid.TryGetValue(Key(x,z),out var tile)&&tile.Bounds.SqrDistance(position)<=preload*preload)
                    destination.Add(tile.Definition.Id);
        }

        public void BeginShutdown()
        {
            stopping = true; targets.Clear(); pins.Clear(); nextSchedule = 0;
            // Root сначала прекращает симуляцию всех пользователей плиток, затем ждёт IsShutdownComplete.
        }

        void Update()
        {
            if (!initialized) return;
            PollOperations();
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextSchedule) return;
            nextSchedule = now + .2;
            try { ValidateSettings(); Schedule(now); }
            catch (Exception) { Failure = "S4_SURFACE_SCHEDULE_FAILED"; }
        }

        void Schedule(double now)
        {
            ordered.Clear();
            foreach (var tile in tiles)
            {
                tile.Distance = float.PositiveInfinity; tile.Wanted = tile.Retained = false;
                if (!stopping)
                {
                    foreach (var target in targets) if (target != null && Finite(target.position)) Observe(tile, target.position, 0);
                    foreach (var pin in pins.Values) Observe(tile, pin.Position, pin.Radius);
                }
                if (tile.Retained) tile.LastRetained = now;
                if (stopping || !tile.Retained && now - tile.LastRetained >= UnloadGraceSeconds)
                { Unload(tile.Visual); Unload(tile.Collision); }
                if (tile.Wanted) ordered.Add(tile);
            }
            ordered.Sort((a, b) => { int d = a.Distance.CompareTo(b.Distance); return d != 0 ? d : string.CompareOrdinal(a.Definition.Id, b.Definition.Id); });
            foreach (var tile in ordered) Load(tile.Collision);
            // Отдельный проход: visual никогда не занимает свободный слот прежде ожидающей collision.
            if (!dedicated) foreach (var tile in ordered)
                if (tile.Collision.Ready && !string.IsNullOrEmpty(tile.Visual.Path)) Load(tile.Visual);
        }

        void Observe(Tile tile, Vector3 position, float radius)
        {
            float distance = Mathf.Max(0, Mathf.Sqrt(tile.Bounds.SqrDistance(position)) - radius);
            tile.Distance = Mathf.Min(tile.Distance, distance);
            tile.Wanted |= distance <= PreloadMeters; tile.Retained |= distance <= RetainMeters;
        }

        void Load(Part part)
        {
            if (part.Failed || part.Owned || part.Operation != null || string.IsNullOrEmpty(part.Path) ||
                operations >= MaximumConcurrentOperations || ResidentScenes >= MaximumResidentScenes) return;
            // Не присваиваем чужую уже загруженную сцену: её жизненным циклом управляет другой владелец.
            if (SceneManager.GetSceneByPath(part.Path).IsValid()) { Fail(part, "S4_SURFACE_SCENE_ALREADY_OWNED"); return; }
            try
            {
                part.Operation = SceneManager.LoadSceneAsync(part.Path, LoadSceneMode.Additive);
                if (part.Operation == null) { Fail(part, "S4_SURFACE_LOAD_NOT_STARTED"); return; }
                part.Owned = true; operations++; ResidentScenes++;
            }
            catch (Exception) { Fail(part, "S4_SURFACE_LOAD_FAILED"); }
        }

        void Unload(Part part)
        {
            if (!part.Owned || part.Unloading || part.Operation != null || operations >= MaximumConcurrentOperations) return;
            part.Ready = false;
            try
            {
                if (!part.Scene.IsValid() || !part.Scene.isLoaded) { part.Owned = false; ResidentScenes--; return; }
                part.Operation = SceneManager.UnloadSceneAsync(part.Scene);
                if (part.Operation == null) { Fail(part, "S4_SURFACE_UNLOAD_NOT_STARTED"); return; }
                part.Unloading = true; operations++;
            }
            catch (Exception) { Fail(part, "S4_SURFACE_UNLOAD_FAILED"); }
        }

        void PollOperations()
        {
            foreach (var tile in tiles)
            { Poll(tile, tile.Collision, S4SurfaceTileRole.Collision); Poll(tile, tile.Visual, S4SurfaceTileRole.Visual); }
        }
        void Poll(Tile tile, Part part, S4SurfaceTileRole role)
        {
            if (part.Operation == null || !part.Operation.isDone) return;
            part.Operation = null; operations--;
            if (part.Unloading)
            { part.Unloading = part.Owned = part.Ready = false; part.Scene = default; part.Content=null; ResidentScenes--; return; }
            part.Scene = SceneManager.GetSceneByPath(part.Path);
            if (!part.Scene.IsValid() || !part.Scene.isLoaded) { Fail(part, "S4_SURFACE_SCENE_MISSING"); return; }
            var roots = part.Scene.GetRootGameObjects(); int markers = 0, colliders = 0;S4SurfaceTileContent content=null;
            foreach (var root in roots)
            {
                if (!S4WorldPropContent.StaticTileIsValid(root)) { Fail(part, "S4_WORLD_PROP_STATIC_COLLISION_DUPLICATE"); return; }
                if (root.GetComponentsInChildren<NetworkObject>(true).Length != 0) { Fail(part, "S4_SURFACE_STATIC_CONTENT_REQUIRED"); return; }
                if (role == S4SurfaceTileRole.Collision)
                    foreach (var structure in root.GetComponentsInChildren<S4ShelterStructure>(true))
                        structure.BindScope(worldScope, S4InterestIndex.Surface, geometryGeneration);
                foreach (var marker in root.GetComponentsInChildren<S4SurfaceTileContent>(true))
                {
                    markers++;content=marker;
                    if (!marker.isActiveAndEnabled || marker.TileId != tile.Definition.Id ||
                        marker.ContentRevision != tile.Definition.ContentRevision || marker.Role != role)
                    { Fail(part, "S4_SURFACE_CONTENT_MISMATCH"); return; }
                }
                foreach (var collider in root.GetComponentsInChildren<Collider>(false))
                    if (collider.enabled && !collider.isTrigger && tile.Bounds.Intersects(collider.bounds)) colliders++;
            }
            if (markers != 1 || role == S4SurfaceTileRole.Collision && colliders == 0)
            { Fail(part, "S4_SURFACE_COLLISION_NOT_PREPARED"); return; }
            if(role==S4SurfaceTileRole.Collision&&!content.BindNavigation())
            {Fail(part,"S4_SURFACE_NAVIGATION_NOT_PREPARED");return;}
            part.Content=content;part.Ready = true;ApplyVisualVisibility(part);
        }

        void Fail(Part part, string code)
        {
            part.Failed = true; part.Ready = false;
            if(!string.IsNullOrEmpty(Failure))return;
            Failure = code; FailureScenePath = part.Path;
            Debug.LogError(code+" scene="+part.Path);
        }
        int Cell(float value, float origin) => Mathf.FloorToInt((value - origin) / manifest.TileMeters);
        static long Key(int x, int z) => ((long)x << 32) | (uint)z;
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        static bool ScenePath(string value) => !string.IsNullOrWhiteSpace(value) && value.StartsWith("Assets/", StringComparison.Ordinal) &&
            value.EndsWith(".unity", StringComparison.Ordinal) && !value.Contains("..") && !value.Contains("\\");
        void ValidateSettings()
        {
            if (!Finite(PreloadMeters) || !Finite(RetainMeters) || PreloadMeters < 0 || RetainMeters < PreloadMeters || RetainMeters > 10240 ||
                !Finite(UnloadGraceSeconds) || UnloadGraceSeconds < 0 || UnloadGraceSeconds > 86400 || MaximumResidentScenes < 1 ||
                MaximumConcurrentOperations < 1 || MaximumConcurrentOperations > 8)
                throw new InvalidOperationException("S4_SURFACE_SETTINGS");
        }
    }
}
