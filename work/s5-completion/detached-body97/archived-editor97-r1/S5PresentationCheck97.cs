using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DevGame.S1;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using DevGame.S2.Content;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.QA
{
    [InitializeOnLoad]
    public static class S5PresentationCheck97
    {
        const string Key="DevGame.S5.Visual97";
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly JArray checks=new JArray();
        static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s5-completion/detached-body97/actual-presentation97-r1.json"));
        static S5PresentationCheck97(){EditorApplication.playModeStateChanged+=Changed;}
        static void Check(string name,bool passed){checks.Add(new JObject{["case"]=name,["passed"]=passed});if(!passed)throw new InvalidOperationException("S5_VISUAL97_"+name);}
        static void Field(object target,string name,object value)=>target.GetType().GetField(name,Instance).SetValue(target,value);
        static void Tick(RemoteCharacterPresentation visual)=>typeof(RemoteCharacterPresentation).GetMethod("LateUpdate",Instance).Invoke(visual,null);
        public static void Run()
        {
            if(Application.isBatchMode||EditorApplication.isPlayingOrWillChangePlaymode||File.Exists(Output)||!Environment.GetCommandLineArgs().Contains("--s5-presentation-qa"))throw new InvalidOperationException("S5_VISUAL97_EXPLICIT_GRAPHICAL_EDITOR_ONLY");
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity",OpenSceneMode.Single);
            var authored=UnityEngine.Object.FindFirstObjectByType<S1Game>();
            if(authored==null||authored.playerPrefab==null)throw new InvalidOperationException("S5_VISUAL97_AUTHORED_PREFAB_REQUIRED");
            SessionState.SetString(Key+".prefab",AssetDatabase.GetAssetPath(authored.playerPrefab));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);SessionState.SetInt(Key,1);EditorApplication.EnterPlaymode();
        }
        static async void Changed(PlayModeStateChange state)
        {
            int stage=SessionState.GetInt(Key,0);if(stage==0)return;
            if(state==PlayModeStateChange.EnteredPlayMode&&stage==1)
            {
                GameObject managerNode=null,targetNode=null;NetworkManager manager=null;
                try
                {
                    Check("empty_play_scene_no_game_or_existing_network",NetworkManager.Singleton==null&&UnityEngine.Object.FindFirstObjectByType<S1Game>()==null);
                    managerNode=new GameObject("Owned visual95 ephemeral host");manager=managerNode.AddComponent<NetworkManager>();var transport=managerNode.AddComponent<UnityTransport>();
                    transport.SetConnectionData("127.0.0.1",0,"127.0.0.1");manager.NetworkConfig=new NetworkConfig();manager.NetworkConfig.NetworkTransport=transport;manager.NetworkConfig.EnableSceneManagement=false;manager.NetworkConfig.ConnectionApproval=false;
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key+".prefab",""));manager.AddNetworkPrefab(prefab);
                    Check("real_ephemeral_host_started",manager.StartHost());await Task.Delay(250);
                    targetNode=UnityEngine.Object.Instantiate(prefab);targetNode.name="Owned visual95 isolated authored replica";targetNode.transform.position=new Vector3(1000,0,1000);
                    var network=targetNode.GetComponent<NetworkObject>();var avatar=targetNode.GetComponent<PrototypeAvatar>();var player=targetNode.GetComponent<S1Player>();var visual=targetNode.GetComponent<RemoteCharacterPresentation>();
                    // This isolated presentation fixture owns no admission, account, persistence or game.
                    // Non-local owner17 exercises NGO's actual remote-role rendering gate on this host.
                    network.SpawnWithOwnership(17);avatar.enabled=false;player.enabled=false;visual.enabled=false;
                    avatar.Ready.Value=true;avatar.Health.Value=100;visual.VisibleClothingFlags=28;
                    Check("real_spawned_client_non_owner_role",avatar.IsSpawned&&avatar.IsClient&&!avatar.IsOwner&&player.Game==null);
                    Check("S1_spawn_enables_saved_physical_body_projection",visual.KeepPhysicalBodyVisible);
                    Check("active_profile_is_continuous_forward_with_real_model",visual.profile!=null&&visual.profile.forwardPose==null&&visual.profile.continuousForwardBlend&&visual.profile.modelPrefab!=null);
                    Tick(visual);Check("initial_visual_created",visual.VisualCreated);
                    Check("actual_cosmetic_head_applied",S2AvatarCosmetics.TryApplyToAvatar(targetNode,0,0,0));
                    var cosmetics=targetNode.GetComponent<S2AvatarCosmetics>();var headBefore=(GameObject)typeof(S2AvatarCosmetics).GetField("headRoot",Instance).GetValue(cosmetics);
                    Renderer[] Named()=>targetNode.GetComponentsInChildren<Renderer>(true).Where(r=>new[]{"MeshyJacket","MeshyTrousers","MeshyBoots","BaseTorso","BasePants","BaseBoots"}.Contains(r.name)).ToArray();
                    bool Clothed()=>Named().Length==6&&Named().Where(r=>r.name.StartsWith("Meshy",StringComparison.Ordinal)).All(r=>r.enabled&&r.gameObject.activeInHierarchy)&&Named().Where(r=>r.name.StartsWith("Base",StringComparison.Ordinal)).All(r=>!r.enabled);
                    // A lateral correction is outside the accepted forward animation coverage.
                    // It must not remove the living body while the later cosmetic head survives.
                    Field(visual,"sampled",true);Field(visual,"previous",targetNode.transform.position);Field(visual,"velocity",Vector3.right*3);
                    Tick(visual);
                    Check("unsupported_coverage_remains_explicit",visual.Mode==PresentationMode.Unsupported&&visual.HoldingUnsupportedPose);
                    Check("all_three_equipped_meshes_visible_during_unsupported_sample",Clothed());
                    Check("cosmetic_head_and_body_exist_together",targetNode.GetComponent<S2AvatarCosmetics>().LastApplySucceeded&&Named().Any(r=>r.enabled));
                    Check("presentation_never_moves_authoritative_root",targetNode.transform.position==new Vector3(1000,0,1000)&&!targetNode.GetComponent<CharacterController>().enabled);
                    Field(visual,"sampled",true);Field(visual,"previous",targetNode.transform.position);Field(visual,"velocity",Vector3.zero);Tick(visual);
                    Check("valid_idle_resumes_animation_and_clothing",visual.Mode!=PresentationMode.Unsupported&&!visual.HoldingUnsupportedPose&&Clothed());
                    avatar.Ready.Value=false;Tick(visual);await Task.Delay(80);
                    Check("saved_physical_body_stays_visible_without_input_ready",visual.VisualCreated&&Clothed()&&visual.Mode!=PresentationMode.Hidden);
                    Check("display_does_not_grant_ready_or_server_input_authority",!avatar.Ready.Value&&!avatar.HasServerAuthority());
                    Check("not_ready_keeps_exact_applied_cosmetic_head",headBefore!=null&&headBefore.activeInHierarchy&&headBefore==(GameObject)typeof(S2AvatarCosmetics).GetField("headRoot",Instance).GetValue(cosmetics)&&cosmetics.LastApplySucceeded);
                    visual.KeepPhysicalBodyVisible=false;Tick(visual);await Task.Delay(80);
                    Check("legacy_prototype_not_ready_still_hides_complete_visual",visual.VisualCreated&&headBefore!=null&&!headBefore.activeInHierarchy&&!targetNode.GetComponentsInChildren<Renderer>().Any(r=>r.enabled));
                    visual.KeepPhysicalBodyVisible=true;Tick(visual);
                    Check("physical_body_projection_restores_same_cosmetic_head_without_ready",!avatar.Ready.Value&&visual.VisualCreated&&Clothed()&&headBefore!=null&&headBefore.activeInHierarchy&&headBefore==(GameObject)typeof(S2AvatarCosmetics).GetField("headRoot",Instance).GetValue(cosmetics));
                    avatar.Ready.Value=true;Tick(visual);Check("ready_resumes_body_normally",visual.VisualCreated&&Clothed());
                    player.Life.Value=(int)S2LifeState.Dead;Tick(visual);await Task.Delay(80);
                    Check("actual_dead_projection_still_suppresses_complete_visual",visual.SuppressVisuals&&!visual.VisualCreated&&!targetNode.GetComponentsInChildren<Renderer>().Any(r=>r.enabled));
                    player.Life.Value=(int)S2LifeState.Conscious;Tick(visual);Check("living_projection_restores_body",!visual.SuppressVisuals&&visual.VisualCreated&&Clothed());
                    avatar.Health.Value=0;Tick(visual);await Task.Delay(80);Check("zero_health_hides_complete_visual",!visual.VisualCreated&&!targetNode.GetComponentsInChildren<Renderer>().Any(r=>r.enabled));
                    avatar.Health.Value=100;Tick(visual);network.ChangeOwnership(NetworkManager.ServerClientId);Tick(visual);await Task.Delay(80);
                    Check("owner_role_still_hides_third_person_visual",avatar.IsOwner&&!visual.VisualCreated);
                    Check("no_game_or_store_booted",UnityEngine.Object.FindFirstObjectByType<S1Game>()==null&&UnityEngine.Object.FindFirstObjectByType<DevGame.S1.Server.S1Dedicated>()==null&&player.Game==null);
                    File.WriteAllText(Output,new JObject{["status"]="ACTUAL_ISOLATED_GRAPHICAL_PLAY_S1_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_ROLE_DEATH_GATES_PASS",["checks"]=checks,["actualNGOHostAndAuthoredReplica"]=true,["nonLocalOwnerId"]=17,["realSecondClientOrNativeBuildProof"]=false,["savedGameOrDatabaseAccessed"]=false,["fullMovementAnimationCoverage"]=false}.ToString());SessionState.SetInt(Key,2);
                }
                catch(Exception error){Debug.LogException(error);File.WriteAllText(Output,new JObject{["status"]="FAILED",["error"]=error.ToString(),["checks"]=checks}.ToString());SessionState.SetInt(Key,3);}
                finally
                {
                    if(manager!=null){manager.Shutdown();await Task.Delay(250);}if(targetNode!=null)UnityEngine.Object.DestroyImmediate(targetNode);if(managerNode!=null)UnityEngine.Object.DestroyImmediate(managerNode);EditorApplication.ExitPlaymode();
                }
            }
            else if(state==PlayModeStateChange.EnteredEditMode&&stage>=2){SessionState.EraseInt(Key);EditorApplication.Exit(stage==2?0:1);}
        }
    }
}
