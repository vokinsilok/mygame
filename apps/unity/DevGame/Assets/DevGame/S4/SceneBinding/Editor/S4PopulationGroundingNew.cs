using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using DevGame.S1.Zone;
using DevGame.S4.ContentAuthoring;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    // Подъём существующего visual wrapper измеряется по24fps настоящего клипа.
    // Не меняет исходные FBX/bones/clip curves, server logical position или UID.
    public static class S4PopulationGroundingNew
    {
        static string Output=>S4ActorVehicleCreateNew.Output+"/PopulationGrounding/v1";
        sealed class Pose { public Transform Node;public Vector3 Position,Scale;public Quaternion Rotation; }
        public static void CreateNew()
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode&&!Directory.Exists(Full(Output)),"S4_POPULATION_GROUNDING_EXISTS_OR_PLAY");
            string earlier=S4ActorVehicleCreateNew.Output+"/PopulationFinalization/v1/COMPLETE.json";Pin(Full(earlier),"cb80bd619aa22081d4ab684fd7634e0edbaf8f075704e805c0e8df4d94a4ed0b");
            var old=JObject.Parse(File.ReadAllText(Full(earlier)));var rows=(JArray)old["prefabs"];var roles=S4ActorVehicleCreateNew.ReadPopulationBindings();Require(rows.Count==16&&roles.Length==16,"S4_POPULATION_GROUNDING16");
            var before=new JArray();foreach(JObject row in rows){string p=(string)row["prefab"];Pin(Full(p),(string)row["afterSha256"]);before.Add(new JObject{{"profile",row["profile"]},{"prefab",p},{"sha256",Hash(Full(p))},{"metaSha256",Hash(Full(p+".meta"))}});}
            Mk(Output);Json(Output+"/BEFORE.json",new JObject{{"sourceCompleteSha256",Hash(Full(earlier))},{"prefabs",before}});var done=new JArray();var profiles=ZonePopulationProfiles.Create();
            try
            {
                foreach(JObject row in before)
                {
                    string p=(string)row["prefab"],key=(string)row["profile"];Pin(Full(p),(string)row["sha256"]);var root=PrefabUtility.LoadPrefabContents(p);
                    try
                    {
                        var replica=root.GetComponent<S4PopulationReplica>();var clip=replica.DeathClip;var grounding=root.transform.Find("FBXCoordinateBasis");
                        Require(grounding!=null&&replica.Animation.transform.IsChildOf(grounding)&&replica.VisualGroundingRoot==null&&clip!=null&&clip.length>0&&clip.length<=10,"S4_POPULATION_GROUNDING_SOURCE");
                        var net=root.GetComponent<NetworkObject>();long networkBefore=NetworkHash(net);var poses=root.GetComponentsInChildren<Transform>(true).Select(t=>new Pose{Node=t,Position=t.localPosition,Rotation=t.localRotation,Scale=t.localScale}).ToArray();
                        var keys=new Keyframe[Mathf.CeilToInt(clip.length*24)+1];Bounds terminal=default;
                        try
                        {
                            for(int i=0;i<keys.Length;i++)
                            {float time=clip.length*i/(keys.Length-1);clip.SampleAnimation(replica.Animation.gameObject,time);var bounds=S4PopulationFinalizeNew.Measure(root);keys[i]=new Keyframe(time,Mathf.Max(0,.02f-bounds.min.y));if(i==keys.Length-1)terminal=bounds;}
                        }
                        finally{foreach(var pose in poses){pose.Node.localPosition=pose.Position;pose.Node.localRotation=pose.Rotation;pose.Node.localScale=pose.Scale;}}
                        Require(keys.All(k=>float.IsFinite(k.value)&&k.value>=0&&k.value<=4),"S4_POPULATION_GROUNDING_RANGE");var curve=new AnimationCurve(keys);
                        for(int i=0;i<keys.Length;i++){AnimationUtility.SetKeyLeftTangentMode(curve,i,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(curve,i,AnimationUtility.TangentMode.Linear);}
                        var shape=replica.CarcassQueryShape;Require(Vector3.Distance(shape.center,terminal.center)<.001f,"S4_POPULATION_GROUNDING_TERMINAL_MATCH");float lift=keys[keys.Length-1].value;
                        replica.VisualGroundingRoot=grounding;replica.GroundingRestPosition=grounding.localPosition;replica.DeathGroundLift=curve;shape.center=terminal.center+Vector3.up*lift;replica.ValidateContent(profiles[key]);
                        Pin(Full(p),(string)row["sha256"]);PrefabUtility.SaveAsPrefabAsset(root,p);Require(NetworkHash(root.GetComponent<NetworkObject>())==networkBefore,"S4_POPULATION_GROUNDING_NETWORK");
                        done.Add(new JObject{{"profile",key},{"prefab",p},{"beforeSha256",row["sha256"]},{"afterSha256",Hash(Full(p))},{"samples",keys.Length},{"maximumLiftMetres",keys.Max(k=>k.value)},{"terminalLiftMetres",lift},{"terminalMinimumY",terminal.min.y+lift},{"sourceAnimationChanged",false},{"logicalPositionChanged",false}});
                    }
                    finally{PrefabUtility.UnloadPrefabContents(root);}
                    AssetDatabase.ImportAsset(p,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<S4PopulationReplica>().ValidateContent(profiles[key]);Pin(Full(p+".meta"),(string)row["metaSha256"]);Json(Output+"/PROGRESS.json",new JObject{{"completed",done}});
                }
                Require(done.Count==16,"S4_POPULATION_GROUNDING_COUNT");Json(Output+"/COMPLETE.json",new JObject{{"schema","devgame-s4-population-grounding-v1"},{"prefabs",done},{"status","measured clips and grounded query bindings; no runtime/game PASS"}});AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            }
            catch(Exception ex){Json(Output+"/FAILED.json",new JObject{{"error",ex.ToString()},{"completed",done}});throw;}
        }
        static long NetworkHash(NetworkObject net){var p=new SerializedObject(net).FindProperty("GlobalObjectIdHash");Require(p!=null,"S4_POPULATION_GROUNDING_NETWORK_HASH");return p.longValue;}
    }
}
