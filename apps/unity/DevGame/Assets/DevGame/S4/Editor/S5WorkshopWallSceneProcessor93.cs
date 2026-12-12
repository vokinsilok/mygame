using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Build/play scene processing precedes static batching. Never saves the authored scene.
    [BuildCallbackVersion(2)]
    public sealed class S5WorkshopWallSceneProcessor93 : IProcessSceneWithReport
    {
        public int callbackOrder=>-10000;
        public void OnProcessScene(Scene scene,BuildReport report)
        {
            if(scene.name!="surface-15-16-visual"&&scene.name!="surface-16-16-visual")return;
            S4WorkshopWallRepair93.ValidateForBuild();
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(repo,"work/s5-completion/workshop-walls91/RUNTIME-BINDINGS93.json")));
            var rows=((JArray)doc["bindings"]).Where(x=>(string)x["scene"]==scene.name).ToArray();int applied=0;
            var filters=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MeshFilter>(true)).ToArray();
            foreach(var row in rows)
            {
                var found=filters.Where(f=>f.sharedMesh!=null&&f.sharedMesh.name==(string)row["sourceMeshName"]&&f.sharedMesh.vertexCount==(int)row["sourceVertices"]&&f.sharedMesh.subMeshCount==1&&f.sharedMesh.GetIndexCount(0)==(uint)(int)row["sourceIndices"]).ToArray();
                if(found.Length!=1)throw new BuildFailedException("S5_WORKSHOP93_EXACT_SOURCE_BINDING "+scene.name+"/"+(string)row["sourceMeshName"]+" candidates="+string.Join(";",filters.Where(f=>f.name.Contains("GarageLintel")).Select(f=>f.name+":"+f.sharedMesh.name+":"+f.sharedMesh.vertexCount+":"+f.sharedMesh.subMeshCount+":"+f.sharedMesh.GetIndexCount(0)+":batched="+f.GetComponent<MeshRenderer>().isPartOfStaticBatch)));
                var filter=found[0];var renderer=filter.GetComponent<MeshRenderer>();
                if(renderer==null||renderer.isPartOfStaticBatch||filter.GetComponent<S5WorkshopWallVisual>()!=null)throw new BuildFailedException("S5_WORKSHOP93_PRE_BATCH_REQUIRED");
                var matrix=filter.transform.localToWorldMatrix;for(int a=0;a<4;a++)for(int b=0;b<4;b++)if(Mathf.Abs(matrix[a,b]-(a==b?1:0))>1e-6f)throw new BuildFailedException("S5_WORKSHOP93_WORLD_TRANSFORM");
                var replacement=AssetDatabase.LoadAssetAtPath<Mesh>((string)row["resource"]);
                var collider=filter.GetComponent<MeshCollider>();var originalCollision=collider==null?null:collider.sharedMesh;
                filter.sharedMesh=replacement;var tag=filter.gameObject.AddComponent<S5WorkshopWallVisual>();tag.Revision="coplanar93";tag.SourceMesh=(string)row["sourceMeshName"];
                if(collider!=null&&collider.sharedMesh!=originalCollision)throw new BuildFailedException("S5_WORKSHOP93_COLLIDER_CHANGED");applied++;
            }
            if(applied!=rows.Length)throw new BuildFailedException("S5_WORKSHOP93_REPAIR_COUNT");
            Debug.Log("S5_WORKSHOP93_SCENE_PROCESSED "+scene.name+" meshes="+applied+" sourceAssetSaved=false");
        }
    }
}
