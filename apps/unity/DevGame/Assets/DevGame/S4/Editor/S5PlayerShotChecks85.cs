using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    public static class S5PlayerShotChecks85
    {
        static Vector3 Point(JToken value)=>new Vector3((float)value["x"],(float)value["y"],(float)value["z"]);
        public static void Run()
        {
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            string output=Path.Combine(repo,"work/s5-completion/player-shot85-r1/RESULT.json");
            if(File.Exists(output))throw new IOException("SHOT85_CREATE_ONLY");
            var ready=JObject.Parse(File.ReadAllText(Path.Combine(repo,"work/s4-integration/build-inputs/READINESS84.json")));
            EditorSceneManager.OpenScene((string)ready["scene"],OpenSceneMode.Single);
            var game=UnityEngine.Object.FindFirstObjectByType<S1Game>();
            if(game==null||game.playerPrefab==null)throw new IOException("SHOT85_ACTUAL_PREFAB_REQUIRED");
            string logs=Path.Combine(repo,"work/s3-t3-stand/stands/t4-world-migration-r1/private");
            var pose=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-ffbd395d35954ef281c999f00717e18a/observed-0005.json")));
            var ack=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-ffbd395d35954ef281c999f00717e18a/observed-0006.json")));
            var target=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-09d5c0d9220a47918254fd6e1c4ac20c/observed-0007.json")));
            var preview=EditorSceneManager.NewPreviewScene();
            try
            {
                var actor=(GameObject)PrefabUtility.InstantiatePrefab(game.playerPrefab,preview);
                var capsule=actor.GetComponent<CharacterController>();
                if(capsule==null)throw new IOException("SHOT85_CAPSULE_REQUIRED");
                capsule.enabled=false;actor.transform.SetPositionAndRotation(Point(target["owner_aim_projection"]["player_position"]),Quaternion.Euler(0,(float)target["owner_aim_projection"]["yaw_degrees"],0));capsule.enabled=true;
                var physics=preview.GetPhysicsScene();Physics.SyncTransforms();physics.Simulate(.01f);
                Vector3 eye=Point(pose["owner_aim_projection"]["server_eye_position"]),aim=Point(ack["response"]["sent_aim"]);
                Vector3 origin=S5WeaponGeometry.Muzzle(eye,(float)pose["owner_aim_projection"]["yaw_degrees"],aim,false,S3WeaponCatalog.K1);
                Vector3 scattered=Quaternion.AngleAxis(Mathf.Sin(2.399f)*.3f*.1f,Vector3.up)*aim;
                var rows=new JArray();
                void Query(string label,Vector3 direction,float distance)
                {
                    var hits=S4PhysicsQuery.RaycastAll(physics,origin,direction.normalized,distance,Physics.DefaultRaycastLayers);
                    var hit=hits.OrderBy(h=>h.distance).FirstOrDefault();
                    rows.Add(new JObject{["case"]=label,["count"]=hits.Length,["hitTarget"]=hit.collider==capsule,["distance"]=hit.collider!=null?hit.distance:0,
                        ["hitFraction"]=hit.collider!=null?actor.transform.InverseTransformPoint(hit.point).y/capsule.height:0,
                        ["hasS1PlayerParent"]=hit.collider!=null&&hit.collider.GetComponentInParent<S1Player>()!=null});
                }
                Query("provided aim",aim,40);Query("server scattered aim",scattered,40);
                foreach(float dt in new[]{.05f,1f/60})
                {Vector3 step=scattered*750*dt+Physics.gravity*(.5f*dt*dt);Query("first ballistic segment "+dt,step,step.magnitude);}
                capsule.height=capsule.height;Physics.SyncTransforms();
                Query("after same height posture assignment",scattered,40);
                capsule.Move(Vector3.zero);Physics.SyncTransforms();
                Query("after controller move",scattered,40);
                bool every=rows.OfType<JObject>().All(r=>(bool)r["hitTarget"]&&(float)r["hitFraction"]>.84f&&(bool)r["hasS1PlayerParent"]);
                var result=new JObject{["status"]=every?"ACTUAL_PREFAB_ISOLATED_HEAD_RAY_HITS_NOT_NATIVE_IMPACT_PROOF":"ACTUAL_PREFAB_ISOLATED_HEAD_RAY_MISS_REPRODUCED",
                    ["prefab"]=AssetDatabase.GetAssetPath(game.playerPrefab),["layer"]=actor.layer,["capsuleEnabled"]=capsule.enabled,["capsuleIsTrigger"]=capsule.isTrigger,
                    ["height"]=capsule.height,["radius"]=capsule.radius,["center"]=JObject.FromObject(new{x=capsule.center.x,y=capsule.center.y,z=capsule.center.z}),
                    ["origin"]=JObject.FromObject(new{x=origin.x,y=origin.y,z=origin.z}),["queries"]=rows,["authoredAssetsChanged"]=false,["savedDataAccessed"]=false,
                    ["scope"]="same actual main-scene player prefab and captured poses/aim; isolated preview physics. Does not recreate live server authority, streaming, scheduling or protection state."};
                Directory.CreateDirectory(Path.GetDirectoryName(output));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(result.ToString());
                Debug.Log("S5_PLAYER_SHOT_ISOLATED:"+every);
            }
            finally{EditorSceneManager.ClosePreviewScene(preview);}
        }
    }
}
