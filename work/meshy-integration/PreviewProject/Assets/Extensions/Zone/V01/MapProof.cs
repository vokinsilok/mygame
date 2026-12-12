using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine.SceneManagement;
using DevGame.V01.Gameplay;
using UnityEngine;
namespace DevGame.Zone.V01
{
    public sealed class MapProof:MonoBehaviour
    {
        public GameplayEntry entry;public ZoneGameplayWorld world;public string output;
        public bool Complete {get;private set;}
        public bool Passed {get;private set;}
        private IEnumerator Start()
        {
            if(string.IsNullOrEmpty(output))yield break;
            Directory.CreateDirectory(output);Guid id=Guid.NewGuid();var anchor=entry.Targets.Reserve(id,world.SpawnPosition);
            Vector3 start=anchor.position;int ready=0;bool negatives=true;
            foreach(float offset in new[]{0f,520f})
            {
                anchor.position=start+new Vector3(offset,0,0);double until=Time.realtimeSinceStartupAsDouble+15;
                while(!world.IsCollisionReady(anchor.position,.5f)&&Time.realtimeSinceStartupAsDouble<until)yield return null;
                if(!world.IsCollisionReady(anchor.position,.5f)){File.WriteAllText(Path.Combine(output,"failure.txt"),"MAP_COLLISION_TIMEOUT");Complete=true;yield break;}
                Physics.SyncTransforms();bool hit=Physics.Raycast(anchor.position+Vector3.up*500,Vector3.down,out var ground,1000);
                var row=new Row{offset=offset,x=anchor.position.x,z=anchor.position.z,loaded=world.LoadedCount,failed=world.FailedCount,rayHit=hit,groundY=hit?ground.point.y:0,scene=hit?ground.collider.gameObject.scene.name:""};
                File.AppendAllText(Path.Combine(output,"map-observations.ndjson"),JsonUtility.ToJson(row)+"\n");if(!hit){Complete=true;yield break;}ready++;
                var scene=SceneManager.GetSceneByName(row.scene);
                var terrain=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<MeshCollider>(true)).Where(c=>c.name.StartsWith("Рельеф ",StringComparison.Ordinal)).ToArray();
                bool terrainRejected=false,bindingRejected=false;
                try{foreach(var c in terrain)c.enabled=false;terrainRejected=terrain.Length>0&&!world.IsCollisionReady(anchor.position,.5f);}
                finally{foreach(var c in terrain)c.enabled=true;}
                var original=world.bridge.catalogAsset;
                try{world.bridge.catalogAsset=null;bindingRejected=!world.IsCollisionReady(anchor.position,.5f);}
                finally{world.bridge.catalogAsset=original;}
                negatives&=terrainRejected&&bindingRejected&&world.IsCollisionReady(anchor.position,.5f);
                File.AppendAllText(Path.Combine(output,"negative-observations.ndjson"),"{\"terrainDisabledRejected\":"+(terrainRejected?"true":"false")+",\"catalogBindingRejected\":"+(bindingRejected?"true":"false")+"}\n");
                var camera=Camera.main;if(camera!=null){camera.transform.position=anchor.position+new Vector3(40,65,-90);camera.transform.LookAt(ground.point);}
                yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,"map-"+ready+".png"));yield return null;
            }
            entry.BeginShutdown();double stop=Time.realtimeSinceStartupAsDouble+15;while(!world.IsShutdownComplete&&Time.realtimeSinceStartupAsDouble<stop)yield return null;
            Passed=ready==2&&negatives&&world.IsShutdownComplete;Complete=true;File.WriteAllText(Path.Combine(output,"result.json"),"{\"mapReadyTargets\":"+ready+",\"worldShutdown\":"+(world.IsShutdownComplete?"true":"false")+",\"input\":\"map anchor proof, not player movement\"}");
        }
        [Serializable]private sealed class Row{public float offset,x,z,groundY;public int loaded,failed;public bool rayHit;public string scene;}
    }
}
