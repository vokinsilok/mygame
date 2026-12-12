using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DevGame.Prototype.Core;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Editor
{
    // STAGED ONLY. Actual production restore physics; no Boot/network/store or fake Ready.
    // The inline CommitS3Work predicate and SetServerState require the separate runtime route.
    public static class S3ArrivalRestorePhysicsRegression
    {
        const string Repository="/Users/vokinsilok/DevGame",Project=Repository+"/apps/unity/DevGame";
        const string Product="apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs";
        const string AvatarSource="packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs";
        const string Locomotion="packages/com.devgame.prototype/Runtime/Core/PrototypeAvatarLocomotion.cs";
        const string Capsule="packages/com.devgame.prototype/Runtime/Core/CapsulePoseRestore.cs";
        const string Fixture="work/s3-t3-load/arrival-restore-fix-staged/S3ArrivalRestorePhysicsRegression.cs";
        const string Candidate="519ba61b7092045e15e503248aff866c53c6f0d76b7d1387fe46365f8450bb17",CapsulePin="9a824db61f6d02b3955fe26cf2bfff828d19ec55c81213eb1870c73361f434f5";
        const string AvatarPin="e99993a3e5094a07c0805e99d83b67668e17041aab85f3d1f2a0b438ef740690",LocomotionPin="10b87e796204dc5f2283f6384a9151e7019c4929f2d38eb5a44320125c9bfdbb";
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static void Need(bool ok,string code){if(!ok)throw new InvalidOperationException(code);}
        static string Hash(string path){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static object V(Vector3 p)=>new{x=p.x,y=p.y,z=p.z};
        static Dictionary<string,string> Hashes()
        {
            var scenes=new[]{"apps/unity/DevGame/"+S2Builder.ScenePath,"apps/unity/DevGame/"+S3Builder.ScenePath,
                "apps/unity/DevGame/"+S3ApprovedVisualBuilder.ScenePath,"apps/unity/DevGame/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity"};
            return scenes.SelectMany(p=>new[]{p,p+".meta"}).Concat(new[]{Product,AvatarSource,Locomotion,Capsule,Fixture})
                .Distinct(StringComparer.Ordinal).ToDictionary(p=>p,p=>Hash(Path.Combine(Repository,p)),StringComparer.Ordinal);
        }
        static bool Restore(PrototypeAvatar avatar,out CapsuleRestoreSupport support)
        {
            var method=typeof(PrototypeAvatar).GetMethod("TryEnableRestoredPose",Members);
            Need(method!=null,"REAL_PRODUCTION_RESTORE_METHOD_REQUIRED");
            object[] args={default(CapsuleRestoreSupport)};
            bool ok=(bool)method.Invoke(avatar,args);support=(CapsuleRestoreSupport)args[0];return ok;
        }
        public static void Run()
        {
            Need(Environment.GetEnvironmentVariable("DEVGAME_S3_ARRIVAL_RESTORE_QA")=="1"&&Application.isBatchMode
                &&!EditorApplication.isPlayingOrWillChangePlaymode&&Path.GetFullPath(Application.dataPath)==Project+"/Assets","EXPLICIT_ROOT_EDITOR_QA_ONLY");
            for(int i=0;i<SceneManager.sceneCount;i++)Need(!SceneManager.GetSceneAt(i).isDirty,"DIRTY_SCENE_REJECTED");
            var setup=EditorSceneManager.GetSceneManagerSetup();
            Need(setup.All(s=>!string.IsNullOrEmpty(s.path))||setup.Length==1&&SceneManager.GetSceneAt(0).rootCount==0,"UNSAVED_NONEMPTY_SCENE_REJECTED");
            string output=Path.GetFullPath(Environment.GetEnvironmentVariable("DEVGAME_S3_ARRIVAL_RESTORE_QA_OUTPUT")??"");
            string parent=Path.GetDirectoryName(output),prefix=Repository+"/work/s3-t3-load/arrival-restore-fix-staged/runs/";
            Need(output.StartsWith(prefix,StringComparison.Ordinal)&&Path.GetFileName(output)=="summary.json"&&Directory.Exists(parent)
                &&Directory.GetFileSystemEntries(parent).Length==0&&!File.Exists(output),"FRESH_ROOT_OUTPUT_REQUIRED");
            for(var p=new DirectoryInfo(parent);p!=null;p=p.Parent)Need((p.Attributes&FileAttributes.ReparsePoint)==0,"OUTPUT_SYMLINK_REJECTED");
            var before=Hashes();Need(before[Product]==Candidate&&before[Capsule]==CapsulePin&&before[AvatarSource]==AvatarPin&&before[Locomotion]==LocomotionPin,"EXACT_REVIEWED_SOURCES_REQUIRED");
            var report=new Dictionary<string,object>{{"purpose","s3-arrival-restore-editor-physics-only"},{"before_sha256",before},
                {"scope","actual TryEnableRestoredPose failure/removal/retry and CharacterController.Move; not CommitS3Work/Ready/native input"},
                {"boot_called",false},{"network_spawn_invoked",false},{"store_or_saved_state_opened",false},{"production_commit_branch_tested",false},
                {"avatar_ready_transition_tested",false},{"native_input_ack_tested",false},{"manual_ready_write",false}};
            Scene temporary=default;Exception failure=null;var clock=System.Diagnostics.Stopwatch.StartNew();
            var errors=new List<string>();bool overflow=false;
            Application.LogCallback capture=(message,stack,kind)=>{
                if(kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
                if(errors.Count<8)errors.Add(message.Substring(0,Math.Min(message.Length,1024)));else overflow=true;
            };
            Application.logMessageReceived+=capture;
            try
            {
                temporary=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var floor=new GameObject("QA temporary floor");floor.transform.position=Vector3.down*.5f;
                floor.AddComponent<BoxCollider>().size=new Vector3(20,1,20);
                var body=new GameObject("QA temporary unspawned avatar");body.transform.position=new Vector3(0,.03f,0);
                var controller=body.AddComponent<CharacterController>();controller.enabled=false;
                controller.height=1.8f;controller.center=Vector3.up*.9f;controller.radius=.3f;controller.skinWidth=.08f;controller.stepOffset=.3f;
                var avatar=body.AddComponent<PrototypeAvatar>();avatar.enabled=false;
                var controllerField=typeof(PrototypeAvatar).GetField("controller",Members);
                Need(controllerField!=null,"PRODUCTION_CONTROLLER_FIELD_REQUIRED");
                if(controllerField.GetValue(avatar)==null)typeof(PrototypeAvatar).GetMethod("Awake",Members).Invoke(avatar,null);
                typeof(PrototypeAvatar).GetMethod("InitializeLocomotion",Members).Invoke(avatar,null);
                Need(body.GetComponent<Unity.Netcode.NetworkObject>()!=null&&!body.GetComponent<Unity.Netcode.NetworkObject>().IsSpawned,"UNSPAWNED_EDITOR_FIXTURE_ONLY");
                var blocker=new GameObject("QA temporary restore blocker");blocker.transform.position=new Vector3(0,.9f,0);
                blocker.AddComponent<BoxCollider>().size=Vector3.one*.2f;Physics.SyncTransforms();Vector3 initial=body.transform.position;
                Need(!Restore(avatar,out var blocked)&&blocked.Failure=="PROTO_RESTORE_COLLISION"&&!controller.enabled,"REAL_BLOCKER_MUST_REJECT_PRODUCTION_RESTORE");
                Need((body.transform.position-initial).sqrMagnitude<.000000001f,"FAILED_RESTORE_MUST_NOT_CHANGE_POSE");
                report["failure_code"]=blocked.Failure;report["pose_before"]=V(initial);
                UnityEngine.Object.DestroyImmediate(blocker);Physics.SyncTransforms();
                // No restore call: removal alone must not enable the failed controller.
                Need(!controller.enabled&&(body.transform.position-initial).sqrMagnitude<.000000001f,"NO_RETRY_CONTROL_MUST_REMAIN_DISABLED");
                report["no_retry_control_disabled"]=true;
                // Invoke the same production physics retry that a rearmed server runs later.
                // No SetServerState call or Ready write: those require a real spawned server and durable commit.
                Need(Restore(avatar,out var restored)&&controller.enabled,"REMOVAL_AND_REAL_RETRY_MUST_RESTORE_CAPSULE");
                Need((body.transform.position-initial).sqrMagnitude<.000000001f,"RESTORE_MUST_KEEP_EXACT_INPUT_POSE");
                report["restored_pose"]=V(body.transform.position);report["support"]=V(restored.Point);
                controller.Move(new Vector3(.2f,-.01f,0));Physics.SyncTransforms();
                Need(body.transform.position.x-initial.x>.15f&&Math.Abs(body.transform.position.z-initial.z)<.01f,"REAL_CONTROLLER_MOVE_AFTER_RETRY_REQUIRED");
                report["controller_move_after_retry"]=V(body.transform.position);
                report["checks"]=new[]{"actual production restore rejects temporary blocker","failed restore does not move input pose",
                    "removal without retry leaves controller disabled","actual production retry enables capsule at same pose","real CharacterController.Move succeeds"};
                report["status"]="SCOPED_PHYSICS_ONLY_PASS_FULL_COMMIT_READY_NATIVE_UNVERIFIED";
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
                try{var after=Hashes();report["after_sha256"]=after;Need(before.All(p=>after[p.Key]==p.Value),"PROTECTED_FILES_CHANGED");}
                catch(Exception e){failure=failure??e;}
                Application.logMessageReceived-=capture;
                if(overflow||errors.Count>0)failure=failure??new InvalidOperationException("UNEXPECTED_EDITOR_ERRORS");
                report["unexpected_editor_errors"]=errors;report["editor_error_overflow"]=overflow;report["elapsed_seconds"]=clock.Elapsed.TotalSeconds;
                if(failure!=null){report["status"]="FAILED";report["failure"]=failure.GetType().Name+":"+failure.Message;}
                byte[] raw=Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(report,Formatting.Indented));Need(raw.Length<=65536,"OUTPUT64K");
                using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(raw,0,raw.Length);
            }
            if(failure!=null)throw new InvalidOperationException("ARRIVAL_RESTORE_PHYSICS_FAILED",failure);
            Debug.Log("S3_ARRIVAL_RESTORE_EDITOR_PHYSICS_ONLY "+output);
        }
    }
}
