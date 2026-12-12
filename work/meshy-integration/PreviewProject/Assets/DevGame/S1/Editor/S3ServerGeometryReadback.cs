using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Explicit isolated-clone Editor geometry query; never enters play mode or saves assets.
    public static class S3ServerGeometryReadback
    {
        const string Repo="/Users/vokinsilok/DevGame",Clone=Repo+"/work/meshy-integration/PreviewProject";
        const string Input=Repo+"/work/s3-t3-rescue49/aim-observation/accepted-six-fire-receipts.json";
        const string InputSha="a2a499b8dd55e320480fefd549e593b40b8e495ceeb6e3c777f33d2b88f79b4c";
        const string Evidence=Repo+"/work/s3-t3-rescue49/server-geometry-staged/runs";
        const string Tool="Assets/DevGame/S1/Editor/S3ServerGeometryReadback.cs";
        static readonly string[] Scenes={"Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity","Assets/DevGame/S3/Scenes/S3_Meshy.unity"};
        static readonly string[] SceneSha={"68cef0668429bd41ff4fd651ffb4347bef9ca89be71b8d69becbe32290c1ea52","bf8329b3a8de0e90afb46b41d377d3a52db8e2892f30fcbf7958b5504bee702a"};
        static readonly string[] Authors={"Assets/DevGame/S2/Scenes/ZastavaSurvival.unity","Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity",Scenes[0]};
        [DllImport("libc",SetLastError=true)] static extern int chmod(string path,uint mode);
        static void Need(bool value,string code){if(!value)throw new InvalidOperationException(code);}
        static string Arg(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);Need(i>=0&&i+1<a.Length,"GEOMETRY_ARGUMENT_REQUIRED");return a[i+1];}
        static string Hash(string path){using(var f=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
        static object V(Vector3 p){Need(float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z),"GEOMETRY_VECTOR_NONFINITE");return new{x=p.x,y=p.y,z=p.z};}
        static void NoLinks(string path){for(var p=path;p!=null;p=Path.GetDirectoryName(p))if(File.Exists(p)||Directory.Exists(p))Need((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"GEOMETRY_LINK_REJECTED");}
        static Dictionary<string,string> Hashes(string[] paths)=>paths.ToDictionary(p=>p,p=>Hash(Path.Combine(Clone,p)),StringComparer.Ordinal);
        static string Aggregate(Dictionary<string,string> values){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",values.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+":"+p.Value))))).Replace("-","").ToLowerInvariant();}
        static object C(Collider c)=>new{name=c.name,type=c.GetType().Name,bounds=new{center=V(c.bounds.center),size=V(c.bounds.size)},layer=c.gameObject.layer,enabled=c.enabled,trigger=c.isTrigger};
        static object Ray(Vector3 eye,Vector3 pose,Vector3 center,Vector3 aim,int ordinal,JObject receipt,string mode)
        {
            Need(float.IsFinite(aim.sqrMagnitude)&&aim.sqrMagnitude>=.9f&&aim.sqrMagnitude<=1.1f,"GEOMETRY_AIM_INVALID");aim.Normalize();
            Vector3 right=Quaternion.Euler(0,180,0)*Vector3.right,baseMuzzle=eye-Vector3.up*.205f+right*.22f,from=baseMuzzle+aim*1.37f;
            float forward=Vector3.Dot(center-from,aim),length=Vector3.Distance(from,center)+.65f,cross=Vector3.Cross(center-from,aim).magnitude;
            var all=Physics.RaycastAll(from,aim,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).ToArray();
            return new{receipt_ordinal=ordinal,operation=(string)receipt["operation_id"],receipt_sha256=(string)receipt["receipt_sha256"],mode,yaw_degrees=180,counterfactual=mode=="corrected_base_muzzle",
                pose_assumption=V(pose),eye_assumption=V(eye),base_muzzle=V(baseMuzzle),from=V(from),aim=V(aim),target_center=V(center),ray_length=length,extension_past_center_m=.65f,
                analytic_center_forward_m=forward,analytic_cross_track_m=cross,analytic_static_sphere_radius_m=.65f,hit_count=all.Length,hits_truncated=all.Length>8,
                first8=all.Take(8).Select(h=>new{distance=h.distance,point=V(h.point),collider=C(h.collider)}).ToArray()};
        }
        public static void Run()
        {
            Need(Path.GetFullPath(Application.dataPath)==Clone+"/Assets"&&!EditorApplication.isPlayingOrWillChangePlaymode,"GEOMETRY_ISOLATED_CLONE_ONLY");
            Need(Environment.GetCommandLineArgs().Contains("--s3-geometry-read-only"),"GEOMETRY_EXPLICIT_READONLY_REQUIRED");
            string input=Path.GetFullPath(Arg("--s3-geometry-receipts")),output=Path.GetFullPath(Arg("--s3-geometry-output")),parent=Path.GetDirectoryName(output);
            Need(input==Input&&new FileInfo(input).Length<=65536&&Hash(input)==InputSha,"GEOMETRY_EXACT_SIX_RECEIPTS_INPUT");
            Need(Path.GetDirectoryName(parent)==Evidence&&Path.GetFileName(parent).StartsWith("geometry-",StringComparison.Ordinal)&&Path.GetExtension(output)==".json"&&!File.Exists(output),"GEOMETRY_FRESH_OUTPUT_SCOPE");
            NoLinks(input);NoLinks(parent);Need(Application.platform==RuntimePlatform.OSXEditor||Application.platform==RuntimePlatform.LinuxEditor,"GEOMETRY_POSIX_EDITOR_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"GEOMETRY_EXISTING_DIRTY_SCENE");
            var data=JObject.Parse(File.ReadAllText(input));var receipts=(JArray)data["rows"];
            Need((string)data["readonly"]=="on"&&receipts.Count==6&&receipts.All(r=>(int)r["action"]==4)&&receipts.Select(r=>(string)r["operation_id"]).Distinct().Count()==6,"GEOMETRY_SIX_ACCEPTED_FIRE_ROWS");
            var assets=AssetDatabase.GetDependencies(Scenes,true).Concat(Authors).Concat(Scenes).Concat(new[]{Tool}).Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&File.Exists(Path.Combine(Clone,p))).Distinct().ToArray();
            var paths=assets.Concat(assets.Select(p=>p+".meta").Where(p=>File.Exists(Path.Combine(Clone,p)))).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            var before=Hashes(paths);var rows=new List<object>();Dictionary<string,string> after=null;
            try{
                for(int sceneIndex=0;sceneIndex<Scenes.Length;sceneIndex++){
                    Need(Hash(Path.Combine(Clone,Scenes[sceneIndex]))==SceneSha[sceneIndex],"GEOMETRY_SCENE_PREIMAGE_CHANGED");
                    var scene=EditorSceneManager.OpenScene(Scenes[sceneIndex],OpenSceneMode.Single);Physics.SyncTransforms();
                    var game=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<S1Game>(true)).Single();Need(game.mutantSpawn!=null,"GEOMETRY_MUTANT_ANCHOR_REQUIRED");
                    var visual=game.mutantVisual==null?Array.Empty<Collider>():game.mutantVisual.GetComponentsInChildren<Collider>(true);Need(visual.Length<=16,"GEOMETRY_VISUAL_COLLIDER_BOUND");
                    var rays=new List<object>();Vector3 center=new Vector3(2,.67f,-32);
                    for(int i=0;i<receipts.Count;i++){
                        var receipt=(JObject)receipts[i];var v=receipt["accepted_aim"];Vector3 accepted=new Vector3((float)v["x"],(float)v["y"],(float)v["z"]);
                        Vector3 pose=i<2?new Vector3(.16797562f,.03f,1.77409f):new Vector3(.209183291f,.029999733f,-.508737f),eye=pose+Vector3.up*1.6f;
                        Need(Vector3.Distance(accepted,(center-eye).normalized)<.00001f,"GEOMETRY_PROVIDED_LEGACY_POSE_AIM_BINDING");
                        Vector3 baseMuzzle=eye-Vector3.up*.205f+(Quaternion.Euler(0,180,0)*Vector3.right)*.22f;
                        rays.Add(Ray(eye,pose,center,accepted,i,receipt,"legacy_accepted_eye_only"));rays.Add(Ray(eye,pose,center,(center-baseMuzzle).normalized,i,receipt,"corrected_base_muzzle"));
                    }
                    rows.Add(new{scene=scene.path,scene_sha256=SceneSha[sceneIndex],mutant_spawn=V(game.mutantSpawn.position),mutant_visual_position=game.mutantVisual==null?null:V(game.mutantVisual.transform.position),
                        scene_collider_count=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Collider>(true).Length),mutant_visual_colliders=visual.Select(C).ToArray(),rays});
                    Need(!scene.isDirty,"GEOMETRY_QUERY_DIRTIED_SCENE");
                }
            }finally{after=Hashes(paths);Need(before.Count==after.Count&&before.All(p=>after[p.Key]==p.Value)&&Hash(input)==InputSha,"GEOMETRY_SCENE_AUTHOR_ASSETS_OR_INPUT_CHANGED");}
            var authors=Authors.Concat(Scenes).Distinct().SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,p=>before[p]);
            var payload=new{purpose="s3-editor-static-geometry-readback-v1",unity=Application.unityVersion,source="isolated_editor_static_scenes_not_server_runtime",input_sha256=InputSha,
                generated_unix=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),pose_and_yaw_source="root_provided_historical_assumptions_no_player_instantiated",physics_layers="DefaultRaycastLayers",triggers="Ignore",
                scene_sha_before=Scenes.ToDictionary(p=>p,p=>before[p]),scene_sha_after=Scenes.ToDictionary(p=>p,p=>after[p]),query_sha_before=before[Tool],query_sha_after=after[Tool],receipts_sha_before=InputSha,receipts_sha_after=Hash(input),
                source_file_count=before.Count,source_digest_before=Aggregate(before),source_digest_after=Aggregate(after),author_scene_and_meta_sha256=authors,source_bytes_unchanged=true,
                runtime_verified=false,ballistics_or_hit_proven=false,new_shots=0,gravity_segments_simulated=false,scenes=rows};
            byte[] bytes=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload,Formatting.None));Need(bytes.Length<=65536,"GEOMETRY_OUTPUT_64K_BOUND");
            Directory.CreateDirectory(Evidence);Need(chmod(Evidence,448)==0,"GEOMETRY_PRIVATE_ROOT_MODE");Directory.CreateDirectory(parent);Need(chmod(parent,448)==0,"GEOMETRY_PRIVATE_RUN_MODE");NoLinks(parent);
            using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Need(chmod(output,384)==0,"GEOMETRY_PRIVATE_FILE_MODE");file.Write(bytes,0,bytes.Length);file.Flush(true);}
            Debug.Log("S3_GEOMETRY_READBACK scenes=2 rays=24 bytes="+bytes.Length+" sha256="+Hash(output));
        }
    }
}
