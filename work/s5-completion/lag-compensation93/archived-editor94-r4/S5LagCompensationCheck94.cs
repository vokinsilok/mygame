using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DevGame.S1;
using DevGame.S1.Server;
using DevGame.Prototype.Core;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.QA
{
    [InitializeOnLoad]
    public static class S5LagCompensationCheck94
    {
        const string Key="DevGame.S5.Lag94";
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly JArray checks=new JArray();
        static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s5-completion/lag-compensation93/actual-play94-r4.json"));
        static S5LagCompensationCheck94(){EditorApplication.playModeStateChanged+=Changed;}
        static object Get(object value,string field)=>value.GetType().GetField(field,Instance).GetValue(value);
        static void Set(object value,string field,object data)=>value.GetType().GetField(field,Instance).SetValue(value,data);
        static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Instance).Invoke(value,args);
        static void Check(string name,bool passed){checks.Add(new JObject{["case"]=name,["passed"]=passed});if(!passed)throw new InvalidOperationException("S5_LAG94_"+name);}
        public static void Run()
        {
            if(!Application.isBatchMode||EditorApplication.isPlayingOrWillChangePlaymode||File.Exists(Output)||Array.IndexOf(Environment.GetCommandLineArgs(),"--s5-lag-compensation-qa")<0)throw new InvalidOperationException("S5_LAG94_EXPLICIT_BATCH_ONLY");
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity",OpenSceneMode.Single);
            var authored=UnityEngine.Object.FindFirstObjectByType<S1Game>();if(authored==null||authored.playerPrefab==null)throw new InvalidOperationException("S5_LAG94_AUTHORED_PREFAB_REQUIRED");
            SessionState.SetString(Key+".prefab",AssetDatabase.GetAssetPath(authored.playerPrefab));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetInt(Key,1);EditorApplication.EnterPlaymode();
        }
        static S5BallisticPose Pose(double at,float x,string space="surface",int restore=0,bool protect=false)
            =>new S5BallisticPose{At=at,Position=new Vector3(x,0,1000),Rotation=Quaternion.identity,Scale=Vector3.one,Center=new Vector3(0,.9f,0),Radius=.3f,Height=1.8f,Space=space,RestoreFrame=restore,Protected=protect};
        static void Policy()
        {
            Check("zero_transport_and_processing",S5BallisticHistory.RewindSeconds(0,1,1)==0);
            Check("transport_plus_processing",Math.Abs(S5BallisticHistory.RewindSeconds(200,1,1.02)-.12)<1e-8);
            Check("hard_150ms_cap",S5BallisticHistory.RewindSeconds(ulong.MaxValue,1,1000)==.15);
            Check("invalid_server_clock_fails_closed",S5BallisticHistory.RewindSeconds(20,double.NaN,1)==0&&S5BallisticHistory.RewindSeconds(20,2,1)==0);
            var history=new S5BallisticHistory();history.Record(Pose(10,0));history.Record(Pose(10.05,.5f));history.Record(Pose(10.10,1));
            Check("interpolated_position",history.TrySample(10.025,10.10,out var p)&&Math.Abs(p.Position.x-.25f)<1e-5);
            Check("no_extrapolation_or_future",!history.TrySample(9.99,10.1,out _)&&!history.TrySample(10.11,10.1,out _));
            Check("out_of_window_rejected",!history.TrySample(10,10.2,out _));
            history.Record(Pose(10.3,1));Check("hitch_clears_history",history.Count==1&&!history.TrySample(10.25,10.3,out _));
            history.Record(Pose(10.35,1,"bunker"));Check("room_change_clears_history",history.Count==1);
            history.Record(Pose(10.4,1,"bunker",1));Check("restore_clears_history",history.Count==1);
            history.Record(Pose(10.45,100,"bunker",1));Check("teleport_clears_history",history.Count==1);
            history.Clear();for(int i=0;i<1000;i++)history.Record(Pose(20+i*.001,i*.001f));
            Check("high_rate_ring_keeps_window_with_bounded_capacity",history.Count==S5BallisticHistory.Capacity&&history.TrySample(20.9,20.999,out _));
            history.Clear();history.Record(Pose(30,0,protect:true));history.Record(Pose(30.05,.1f));
            Check("historical_protection_conservative",history.TrySample(30.025,30.05,out p)&&p.Protected);
        }
        static async void Changed(PlayModeStateChange state)
        {
            int stage=SessionState.GetInt(Key,0);if(stage==0)return;
            if(state==PlayModeStateChange.EnteredPlayMode&&stage==1)
            {
                GameObject managerNode=null,serverNode=null,targetNode=null;NetworkManager manager=null;Scene isolated=default;
                try
                {
                    Policy();Check("no_existing_game_or_network",NetworkManager.Singleton==null&&UnityEngine.Object.FindFirstObjectByType<S1Game>()==null);
                    managerNode=new GameObject("Owned lag94 loopback server");manager=managerNode.AddComponent<NetworkManager>();var transport=managerNode.AddComponent<UnityTransport>();
                    transport.SetConnectionData("127.0.0.1",0,"127.0.0.1");manager.NetworkConfig=new NetworkConfig();manager.NetworkConfig.NetworkTransport=transport;manager.NetworkConfig.EnableSceneManagement=false;manager.NetworkConfig.ConnectionApproval=false;
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key+".prefab",""));manager.AddNetworkPrefab(prefab);Check("real_loopback_server_started",manager.StartServer());await System.Threading.Tasks.Task.Delay(250);
                    serverNode=new GameObject("Owned lag94 disabled dedicated fixture");var server=serverNode.AddComponent<S1Dedicated>();server.enabled=false;
                    targetNode=UnityEngine.Object.Instantiate(prefab);targetNode.name="Owned lag94 authored target";targetNode.transform.position=new Vector3(1001,0,1000);var network=targetNode.GetComponent<NetworkObject>();var avatar=targetNode.GetComponent<PrototypeAvatar>();var player=targetNode.GetComponent<S1Player>();
                    var controller=targetNode.GetComponent<CharacterController>();controller.height=1.8f;controller.radius=.3f;controller.center=new Vector3(0,.9f,0);network.Spawn();Check("authored_player_really_spawned",network.IsSpawned&&player.IsSpawned);avatar.enabled=false;controller.enabled=true;Physics.SyncTransforms();
                    var stateValue=new ExpeditionState{CharacterId=Guid.NewGuid(),BodyId=Guid.NewGuid()};stateValue.Vitals.Life=S2LifeState.Conscious;
                    var session=Activator.CreateInstance(typeof(S1Dedicated).GetNestedType("Session",BindingFlags.NonPublic),true);Set(session,"Character",stateValue.CharacterId);Set(session,"State",stateValue);Set(session,"Player",player);
                    var sessions=(IDictionary)Get(server,"sessions");sessions.Add((ulong)0,session);
                    void Sync(){Set(server,"s5PlayerQueryFrame",-1);Call(server,"SyncS5PlayerQueries");}
                    Sync();var bindings=(IDictionary)Get(server,"s5PlayerQueries");var binding=bindings[session];var shape=(CapsuleCollider)Get(binding,"Shape");var history=(S5BallisticHistory)Get(binding,"History");
                    double now=Time.realtimeSinceStartupAsDouble;history.Clear();for(int i=0;i<4;i++)history.Record(Pose(now-.15+i*.05,999.5f+i*.5f,restore:avatar.RestoreDiagnostics.snapshotFrame));
                    object Round(double delay,float x){var r=Activator.CreateInstance(typeof(S1Dedicated).GetNestedType("Round",BindingFlags.NonPublic),true);Set(r,"Space","surface");Set(r,"PlayerRewindSeconds",delay);Set(r,"Position",new Vector3(x,1.7f,990));return r;}
                    void FillHistory(){double clock=Time.realtimeSinceStartupAsDouble;history.Clear();for(int i=0;i<4;i++)history.Record(Pose(clock-.15+i*.05,999.5f+i*.5f,restore:avatar.RestoreDiagnostics.snapshotFrame));}
                    RaycastHit[] Query(object round){if(ReferenceEquals(bindings[session],binding))FillHistory();return (RaycastHit[])Call(server,"S4ProjectileQuery",round,(Vector3)Get(round,"Position"),Vector3.forward,20f);}
                    Check("current_pose_misses_historical_ray",!Query(Round(0,1000)).Any(h=>h.collider==shape));
                    var historicalRound=Round(.1,1000);var hit=Query(historicalRound).FirstOrDefault(h=>h.collider==shape);Check("actual_physx_historical_capsule_hit",hit.collider==shape);
                    object[] partArgs={historicalRound,hit,session,default(S2BodyPart),false};bool sampled=(bool)typeof(S1Dedicated).GetMethod("S5HistoricalPlayerPart",Instance).Invoke(server,partArgs);
                    Check("historical_head_part_uses_historical_matrix",sampled&&(S2BodyPart)partArgs[3]==S2BodyPart.Head);
                    Check("player_controller_and_proxy_restored",targetNode.transform.position==new Vector3(1001,0,1000)&&shape.transform.localPosition==Vector3.zero&&shape.height==controller.height&&shape.radius==controller.radius&&shape.center==controller.center);
                    Check("current_pose_has_positive_control",Query(Round(0,1001)).Any(h=>h.collider==shape));
                    Check("no_current_only_second_chance",!Query(Round(.1,1001)).Any(h=>h.collider==shape));
                    var selfPast=Round(.1,1000);Set(selfPast,"Shooter",stateValue.CharacterId);Check("shooter_is_not_rewound_into_own_bullet",!Query(selfPast).Any(h=>h.collider==shape));
                    var selfCurrent=Round(.1,1001);Set(selfCurrent,"Shooter",stateValue.CharacterId);Check("shooter_current_collision_semantics_kept",Query(selfCurrent).Any(h=>h.collider==shape));
                    var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=new Vector3(1000,1.7f,995);wall.transform.localScale=new Vector3(1,1,.1f);Physics.SyncTransforms();
                    FillHistory();var wallRound=Round(.1,1000);object[] wallArgs={wallRound,Vector3.forward,20f,default(RaycastHit)};
                    bool wallHit=(bool)typeof(S1Dedicated).GetMethod("RaycastS4Projectile",Instance).Invoke(server,wallArgs);Check("current_static_wall_wins_over_history",wallHit&&((RaycastHit)wallArgs[3]).collider==wall.GetComponent<Collider>());UnityEngine.Object.DestroyImmediate(wall);Physics.SyncTransforms();
                    FillHistory();var restoreRound=Round(.1,1000);try{Call(server,"BeginS5PlayerRewind",restoreRound,new Vector3(1000,1.7f,990),Vector3.forward,20f);throw new IOException("owned test unwind");}catch(IOException){}finally{Call(server,"EndS5PlayerRewind");}
                    Check("exception_unwind_restores_proxy",shape.transform.localPosition==Vector3.zero&&targetNode.transform.position==new Vector3(1001,0,1000));
                    stateValue.BodyId=Guid.NewGuid();Sync();var replacementBinding=bindings[session];var replacement=(CapsuleCollider)Get(replacementBinding,"Shape");
                    Check("new_body_has_no_old_proxy_or_history",replacement!=shape&&((S5BallisticHistory)Get(replacementBinding,"History")).Count==1&&!Query(Round(.1,1000)).Any(h=>h.collider==replacement));
                    stateValue.Vitals.Life=S2LifeState.Dead;Sync();Check("dead_body_query_retired",bindings.Count==0);stateValue.Vitals.Life=S2LifeState.Conscious;Sync();
                    avatar.VehicleSeated.Value=true;Sync();Check("seated_body_query_retired",bindings.Count==0);avatar.VehicleSeated.Value=false;Sync();
                    isolated=SceneManager.CreateScene("Owned lag94 other physics",new CreateSceneParameters(LocalPhysicsMode.Physics3D));SceneManager.MoveGameObjectToScene(targetNode,isolated);Sync();
                    Check("other_physics_space_has_no_surface_hit",Query(Round(.1,1001)).All(h=>h.collider.GetComponentInParent<S1Player>()!=player)&&((S5BallisticHistory)Get(bindings[session],"History")).Count==0);
                    Check("no_store_or_game_boot",Get(server,"store")==null&&Get(server,"game")==null&&UnityEngine.Object.FindFirstObjectByType<S1Game>()==null);
                    sessions.Clear();File.WriteAllText(Output,new JObject{["status"]="ACTUAL_ISOLATED_EDITOR_PLAY_HISTORY_PHYSX_AND_IDENTITY_CONTROLS_PASS_NOT_NATIVE_LATENCY_PROOF",["checks"]=checks,["actualServerOwnedSpawnedTarget"]=true,["loopbackEphemeralServer"]=true,["persistentSeedOrGameDataAccessed"]=false,["naturalTransportLatencyProven"]=false}.ToString());SessionState.SetInt(Key,2);
                }
                catch(Exception e){Debug.LogException(e);File.WriteAllText(Output,new JObject{["status"]="FAILED",["error"]=e.ToString(),["checks"]=checks}.ToString());SessionState.SetInt(Key,3);}
                finally
                {
                    if(manager!=null)manager.Shutdown();if(targetNode!=null)UnityEngine.Object.DestroyImmediate(targetNode);if(serverNode!=null)UnityEngine.Object.DestroyImmediate(serverNode);if(managerNode!=null)UnityEngine.Object.DestroyImmediate(managerNode);if(isolated.IsValid())SceneManager.UnloadSceneAsync(isolated);
                    EditorApplication.ExitPlaymode();
                }
            }
            else if(state==PlayModeStateChange.EnteredEditMode&&stage>=2){SessionState.EraseInt(Key);EditorApplication.Exit(stage==2?0:1);}
        }
    }
}
