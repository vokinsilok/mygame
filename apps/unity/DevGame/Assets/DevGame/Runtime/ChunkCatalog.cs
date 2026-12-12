using System;
using UnityEngine;

namespace DevGame.Prototype
{
    [Serializable]
    public sealed class ChunkCatalog
    {
        public float originX = 13000;
        public float originZ = 2500;
        public float chunkSize = 500;
        public int heightResolution = 51;
        public ChunkTile[] tiles = Array.Empty<ChunkTile>();
        public ChunkRoute[] routes = Array.Empty<ChunkRoute>();
        public ChunkZone[] zones = Array.Empty<ChunkZone>();
        public Vector3[] boundary = Array.Empty<Vector3>();
        public Vector3 spawn;

        public Vector3 ToLocal(Vector3 source) => source - new Vector3(originX, 0, originZ);
        public Vector2Int SourceChunk(Vector3 local) => new Vector2Int(
            Mathf.FloorToInt((local.x + originX) / chunkSize),
            Mathf.FloorToInt((local.z + originZ) / chunkSize));
    }

    [Serializable]
    public sealed class ChunkTile
    {
        public string id;
        public int sourceX;
        public int sourceZ;
        public string heightsFile;
        // Нулевые размеры сохраняют совместимость со старыми каталогами равных tiles.
        public int heightColumns;
        public int heightRows;
        public string SceneName => "Chunk_" + id;
    }

    [Serializable]
    public sealed class ChunkRoute
    {
        public string id;
        public float width;
        public Vector3[] points = Array.Empty<Vector3>();
    }

    [Serializable]
    public sealed class ChunkZone
    {
        public string id;
        public string kind;
        public Vector3 center;
        public float radiusX;
        public float radiusZ;
    }
}
