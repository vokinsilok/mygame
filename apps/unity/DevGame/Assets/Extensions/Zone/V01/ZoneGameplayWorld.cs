using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using DevGame.Prototype;
using DevGame.Prototype.Core;
using DevGame.Prototype.Integration;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.Zone.V01
{
    /// <summary>Конкретный provider первого сервера, вне neutral assembly; география поступает из принятого каталога.</summary>
    public sealed class ZoneGameplayWorld:MonoBehaviour,IPrototypeWorldStreaming,IPrototypeWorldLayout
    {
        public PrototypeWorldBridge bridge;
        public TextAsset catalog;
        public string mapId,mapRevision,mapSha256;
        private ChunkCatalog data;
        private readonly Dictionary<Vector2Int,ChunkTile> tiles=new Dictionary<Vector2Int,ChunkTile>();
        private readonly Dictionary<string,Collider[]> colliders=new Dictionary<string,Collider[]>();
        public Vector3 SpawnPosition=>bridge.SpawnPosition;
        public bool IsShutdownComplete=>bridge!=null&&bridge.IsShutdownComplete;
        public int LoadedCount=>bridge.LoadedCount;
        public int FailedCount=>bridge.FailedCount;
        private void Awake()
        {
            if(bridge==null||catalog==null||bridge.catalogAsset!=catalog||string.IsNullOrWhiteSpace(mapId)||string.IsNullOrWhiteSpace(mapRevision))throw new InvalidOperationException("ZONE_MAP_CONFIG_REQUIRED");
            using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(catalog.bytes)).Replace("-","").ToLowerInvariant()!=mapSha256)throw new InvalidOperationException("ZONE_MAP_DIGEST_MISMATCH");
            data=JsonUtility.FromJson<ChunkCatalog>(catalog.text);
            foreach(var tile in data.tiles)tiles.Add(new Vector2Int(tile.sourceX/(int)data.chunkSize,tile.sourceZ/(int)data.chunkSize),tile);
        }
        public void SetTargets(IReadOnlyList<Transform> targets)=>bridge.SetTargets(targets);
        public bool IsCollisionReady(Vector3 position,float radius)
        {
            if(data==null||bridge.catalogAsset!=catalog||!bridge.IsCollisionReady(position,radius))return false;
            int x0=Mathf.FloorToInt((position.x+data.originX-radius)/data.chunkSize),x1=Mathf.FloorToInt((position.x+data.originX+radius)/data.chunkSize);
            int z0=Mathf.FloorToInt((position.z+data.originZ-radius)/data.chunkSize),z1=Mathf.FloorToInt((position.z+data.originZ+radius)/data.chunkSize);
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
            {
                if(!tiles.TryGetValue(new Vector2Int(x,z),out var tile))return false;
                var scene=SceneManager.GetSceneByName(tile.SceneName);
                if(!scene.IsValid()||!scene.isLoaded){colliders.Remove(tile.SceneName);return false;}
                if(!colliders.TryGetValue(tile.SceneName,out var found)||found.Length==0||found.All(c=>c==null))colliders[tile.SceneName]=found=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Collider>(true)).ToArray();
                bool ready=false;foreach(var c in found)if(c is MeshCollider mesh&&mesh.gameObject.name.StartsWith("Рельеф ",StringComparison.Ordinal)&&mesh.enabled&&mesh.gameObject.activeInHierarchy&&!mesh.isTrigger&&mesh.sharedMesh!=null){ready=true;break;}
                if(!ready)return false;
            }
            return true;
        }
        public bool TryGetDangerZone(out Vector3 center,out Vector2 radii)=>bridge.TryGetDangerZone(out center,out radii);
        public void BeginShutdown()=>bridge.BeginShutdown();
    }
}
