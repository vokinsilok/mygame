using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using DevGame.S1.Zone;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    // Дополнение готовых16prefabs: настоящая конечная Death pose, без переимпорта FBX/клипов.
    public static class S4PopulationFinalizeNew
    {
        static string Output=>S4ActorVehicleCreateNew.Output+"/PopulationFinalization/v1";
        sealed class Pose { public Transform Node;public Vector3 Position,Scale;public Quaternion Rotation; }
        public static void CreateNew()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&!Directory.Exists(Full(Output)),"S4_POPULATION_FINALIZATION_EXISTS_OR_PLAY");
            var roles=S4ActorVehicleCreateNew.ReadPopulationBindings();var profiles=ZonePopulationProfiles.Create();Require(roles.Length==16,"S4_POPULATION_FINALIZE16");
            string index=S4ActorVehicleCreateNew.Output+"/binding-index.json",complete=S4ActorVehicleCreateNew.Output+"/BINDING_COMPLETE.json";
            string indexSha=Hash(Full(index)),completeSha=Hash(Full(complete));var before=new JArray();
            foreach(var role in roles)
            {
                string p=AssetDatabase.GetAssetPath(role.Prefab);var replica=role.Prefab.GetComponent<S4PopulationReplica>();var net=role.Prefab.GetComponent<NetworkObject>();
                Require(replica!=null&&replica.DeathClip==null&&replica.CarcassQueryShape==null&&net!=null,"S4_POPULATION_FINALIZE_UNEXPECTED_BINDING");
                Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(net,out string guid,out long id),"S4_POPULATION_FINALIZE_NETWORK_ID");
                before.Add(new JObject{{"profile",role.Profile},{"prefab",p},{"sha256",Hash(Full(p))},{"metaSha256",Hash(Full(p+".meta"))},{"guid",guid},{"networkLocalId",id},{"networkHash",NetworkHash(net)}});
            }
            Mk(Output);Json(Output+"/BEFORE.json",new JObject{{"indexSha256",indexSha},{"completeSha256",completeSha},{"prefabs",before}});var after=new JArray();
            try
            {
                foreach(JObject row in before)
                {
                    string p=(string)row["prefab"],key=(string)row["profile"];Pin(Full(p),(string)row["sha256"]);Pin(Full(p+".meta"),(string)row["metaSha256"]);
                    var root=PrefabUtility.LoadPrefabContents(p);
                    try
                    {
                        var replica=root.GetComponent<S4PopulationReplica>();var animator=replica.Animation;var clip=animator.runtimeAnimatorController.animationClips.Where(c=>c.name=="Death").Distinct().Single();
                        Require(clip.length>0&&AnimationUtility.GetCurveBindings(clip).Length>0,"S4_POPULATION_REAL_DEATH_CLIP");
                        var pose=root.GetComponentsInChildren<Transform>(true).Select(t=>new Pose{Node=t,Position=t.localPosition,Rotation=t.localRotation,Scale=t.localScale}).ToArray();
                        Bounds bounds;
                        try{clip.SampleAnimation(animator.gameObject,clip.length);bounds=Measure(root);}
                        finally{foreach(var t in pose){t.Node.localPosition=t.Position;t.Node.localRotation=t.Rotation;t.Node.localScale=t.Scale;}}
                        Require(Finite(bounds.center)&&Finite(bounds.size)&&bounds.size.x>0&&bounds.size.y>0&&bounds.size.z>0&&bounds.size.magnitude<20,"S4_POPULATION_DEATH_BOUNDS:"+key);
                        var query=new GameObject("MeasuredCarcassQuery");query.transform.SetParent(root.transform,false);query.layer=root.layer;var shape=query.AddComponent<BoxCollider>();shape.center=bounds.center;shape.size=Vector3.Max(bounds.size,Vector3.one*.04f);shape.enabled=false;
                        replica.DeathClip=clip;replica.CarcassQueryShape=shape;replica.ValidateContent(profiles[key],false);
                        Pin(Full(p),(string)row["sha256"]);PrefabUtility.SaveAsPrefabAsset(root,p);
                        after.Add(new JObject{{"profile",key},{"prefab",p},{"beforeSha256",row["sha256"]},{"afterSha256",Hash(Full(p))},{"deathClip",AssetDatabase.GetAssetPath(clip)},{"deathSeconds",clip.length},{"measuredTerminalBounds",BoundsJson(bounds)},{"originalBonePoseRestored",true}});
                    }
                    finally{PrefabUtility.UnloadPrefabContents(root);}
                    AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);var saved=AssetDatabase.LoadAssetAtPath<GameObject>(p);saved.GetComponent<S4PopulationReplica>().ValidateContent(profiles[key],false);var net=saved.GetComponent<NetworkObject>();
                    Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(net,out string g,out long id)&&g==(string)row["guid"]&&id==(long)row["networkLocalId"]&&NetworkHash(net)==(long)row["networkHash"],"S4_POPULATION_FINALIZE_NETWORK_CHANGED");Pin(Full(p+".meta"),(string)row["metaSha256"]);
                    Json(Output+"/PROGRESS.json",new JObject{{"completed",after}});
                }
                Pin(Full(index),indexSha);Pin(Full(complete),completeSha);Require(after.Count==16,"S4_POPULATION_FINALIZATION_COUNT");
                Json(Output+"/COMPLETE.json",new JObject{{"schema","devgame-s4-population-finalization-v1"},{"sourceIndexSha256",indexSha},{"sourceCompleteSha256",completeSha},{"prefabs",after},{"status","actual death pose measured; runtime/game not verified"}});AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            }
            catch(Exception ex){Require(!File.Exists(Full(Output+"/FAILED.json")),"S4_POPULATION_FAIL_REFUSE_OVERWRITE");Json(Output+"/FAILED.json",new JObject{{"error",ex.ToString()},{"completed",after}});throw;}
        }
        internal static Bounds Measure(GameObject root)
        {
            bool any=false;Bounds bounds=default;var lod=root.GetComponent<LODGroup>();Require(lod!=null&&lod.GetLODs().Length==3,"S4_POPULATION_FINALIZE_LOD3");
            foreach(var renderer in lod.GetLODs()[0].renderers)
            {
                Mesh mesh=null;bool own=false;
                try
                {
                    if(renderer is SkinnedMeshRenderer skinned){mesh=new Mesh();own=true;skinned.BakeMesh(mesh,renderer.localToWorldMatrix.determinant<0);}
                    else mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    Require(mesh!=null&&mesh.vertexCount>0,"S4_POPULATION_DEATH_MESH");var matrix=root.transform.worldToLocalMatrix*renderer.localToWorldMatrix;
                    foreach(var vertex in mesh.vertices){var p=matrix.MultiplyPoint3x4(vertex);Require(Finite(p),"S4_POPULATION_DEATH_VERTEX");if(!any){bounds=new Bounds(p,Vector3.zero);any=true;}else bounds.Encapsulate(p);}
                }
                finally{if(own&&mesh!=null)Object.DestroyImmediate(mesh);}
            }
            Require(any,"S4_POPULATION_DEATH_NO_RENDERERS");return bounds;
        }
        static long NetworkHash(NetworkObject value){var p=new SerializedObject(value).FindProperty("GlobalObjectIdHash");Require(p!=null,"S4_POPULATION_NETWORK_HASH");return p.longValue;}
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    }
}
