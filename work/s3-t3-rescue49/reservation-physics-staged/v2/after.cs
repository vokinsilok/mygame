using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // Explicit Editor-only regression of production methods; never Boot/network/PlayMode.
    public static class S3ReservationPhysicsRegression
    {
        const string Repository="/Users/vokinsilok/DevGame",Project=Repository+"/apps/unity/DevGame";
        const string Calendar="Assets/DevGame/S1/Server/S3CalendarServer.cs";
        const string Fixture="Assets/DevGame/S1/Editor/S3ReservationPhysicsRegression.cs";
        const string Candidate="da008b173df1c047f9820bb58f587c1127bca3f0168f9c290fe5aa24eb5ed311";
        const string EditorDestroy="Destroy may not be called from edit mode";
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);}
        static object Field(object value,string name)=>value.GetType().GetField(name,Fields).GetValue(value);
        static void Set(object value,string name,object data)=>value.GetType().GetField(name,Fields).SetValue(value,data);
        static object V(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static Dictionary<string,string> Hashes()=>new[]{S2Builder.ScenePath,S3Builder.ScenePath,S3ApprovedVisualBuilder.ScenePath}
            .SelectMany(p=>new[]{p,p+".meta"}).Concat(new[]{Calendar,Fixture,Fixture+".meta"}).ToDictionary(p=>p,p=>Hash(Path.Combine(Project,p)),StringComparer.Ordinal);
        public static void Run()
        {
            Need(Environment.GetEnvironmentVariable("DEVGAME_S3_RESERVATION_QA")=="1"&&Application.isBatchMode
                 &&!EditorApplication.isPlayingOrWillChangePlaymode&&Path.GetFullPath(Application.dataPath)==Project+"/Assets","EXPLICIT_ROOT_EDITOR_QA_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"DIRTY_SCENE_REJECTED");
            var setup=EditorSceneManager.GetSceneManagerSetup();
            Need(setup.All(s=>!string.IsNullOrEmpty(s.path))||setup.Length==1&&SceneManager.GetSceneAt(0).rootCount==0,"UNSAVED_NONEMPTY_SCENE_REJECTED");
            var output=Path.GetFullPath(Environment.GetEnvironmentVariable("DEVGAME_S3_RESERVATION_QA_OUTPUT")??"");
            string parent=Path.GetDirectoryName(output),prefix=Repository+"/work/s3-t3-rescue49/reservation-physics-staged/runs/";
            Need(output.StartsWith(prefix,StringComparison.Ordinal)&&Path.GetFileName(output)=="summary.json"&&Directory.Exists(parent)
                 &&Directory.GetFileSystemEntries(parent).Length==0&&!File.Exists(output),"FRESH_ROOT_PRIVATE_OUTPUT_REQUIRED");
            for(var p=new DirectoryInfo(parent);p!=null;p=p.Parent)Need((p.Attributes&FileAttributes.ReparsePoint)==0,"OUTPUT_SYMLINK_REJECTED");
            var before=Hashes();Need(before[Calendar]==Candidate,"REVIEWED_CALENDAR_CANDIDATE_REQUIRED");
            var report=new Dictionary<string,object>{{"purpose","s3-reservation-editor-physics-regression"},{"scope","actual ReserveS3Point and reservation-only UnlockS3Work; not cold Continue/runtime/load"},
                {"before_sha256",before},{"candidate_sha256",Candidate},{"unity_version",Application.unityVersion},{"boot_called",false},{"network_spawn_invoked",false},{"cleanup_sessions_cleared_before_unlock",false}};
            Scene temporary=default;Exception failure=null;var clock=System.Diagnostics.Stopwatch.StartNew();bool inUnlock=false,logOverflow=false;
            var expectedBoundary=new List<string>();var unexpectedErrors=new List<string>();
            Application.LogCallback capture=(message,stack,kind)=>{
                if(kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
                var entries=inUnlock&&message.StartsWith(EditorDestroy,StringComparison.Ordinal)?expectedBoundary:unexpectedErrors;
                if(entries.Count<8)entries.Add(message.Substring(0,Math.Min(message.Length,1024)));else logOverflow=true;
            };
            Application.logMessageReceived+=capture;
            try
            {
                var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("DevGame.S1.Server.S1Dedicated",false)).SingleOrDefault(t=>t!=null);
                Need(type!=null,"LOADED_PRODUCTION_DEDICATED_TYPE_REQUIRED");
                var reserve=type.GetMethod("ReserveS3Point",Fields);var unlock=type.GetMethod("UnlockS3Work",Fields);
                Need(reserve!=null&&unlock!=null,"PRODUCTION_METHODS_REQUIRED");
                temporary=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var server=new GameObject("QA temporary dedicated");var dedicated=server.AddComponent(type);((Behaviour)dedicated).enabled=false;
                Need(((IDictionary)Field(dedicated,"sessions")).Count==0&&Field(dedicated,"game")==null,"DEDICATED_MUST_NOT_BOOT");
                var floor=new GameObject("QA temporary floor");floor.transform.position=Vector3.down*.5f;floor.AddComponent<BoxCollider>().size=new Vector3(20,1,20);
                var owner=new GameObject("QA temporary owner");owner.transform.position=new Vector3(0,.03f,0);var player=owner.AddComponent<S1Player>();
                var own=owner.GetComponent<CharacterController>();own.height=1.8f;own.center=Vector3.up*.9f;own.radius=.3f;own.skinWidth=.08f;own.enabled=true;
                Need(owner.GetComponent<Unity.Netcode.NetworkObject>()!=null&&!owner.GetComponent<Unity.Netcode.NetworkObject>().IsSpawned,"OWNER_UNSPAWNED_REQUIRED");
                var otherObject=new GameObject("QA temporary other");otherObject.transform.position=new Vector3(2,.03f,0);
                var other=otherObject.AddComponent<CharacterController>();other.height=1.8f;other.center=Vector3.up*.9f;other.radius=.3f;other.skinWidth=.08f;
                var work=Activator.CreateInstance(type.GetNestedType("S3Work",BindingFlags.NonPublic),true);Guid id=Guid.NewGuid();
                Set(work,"Actor",id);Set(work,"Now",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                ((IDictionary)Field(work,"Characters")).Add(id,ExpeditionState.Create(id,0,.03f,0));
                var session=Activator.CreateInstance(type.GetNestedType("Session",BindingFlags.NonPublic),true);Set(session,"Character",id);Set(session,"Player",player);
                var workSessions=(IList)Field(work,"Sessions");workSessions.Add(session);Physics.SyncTransforms();
                var result=reserve.Invoke(dedicated,new object[]{work,id,new S3StoragePoint{X=0,Y=.03f,Z=0},false});
                var reservations=(IList)Field(work,"Reservations");Need(result!=null&&reservations.Count==1,"ACTUAL_RESERVATION_REQUIRED");
                var capsule=((GameObject)reservations[0]).GetComponent<CapsuleCollider>();
                Need(capsule!=null&&capsule.enabled&&!capsule.isTrigger&&capsule.gameObject.layer==0,"ENABLED_DEFAULT_RESERVATION_REQUIRED");
                Need(Physics.GetIgnoreCollision(capsule,own)&&!Physics.GetIgnoreCollision(capsule,other),"ONLY_OWNER_PAIR_IGNORED");
                Vector3 initial=owner.transform.position;own.Move(Vector3.down*.01f);Physics.SyncTransforms();
                Need(Vector2.Distance(new Vector2(initial.x,initial.z),new Vector2(owner.transform.position.x,owner.transform.position.z))<=.01f,"OWNER_RESERVATION_SELF_PUSH");
                report["owner_before"]=V(initial);report["owner_after_gravity_move"]=V(owner.transform.position);
                own.enabled=false;Physics.SyncTransforms();
                Func<Collider[]> query=()=>Physics.OverlapCapsule(Vector3.up*.4f,Vector3.up*1.5f,.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Need(query().Contains(capsule),"RESERVATION_MUST_REMAIN_QUERY_VISIBLE_WITH_OWNER_DISABLED");
                other.Move(Vector3.left*2);Physics.SyncTransforms();
                Need(other.transform.position.x>.5f&&other.transform.position.x<1.9f&&Math.Abs(other.transform.position.z)<.01f,"OTHER_MUST_BE_BLOCKED");
                report["other_blocked"]=V(other.transform.position);workSessions.Clear();report["cleanup_sessions_cleared_before_unlock"]=true;
                try{inUnlock=true;unlock.Invoke(dedicated,new[]{work});}
                catch(TargetInvocationException e) when(e.InnerException!=null&&e.InnerException.Message.StartsWith(EditorDestroy,StringComparison.Ordinal)&&capsule!=null&&!capsule.enabled)
                {expectedBoundary.Add("Reflection exception after disable: "+e.InnerException.Message.Substring(0,Math.Min(e.InnerException.Message.Length,1024)));}
                finally{inUnlock=false;}
                Physics.SyncTransforms();
                Need(!capsule.enabled&&!query().Contains(capsule),"REAL_UNLOCK_MUST_DISABLE_AND_REMOVE_FROM_QUERY");
                other.Move(Vector3.left*2);Physics.SyncTransforms();Need(other.transform.position.x<-.5f,"OTHER_MUST_CROSS_AFTER_UNLOCK");
                report["other_after_unlock"]=V(other.transform.position);report["loaded_server_assembly"]=type.Assembly.FullName;
                report["checks"]=new[]{"owner pair only","owner gravity move XZ stable","default query sees reservation","other blocked","production Unlock disables/query cleanup","other crosses after cleanup"};
                report["status"]="SCOPED_PHYSICS_PASS_RUNTIME_DESTROY_UNVERIFIED";
            }
            catch(Exception e){failure=e is TargetInvocationException&&e.InnerException!=null?e.InnerException:e;}
            finally
            {
                try
                {
                    if(temporary.IsValid()&&temporary.isLoaded)foreach(var go in temporary.GetRootGameObjects())UnityEngine.Object.DestroyImmediate(go);
                    if(setup.Length==0||(setup.Length==1&&string.IsNullOrEmpty(setup[0].path)))EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                    else EditorSceneManager.RestoreSceneManagerSetup(setup);
                    Need(!temporary.IsValid()||!temporary.isLoaded,"TEMPORARY_SCENE_NOT_CLOSED");report["temporary_scene_closed"]=true;
                    for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"RESTORED_SCENE_DIRTY");
                }catch(Exception e){failure=failure??e;}
                try{var after=Hashes();report["after_sha256"]=after;Need(before.All(p=>after[p.Key]==p.Value)&&after[Calendar]==Candidate,"PROTECTED_SOURCE_CHANGED");}
                catch(Exception e){failure=failure??e;}
                Application.logMessageReceived-=capture;
                report["expected_editor_boundary"]=expectedBoundary;report["unexpected_editor_errors"]=unexpectedErrors;report["editor_log_overflow"]=logOverflow;
                report["runtime_destroy_verified"]=false;
                if(logOverflow||unexpectedErrors.Count>0)failure=failure??new InvalidOperationException("UNEXPECTED_OR_OVERFLOW_EDITOR_ERRORS");
                report["elapsed_seconds"]=clock.Elapsed.TotalSeconds;
                if(failure!=null){report["status"]="FAILED";report["failure"]=failure.GetType().Name+":"+failure.Message;}
                byte[] bytes=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(report,Formatting.Indented));Need(bytes.Length<=65536,"PRIVATE_OUTPUT_64K_CAP");
                using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes,0,bytes.Length);
            }
            if(failure!=null)throw new InvalidOperationException("RESERVATION_PHYSICS_FAILED",failure);
            Debug.Log("S3_RESERVATION_PHYSICS_EDITOR_ONLY "+output);
        }
    }
}
