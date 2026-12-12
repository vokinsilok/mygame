using System;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.Prototype.Integration
{
    public sealed class PrototypeWorldBridge : MonoBehaviour, IPrototypeWorldStreaming, IPrototypeWorldLayout
    {
        public TextAsset catalogAsset;
        private ChunkCatalog catalog;
        private ChunkSceneStreamer streamer;
        private readonly Dictionary<Vector2Int, ChunkTile> tiles = new Dictionary<Vector2Int, ChunkTile>();
        private Vector2 minimum;
        private Vector2 maximum;

        public Vector3 SpawnPosition { get { EnsureInitialized(); return catalog.ToLocal(catalog.spawn); } }
        public bool IsShutdownComplete => streamer == null || streamer.IsShutdownComplete;
        public int LoadedCount => streamer == null ? 0 : streamer.LoadedCount;
        public int PendingCount => streamer == null ? 0 : streamer.PendingCount;
        public int FailedCount => streamer == null ? 0 : streamer.FailedCount;

        private void Awake() => EnsureInitialized();

        private void EnsureInitialized()
        {
            if (catalog != null) return;
            if (catalogAsset == null) throw new InvalidOperationException("PROTO_WORLD_CATALOG_MISSING");
            ChunkCatalog parsed = JsonUtility.FromJson<ChunkCatalog>(catalogAsset.text);
            if (parsed == null || parsed.tiles == null || parsed.tiles.Length == 0 || parsed.chunkSize <= 0 || parsed.heightResolution < 2)
                throw new InvalidOperationException("PROTO_WORLD_CATALOG_INVALID");
            catalog = parsed;
            minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            float spacing = catalog.chunkSize / (catalog.heightResolution - 1);
            foreach (ChunkTile tile in catalog.tiles)
            {
                int columns = tile.heightColumns == 0 ? catalog.heightResolution : tile.heightColumns;
                int rows = tile.heightRows == 0 ? catalog.heightResolution : tile.heightRows;
                var coordinate = new Vector2Int(Mathf.FloorToInt(tile.sourceX / catalog.chunkSize), Mathf.FloorToInt(tile.sourceZ / catalog.chunkSize));
                tiles.Add(coordinate, tile);
                minimum = Vector2.Min(minimum, new Vector2(tile.sourceX, tile.sourceZ));
                maximum = Vector2.Max(maximum, new Vector2(tile.sourceX + (columns - 1) * spacing, tile.sourceZ + (rows - 1) * spacing));
            }
            var anchor = new GameObject("Начальная точка streaming — служебная");
            anchor.transform.SetParent(transform, false);
            anchor.transform.position = catalog.ToLocal(catalog.spawn);
            streamer = gameObject.AddComponent<ChunkSceneStreamer>();
            streamer.Configure(catalogAsset, anchor.transform);
            streamer.showDiagnostics = false;
            streamer.SetTargets(Array.Empty<Transform>());
        }

        public void SetTargets(IReadOnlyList<Transform> targets)
        {
            EnsureInitialized();
            streamer.SetTargets(targets);
        }

        public bool IsCollisionReady(Vector3 position, float radius)
        {
            EnsureInitialized();
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
                !float.IsFinite(radius) || radius < 0 || radius > 5) return false;
            float x = position.x + catalog.originX, z = position.z + catalog.originZ;
            // Неполные внешние tiles заканчиваются последним узлом источника, а не номинальными 500 м.
            if (x - radius < minimum.x || z - radius < minimum.y || x + radius > maximum.x || z + radius > maximum.y)
                return false;
            int minX = Mathf.FloorToInt((x - radius) / catalog.chunkSize), maxX = Mathf.FloorToInt((x + radius) / catalog.chunkSize);
            int minZ = Mathf.FloorToInt((z - radius) / catalog.chunkSize), maxZ = Mathf.FloorToInt((z + radius) / catalog.chunkSize);
            for (int row = minZ; row <= maxZ; row++) for (int column = minX; column <= maxX; column++)
            {
                if (!tiles.TryGetValue(new Vector2Int(column, row), out ChunkTile tile)) return false;
                Scene scene = SceneManager.GetSceneByName(tile.SceneName);
                if (!scene.IsValid() || !scene.isLoaded) return false;
            }
            return streamer.FailedCount == 0;
        }

        public bool TryGetDangerZone(out Vector3 center, out Vector2 radii)
        {
            EnsureInitialized();
            foreach (ChunkZone zone in catalog.zones)
                if (zone.id == "H2")
                {
                    center = catalog.ToLocal(zone.center);
                    radii = new Vector2(zone.radiusX, zone.radiusZ);
                    return radii.x > 0 && radii.y > 0;
                }
            center = Vector3.zero;
            radii = Vector2.zero;
            return false;
        }

        public void BeginShutdown() { if (streamer != null) streamer.BeginShutdown(); }
    }
}
