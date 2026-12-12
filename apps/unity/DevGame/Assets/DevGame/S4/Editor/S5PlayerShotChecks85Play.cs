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
    [InitializeOnLoad]
    public static class S5PlayerShotChecks85Play
    {
        const string Flag="DevGame.S5.Shot85.Play";
        static double after;
        static S5PlayerShotChecks85Play(){if(SessionState.GetBool(Flag,false))Register();}
        static void Register(){EditorApplication.playModeStateChanged-=Changed;EditorApplication.playModeStateChanged+=Changed;EditorApplication.update-=Tick;EditorApplication.update+=Tick;}
        public static void Start()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new IOException("SHOT85_PLAY_IDLE_REQUIRED");
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
            var ready=JObject.Parse(File.ReadAllText(Path.Combine(repo,"work/s4-integration/build-inputs/READINESS84.json")));
            EditorSceneManager.OpenScene((string)ready["scene"],OpenSceneMode.Single);
            var game=UnityEngine.Object.FindFirstObjectByType<S1Game>();
            if(game==null||game.playerPrefab==null)throw new IOException("SHOT85_PLAY_PREFAB_REQUIRED");
            SessionState.SetString(Flag+".prefab",AssetDatabase.GetAssetPath(game.playerPrefab));
            // Enter play with only an empty scene: no S1Game, server, credentials or database owner.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Flag,true);SessionState.SetBool(Flag+".done",false);SessionState.SetBool(Flag+".ran",false);Register();
            EditorApplication.isPlaying=true;
        }
        static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Flag+".done",false))
            {SessionState.SetBool(Flag,false);EditorApplication.Exit(SessionState.GetInt(Flag+".exit",1));}
        }
        static Vector3 Point(JToken v)=>new Vector3((float)v["x"],(float)v["y"],(float)v["z"]);
        static void Tick()
        {
            if(!EditorApplication.isPlaying||SessionState.GetBool(Flag+".ran",false))return;
            if(after==0){after=EditorApplication.timeSinceStartup+1;return;}
            if(EditorApplication.timeSinceStartup<after)return;
            SessionState.SetBool(Flag+".ran",true);int code=1;Scene scene=default;
            try
            {
                string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
                string output=Path.Combine(repo,"work/s5-completion/player-shot85-play-r3/RESULT.json");
                if(File.Exists(output)||UnityEngine.Object.FindFirstObjectByType<S1Game>()!=null)throw new IOException("SHOT85_PLAY_CREATE_ONLY_EMPTY_SCENE");
                string logs=Path.Combine(repo,"work/s3-t3-stand/stands/t4-world-migration-r1/private");
                var pose=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-ffbd395d35954ef281c999f00717e18a/observed-0005.json")));
                var ack=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-ffbd395d35954ef281c999f00717e18a/observed-0006.json")));
                var target=JObject.Parse(File.ReadAllText(Path.Combine(logs,"native-09d5c0d9220a47918254fd6e1c4ac20c/observed-0007.json")));
                scene=SceneManager.CreateScene("S5 isolated play collider",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                var actor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Flag+".prefab","")));
                SceneManager.MoveGameObjectToScene(actor,scene);var capsule=actor.GetComponent<CharacterController>();
                capsule.enabled=false;actor.transform.SetPositionAndRotation(Point(target["owner_aim_projection"]["player_position"]),Quaternion.Euler(0,(float)target["owner_aim_projection"]["yaw_degrees"],0));capsule.enabled=true;
                var physics=scene.GetPhysicsScene();Physics.SyncTransforms();physics.Simulate(.01f);capsule.Move(Vector3.zero);Physics.SyncTransforms();
                Vector3 aim=Point(ack["response"]["sent_aim"]),eye=Point(pose["owner_aim_projection"]["server_eye_position"]);
                Vector3 origin=S5WeaponGeometry.Muzzle(eye,(float)pose["owner_aim_projection"]["yaw_degrees"],aim,false,S3WeaponCatalog.K1);
                Vector3 scattered=Quaternion.AngleAxis(Mathf.Sin(2.399f)*.3f*.1f,Vector3.up)*aim;
                var rows=new JArray();
                void Query(string label,Collider expected,Vector3 direction,float distance,int layers=Physics.DefaultRaycastLayers,QueryTriggerInteraction trigger=QueryTriggerInteraction.Ignore)
                {
                    var hits=new RaycastHit[512];int found=physics.Raycast(origin,direction.normalized,hits,distance,layers,trigger);
                    if(found>=hits.Length)throw new IOException("SHOT85_RAY_BUDGET");Array.Resize(ref hits,found);var hit=hits.OrderBy(h=>h.distance).FirstOrDefault();
                    rows.Add(new JObject{["case"]=label,["count"]=hits.Length,["hitExpected"]=hit.collider==expected,["distance"]=hit.collider!=null?hit.distance:0,
                        ["hitFraction"]=hit.collider!=null?actor.transform.InverseTransformPoint(hit.point).y/capsule.height:0,
                        ["hasS1PlayerParent"]=hit.collider!=null&&hit.collider.GetComponentInParent<S1Player>()!=null});
                }
                Query("play CharacterController direct aim",capsule,aim,40);
                Query("play CharacterController scattered",capsule,scattered,40);
                foreach(float dt in new[]{.05f,1f/60}){Vector3 delta=scattered*750*dt+Physics.gravity*(.5f*dt*dt);Query("play first segment "+dt,capsule,delta,delta.magnitude);}
                bool priorDetection=capsule.detectCollisions;capsule.detectCollisions=true;Physics.SyncTransforms();
                Query("controller detectCollisions explicitly true",capsule,scattered,40);
                bool direct=capsule.Raycast(new Ray(origin,scattered),out var directHit,40);
                bool inDefault=Physics.defaultPhysicsScene.Raycast(origin,scattered,out var defaultHit,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Vector3 ccBoundsCenter=capsule.bounds.center,ccBoundsSize=capsule.bounds.size;
                capsule.enabled=false;var control=actor.AddComponent<CapsuleCollider>();control.center=capsule.center;control.height=capsule.height;control.radius=capsule.radius;
                Physics.SyncTransforms();physics.Simulate(.01f);Query("ordinary capsule control",control,scattered,40);
                control.enabled=false;capsule.enabled=true;
                var node=new GameObject("S5 query-only body"){layer=2};node.transform.SetParent(actor.transform,false);
                var query=node.AddComponent<CapsuleCollider>();query.isTrigger=true;query.radius=capsule.radius;query.height=capsule.height;query.center=capsule.center;
                Physics.SyncTransforms();physics.Simulate(.01f);
                Query("query-only head",query,scattered,40,1<<2,QueryTriggerInteraction.Collide);
                Query("world ray ignores query body",null,scattered,40);
                Vector3 chest=actor.transform.position+Vector3.up*1.2f;
                Query("query-only torso",query,chest-origin,40,1<<2,QueryTriggerInteraction.Collide);
                Vector3 miss=actor.transform.position+Vector3.up*1.68f+Vector3.forward;
                Query("query-only near miss",null,miss-origin,12,1<<2,QueryTriggerInteraction.Collide);
                var other=SceneManager.CreateScene("S5 separate query room",new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                bool crossRoom=other.GetPhysicsScene().Raycast(origin,scattered,out _,40,1<<2,QueryTriggerInteraction.Collide);SceneManager.UnloadSceneAsync(other);
                bool bodyControls=rows.OfType<JObject>().Where(r=>((string)r["case"]).StartsWith("query-only",StringComparison.Ordinal)||((string)r["case"])=="world ray ignores query body").All(r=>(bool)r["hitExpected"])&&!crossRoom;
                var result=new JObject{["status"]="ACTUAL_ISOLATED_PLAY_MODE_COLLIDER_DIAGNOSTIC_NOT_NATIVE_HIT_PROOF",["isPlaying"]=Application.isPlaying,["sceneIsolated"]=physics!=Physics.defaultPhysicsScene,
                    ["prefab"]=SessionState.GetString(Flag+".prefab",""),["height"]=capsule.height,["radius"]=capsule.radius,["layer"]=actor.layer,
                    ["priorDetectCollisions"]=priorDetection,["directColliderRay"]=direct,["defaultSceneHitController"]=inDefault&&defaultHit.collider==capsule,
                    ["controllerBoundsCenter"]=JObject.FromObject(new{x=ccBoundsCenter.x,y=ccBoundsCenter.y,z=ccBoundsCenter.z}),["controllerBoundsSize"]=JObject.FromObject(new{x=ccBoundsSize.x,y=ccBoundsSize.y,z=ccBoundsSize.z}),
                    ["playerQueryControlsPass"]=bodyControls,["crossRoomHit"]=crossRoom,["queries"]=rows,["authoredAssetsChanged"]=false,["savedDataAccessed"]=false,["networkStarted"]=false};
                Directory.CreateDirectory(Path.GetDirectoryName(output));using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write))using(var w=new StreamWriter(f))w.Write(result.ToString());
                Debug.Log("S5_PLAYER_SHOT_PLAY_DIAGNOSTIC_WRITTEN");code=0;
            }
            catch(Exception e){Debug.LogException(e);}
            finally
            {
                if(scene.IsValid())SceneManager.UnloadSceneAsync(scene);
                SessionState.SetInt(Flag+".exit",code);SessionState.SetBool(Flag+".done",true);EditorApplication.isPlaying=false;
            }
        }
    }
}
