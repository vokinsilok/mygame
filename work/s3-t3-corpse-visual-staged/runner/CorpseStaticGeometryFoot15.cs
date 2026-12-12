#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.QA.CorpseVisual32
{
    // Temporary explicit executeMethod only. No scene/product/player/asset writes.
    public static class CorpseStaticGeometry
    {
        const string ScenePath="Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string SceneHash="65c133a214678f9e9dd5ec0d2b0bf29e652f6ddd83c690cc48a8707f33e48b1c";
        [DllImport("libc",SetLastError=true)] static extern int chmod(string path,int mode);
        static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);}
        static string Arg(string name){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,name);Need(i>=0&&i+1<a.Length,"CORPSE_QUERY_ARGUMENT_REQUIRED");return a[i+1];}
        static string Hash(string path){using(var f=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static JObject Vec(Vector3 v)=>new JObject{["x"]=v.x,["y"]=v.y,["z"]=v.z};
        static JObject Box(Vector3 lo,Vector3 hi)=>new JObject{["min"]=Vec(lo),["max"]=Vec(hi)};
        static bool Inside(Vector3 v,Vector3 lo,Vector3 hi)=>v.x>=lo.x&&v.x<=hi.x&&v.y>=lo.y&&v.y<=hi.y&&v.z>=lo.z&&v.z<=hi.z;
        static bool Clear(Vector3 a,Vector3 b)=>!Physics.Linecast(a,b,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        public static void Execute()
        {
            Need(Application.isBatchMode&&!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling&&!EditorApplication.isUpdating,"CORPSE_QUERY_BATCH_IDLE_EDITOR_ONLY");
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            Need(Path.GetFullPath(Application.dataPath)==Path.Combine(root,"apps/unity/DevGame/Assets"),"CORPSE_QUERY_CANONICAL_ROOT_ONLY");
            string sources=Path.GetFullPath(Arg("-corpseSources")),sourceHash=Arg("-corpseSourceSHA"),builds=Path.GetFullPath(Arg("-corpseBuilds")),buildHash=Arg("-corpseBuildSHA");
            Need(Hash(sources)==sourceHash&&Hash(builds)==buildHash,"CORPSE_QUERY_EXPLICIT_CANONICAL_SHA");
            var map=JObject.Parse(File.ReadAllText(sources));var build=JObject.Parse(File.ReadAllText(builds));
            Need(map.Count==459&&(string)build["source_flat_pins_sha256"]==sourceHash&&(string)build["profile"]=="s3.0.0-dev"&&(int?)build["ngo"]==204,"CORPSE_QUERY_ACTUAL459_BUILD_BINDING");
            string scene=Path.GetFullPath(Path.Combine(Application.dataPath,"DevGame/S3/Scenes/S3_Meshy_S3B.unity"));
            Need(Hash(scene)==SceneHash&&(string)map["apps/unity/DevGame/"+ScenePath]==SceneHash,"CORPSE_QUERY_EXACT_NEW_S3B_NOT_OLD_VIS");
            string output=Path.GetFullPath(Arg("-corpseOutput")),parent=Path.GetDirectoryName(output),owned=Path.Combine(root,"work/s3-t3-corpse-visual-staged")+Path.DirectorySeparatorChar;
            Need(output.StartsWith(owned,StringComparison.Ordinal)&&Directory.Exists(parent)&&!File.Exists(output),"CORPSE_QUERY_NEW_OWNED_OUTPUT_ONLY");
            for(var d=new DirectoryInfo(parent);d!=null;d=d.Parent)Need((d.Attributes&FileAttributes.ReparsePoint)==0,"CORPSE_QUERY_NO_SYMLINK_PARENT");
            float eyeY=float.Parse(Arg("-corpseNominalEyeY"),CultureInfo.InvariantCulture),height=float.Parse(Arg("-corpseNominalHeight"),CultureInfo.InvariantCulture),yaw=float.Parse(Arg("-corpseNominalYaw"),CultureInfo.InvariantCulture);
            Need(float.IsFinite(eyeY)&&float.IsFinite(height)&&height>=1.5f&&height<=2.2f&&float.IsFinite(yaw),"CORPSE_QUERY_EXPLICIT_NOMINAL_GEOMETRY_INPUTS");
            var saved=EditorSceneManager.GetSceneManagerSetup();
            for(int i=0;i<SceneManager.sceneCount;i++){var s=SceneManager.GetSceneAt(i);Need(!s.isDirty&&(s.path==ScenePath||s.path.Length==0&&s.rootCount==0),"CORPSE_QUERY_DIRTY_OR_UNKNOWN_SCENE");}
            bool success=false;
            try
            {
                var opened=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Need(opened.IsValid()&&!opened.isDirty,"CORPSE_QUERY_EXISTING_CLEAN_SCENE");Physics.SyncTransforms();
                Vector3 lo=new Vector3(8.25f,.1f,-9.25f),hi=new Vector3(12.75f,2.75f,-6.75f);var found=new Collider[256];
                int hits=Physics.OverlapBoxNonAlloc((lo+hi)*.5f,(hi-lo)*.5f,found,Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                var blockers=new JArray();for(int i=0;i<Math.Min(hits,8);i++)blockers.Add(new JObject{["name"]=found[i].name.Length<=128?found[i].name:found[i].name.Substring(0,128),["layer"]=found[i].gameObject.layer});
                Vector3 eye=new Vector3(11.5f,eyeY,-8),head=new Vector3(9,.03f+height*.92f,-8),baseMuzzle=eye-Vector3.up*.205f+(Quaternion.Euler(0,yaw,0)*Vector3.right)*.22f;
                Vector3 aim=(head-baseMuzzle).normalized,origin=baseMuzzle+aim*1.37f,shoulder=eye-Vector3.up*.205f;
                Need(Inside(shoulder,lo,hi)&&Inside(baseMuzzle,lo,hi)&&Inside(origin,lo,hi)&&Inside(head,lo,hi),"CORPSE_QUERY_NOMINAL_RAYS_OUTSIDE_ENVELOPE");
                bool shoulderClear=Clear(shoulder,origin),headClear=Clear(origin,head),envelopeClear=hits==0;
                Need(Hash(scene)==SceneHash&&Hash(sources)==sourceHash&&Hash(builds)==buildHash&&!opened.isDirty,"CORPSE_QUERY_SOURCE_SCENE_DRIFT");
                var result=new JObject{["purpose"]="devgame-s3-corpse-static-clearance-v1",["scope"]="static_world_only",["source_manifest_sha256"]=sourceHash,["build_manifest_sha256"]=buildHash,["scene_sha256"]=SceneHash,["source_scene_before_after_equal"]=true,
                    ["shoulder_to_muzzle_clear"]=shoulderClear,["nominal_head_ray_clear"]=headClear,["ray_envelope_clear"]=envelopeClear,["no_colliders_excluded"]=true,["runtime_ballistic_proof"]=false,
                    ["foot_bounds"]=new JObject{["2"]=Box(new Vector3(10.75f,0,-8.75f),new Vector3(12.25f,.08f,-7.25f)),["3"]=Box(new Vector3(8.25f,0,-8.75f),new Vector3(9.75f,.08f,-7.25f))},["clear_ray_envelope"]=Box(lo,hi),
                    ["collider_count_all_scene"]=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length,["blocking_count"]=hits,["blocker_records_truncated"]=hits>8,["blockers_first8"]=blockers,
                    ["nominal_inputs_are_root_explicit_not_runtime_observed"]=true,["nominal_eye"]=Vec(eye),["nominal_height"]=height,["nominal_yaw"]=yaw,["nominal_origin"]=Vec(origin),["nominal_head"]=Vec(head)};
                byte[] raw=Encoding.UTF8.GetBytes(result.ToString(Formatting.None));Need(raw.Length<=16384,"CORPSE_QUERY_OUTPUT16K");
                Need(chmod(parent,448)==0,"CORPSE_QUERY_PRIVATE_OUTPUT_DIRECTORY");using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Need(chmod(output,384)==0,"CORPSE_QUERY_PRIVATE_OUTPUT_FILE");f.Write(raw,0,raw.Length);f.Flush(true);}
                success=shoulderClear&&headClear&&envelopeClear;Debug.Log(success?"S3_CORPSE_STATIC_GEOMETRY_CLEAR":"S3_CORPSE_STATIC_GEOMETRY_BLOCKED");
            }
            finally{if(saved.Length>0)EditorSceneManager.RestoreSceneManagerSetup(saved);else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);}
            Need(success,"CORPSE_QUERY_STATIC_CLEARANCE_FAILED_ARTIFACT_PRESERVED");
        }
    }
}
#endif
