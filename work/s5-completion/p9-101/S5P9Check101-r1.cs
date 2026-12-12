using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DevGame.S1;
using DevGame.S2.Content;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.QA
{
    [InitializeOnLoad]
    public static class S5P9Check101
    {
        const string Key = "DevGame.S5.P9_101";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly JArray checks = new JArray(), frames = new JArray(), grips = new JArray();
        static string DirectoryPath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/s5-completion/p9-101"));
        static string Output => Path.Combine(DirectoryPath, "actual-p9-101-r1.json");
        static S5P9Check101() { EditorApplication.playModeStateChanged += Changed; }
        static void Check(string name, bool pass) { checks.Add(new JObject { ["case"] = name, ["passed"] = pass }); if (!pass) throw new InvalidOperationException("S5_REMOTE98_" + name); }
        static JObject V3(Vector3 v)=>new JObject { ["x"]=v.x,["y"]=v.y,["z"]=v.z };
        static void Tick(object value) => value.GetType().GetMethod("LateUpdate", Instance).Invoke(value, null);
        static Vector3 Grip(S5RemoteHeldWeapon v, string name) => v.Model.transform.TransformPoint((Vector3)typeof(S5RemoteHeldWeapon).GetField(name, Instance).GetValue(v));
        static void Capture(Camera camera, string label, Vector3 position, Vector3 target)
        {
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            var texture = new RenderTexture(1200, 900, 24); var prior = RenderTexture.active;
            var pixels = new Texture2D(1200, 900, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = texture; camera.Render(); RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); pixels.Apply();
                string path = Path.Combine(DirectoryPath, label + ".png"); File.WriteAllBytes(path, pixels.EncodeToPNG());
                frames.Add(new JObject { ["label"] = label, ["path"] = path });
            }
            finally { camera.targetTexture = null; RenderTexture.active = prior; UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(texture); }
        }
        public static void Run()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(Output) || !Environment.GetCommandLineArgs().Contains("--s5-p9-qa101")) throw new InvalidOperationException("S5_REMOTE98_EXPLICIT_GRAPHICAL_ONLY");
            EditorSceneManager.OpenScene("Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity", OpenSceneMode.Single);
            var game = UnityEngine.Object.FindFirstObjectByType<S1Game>();
            if (game?.playerPrefab == null || game.gunPrefab == null || game.m700Prefab == null) throw new InvalidOperationException("S5_REMOTE98_AUTHORED_ASSETS_REQUIRED");
            SessionState.SetString(Key + ".player", AssetDatabase.GetAssetPath(game.playerPrefab));
            SessionState.SetString(Key + ".k1", AssetDatabase.GetAssetPath(game.gunPrefab));
            SessionState.SetString(Key + ".m700", AssetDatabase.GetAssetPath(game.m700Prefab));
            SessionState.SetString(Key + ".prop", AssetDatabase.GetAssetPath(game.GetComponent<S4WorldPropContent>().Props.First().Prefab));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); SessionState.SetInt(Key, 1); EditorApplication.EnterPlaymode();
        }
        static async void Changed(PlayModeStateChange state)
        {
            int stage = SessionState.GetInt(Key, 0); if (stage == 0) return;
            if (state == PlayModeStateChange.EnteredPlayMode && stage == 1)
            {
                GameObject managerNode = null, target = null, resources = null, cameraNode = null, lightNode = null, propNode = null;
                NetworkManager manager = null;
                try
                {
                    Check("empty_isolated_scene", NetworkManager.Singleton == null && UnityEngine.Object.FindFirstObjectByType<S1Game>() == null);
                    resources = new GameObject("Inactive asset references only"); resources.SetActive(false);
                    var game = resources.AddComponent<S1Game>(); game.enabled = false;
                    game.gunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key + ".k1", ""));
                    game.m700Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key + ".m700", ""));
                    managerNode = new GameObject("Owned ephemeral visual host"); manager = managerNode.AddComponent<NetworkManager>();
                    var transport = managerNode.AddComponent<UnityTransport>(); transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
                    manager.NetworkConfig = new NetworkConfig { NetworkTransport = transport, EnableSceneManagement = false, ConnectionApproval = false };
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key + ".player", "")); manager.AddNetworkPrefab(prefab);
                    var propPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SessionState.GetString(Key + ".prop", ""));
                    manager.AddNetworkPrefab(propPrefab);
                    Check("real_ephemeral_host_started", manager.StartHost()); await Task.Delay(250);
                    target = UnityEngine.Object.Instantiate(prefab); var network = target.GetComponent<NetworkObject>();
                    var player = target.GetComponent<S1Player>(); var avatar = target.GetComponent<PrototypeAvatar>();
                    var visual = target.GetComponent<RemoteCharacterPresentation>(); network.SpawnWithOwnership(17);
                    avatar.enabled = false; player.enabled = false; visual.enabled = false; player.Game = game;
                    var projection = target.GetComponent<S5RemoteHeldWeapon>(); projection.enabled = true;
                    Check("S1_spawn_installs_remote_projection", projection != null && !player.IsOwner && player.IsClient);
                    avatar.Ready.Value = false; avatar.Health.Value = 100; visual.VisibleClothingFlags = 28;
                    Tick(visual); Check("physical_body_without_input_ready", visual.VisualCreated && !avatar.HasServerAuthority());
                    S2AvatarCosmetics.TryApplyToAvatar(target, 0, 0, 0);
                    var example = ExpeditionState.Create(Guid.NewGuid(), 0, 0, 0); var bytes = example.Encode();
                    Check("rules_select_actual_held_K1", S5PublicEquipmentRules.HeldFirearmFlags(example) == S5PublicEquipmentRules.K1InHands);
                    Check("rules_do_not_mutate_saved_bytes", bytes.SequenceEqual(example.Encode()));
                    example.Vitals.Sleeping = true; Check("sleeping_has_no_public_held_firearm", S5PublicEquipmentRules.HeldFirearmFlags(example) == 0);
                    example.Vitals.Sleeping = false; example.Vitals.Life = S2LifeState.Unconscious; Check("unconscious_has_no_public_held_firearm", S5PublicEquipmentRules.HeldFirearmFlags(example) == 0);
                    example.Vitals.Life = S2LifeState.Dead; Check("dead_has_no_public_held_firearm", S5PublicEquipmentRules.HeldFirearmFlags(example) == 0);
                    Check("invalid_combined_bits_decode_to_none", S5PublicEquipmentRules.HeldFirearmTemplate(S5PublicEquipmentRules.HeldFirearmMask | 28) == default);
                    lightNode = new GameObject("QA directional"); var light = lightNode.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.4f; lightNode.transform.rotation = Quaternion.Euler(35, -25, 0);
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = Color.gray; RenderSettings.fog = false;
                    cameraNode = new GameObject("QA render-only camera"); var camera = cameraNode.AddComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.22f, .25f, .28f); camera.fieldOfView = 38;
                    foreach (var type in new[] { S1ItemTemplate.Rifle, S1ItemTemplate.M700 })
                    {
                        player.EquipmentFlags.Value = 28 | (type == S1ItemTemplate.Rifle ? S5PublicEquipmentRules.K1InHands : S5PublicEquipmentRules.M700InHands);
                        await Task.Delay(250);
                        string label = type == S1ItemTemplate.Rifle ? "K1" : "M700";
                        Check(label + "_visible_with_ready_false", projection.Visible && projection.ShownTemplate == type && !avatar.Ready.Value);
                        var components = projection.Model.GetComponentsInChildren<Component>(true);
                        Check(label + "_render_only_no_gameplay_or_FP_arms", components.All(c => c is Transform or MeshFilter or Renderer or LODGroup) && !projection.Model.GetComponentsInChildren<Renderer>(true).Any(r => r.name.StartsWith("FP_")));
                        Check(label + "_all_bones_and_world_geometry_layer_bound", projection.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(s => s.bones.All(b => b != null && b.IsChildOf(projection.Model.transform))) && projection.Model.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == target.layer));
                        float rightError = Vector3.Distance(S2RenderClone.FindBone(target.transform, "jnt_r_hand").position, Grip(projection, "rightGrip"));
                        float leftError = Vector3.Distance(S2RenderClone.FindBone(target.transform, "jnt_l_hand").position, Grip(projection, "leftGrip"));
                        JObject V(Vector3 v) => new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
                        var bones = target.GetComponentsInChildren<Transform>().Where(t => new[] {"jnt_l_arm", "jnt_l_fore_arm", "jnt_l_hand", "jnt_r_arm", "jnt_r_fore_arm", "jnt_r_hand"}.Contains(t.name));
                        grips.Add(new JObject { ["template"] = label, ["rightErrorMetres"] = rightError, ["leftErrorMetres"] = leftError,
                            ["rightLocal"] = V((Vector3)typeof(S5RemoteHeldWeapon).GetField("rightGrip",Instance).GetValue(projection)), ["leftLocal"] = V((Vector3)typeof(S5RemoteHeldWeapon).GetField("leftGrip",Instance).GetValue(projection)), ["rightTarget"] = V(Grip(projection,"rightGrip")), ["leftTarget"] = V(Grip(projection,"leftGrip")), ["eye"] = V(avatar.ServerEyePosition),
                            ["bones"] = new JArray(bones.Select(b => new JObject { ["name"] = b.name, ["position"] = V(b.position) })) });
                        checks.Add(new JObject { ["case"] = label + "_both_hands_reach_grips", ["passed"] = rightError < .025f && leftError < .025f });
                        Capture(camera, label + "-front101-r1", new Vector3(2.6f, 1.5f, 3.2f), new Vector3(0, 1.1f, 0));
                        Capture(camera, label + "-side101-r1", new Vector3(-3.2f, 1.3f, .7f), new Vector3(0, 1.1f, .15f));
                    }
                    Check("all_grips_within_25mm", checks.All(c => (bool)c["passed"]));
                    player.EquipmentFlags.Value = 28; Tick(projection); Check("unequip_hides_weapon_immediately", !projection.Visible);
                    player.EquipmentFlags.Value = 28 | S5PublicEquipmentRules.K1InHands; Tick(projection);
                    player.Life.Value = (int)S2LifeState.Dead; Tick(visual); Tick(projection); Check("death_hides_weapon_and_body", !projection.Visible && !visual.VisualCreated);
                    player.Life.Value = (int)S2LifeState.Conscious; Tick(visual); Tick(projection); Check("living_model_rebinds_after_body_recreation", projection.Visible);
                    network.ChangeOwnership(NetworkManager.ServerClientId); Tick(visual); Tick(projection); Check("owner_does_not_get_duplicate_third_person_weapon", !projection.Visible);
                    network.Despawn(false); Tick(projection); Check("despawn_hides_weapon", !projection.Visible);
                    Check("no_authoritative_root_movement", target.transform.position == Vector3.zero);
                    Check("inactive_asset_holder_never_booted_game_or_store", !resources.activeInHierarchy && UnityEngine.Object.FindFirstObjectByType<DevGame.S1.Server.S1Dedicated>() == null && game.Network == null);
                    // Bind the inactive asset holder only to the ephemeral host; no dedicated/store exists.
                    await Task.Delay(150); // The prior role-hidden body uses deferred Unity Destroy.
                    typeof(S1Game).GetProperty("Network").SetValue(game, manager);
                    network.SpawnWithOwnership(17); avatar.Ready.Value = false;
                    player.Life.Value = (int)S2LifeState.Conscious; Tick(visual);
                    var knife = target.GetComponent<S5KnifePresentation>();
                    Check("S1_spawn_installs_knife_projection", knife != null);
                    example = ExpeditionState.Create(Guid.NewGuid(), 0, 0, 0);
                    var knifeItem = example.Items.Single(i => i.Template == S1ItemTemplate.Knife);
                    var withKnife = S2Rules.ProposeHands(S2Rules.ProposeEquip(example, knifeItem.Id, false), knifeItem.Id);
                    var originalBytes = withKnife.Encode();
                    Check("knife_public_flag_is_held_existing_template8", S5PublicEquipmentRules.HeldWeaponFlags(withKnife) == S5PublicEquipmentRules.KnifeInHands);
                    Check("mixed_firearm_knife_flags_hidden", !S5PublicEquipmentRules.HoldsKnife(S5PublicEquipmentRules.KnifeInHands | S5PublicEquipmentRules.K1InHands) && S5PublicEquipmentRules.HeldFirearmTemplate(S5PublicEquipmentRules.KnifeInHands | S5PublicEquipmentRules.K1InHands) == default);
                    player.Project(withKnife, ""); Tick(visual); Tick(knife);
                    Check("one_remote_body_after_destroy_frame", target.GetComponentsInChildren<Animator>(true).Count(a => a.gameObject.activeInHierarchy) == 1);
                    Check("remote_knife_visible_detached_ready_false", knife.Visible && !avatar.Ready.Value && !player.IsOwner);
                    var knifeComponents = knife.Model.GetComponentsInChildren<Component>(true);
                    Check("knife_render_only_no_scripts_colliders_audio_camera", knifeComponents.All(c => c is Transform or MeshFilter or Renderer or LODGroup));
                    Check("knife_lods_are_real_meshes", knife.Model.GetComponentsInChildren<MeshFilter>(true).Length == 2 && knife.Model.GetComponent<LODGroup>().GetLODs().Length == 2);
                    Capture(camera, "knife-carry-front101-r1", new Vector3(1.7f, 1.5f, 2.2f), new Vector3(.1f, 1.25f, .25f));
                    var carryPosition = knife.Model.transform.position;
                    player.ProjectMeleeAttempt(withKnife.BodyId, knifeItem.Id, 2, manager.ServerTime.Time - .195);
                    Tick(knife);
                    Check("knife_thrust_changes_pose", Vector3.Distance(carryPosition, knife.Model.transform.position) > .15f && knife.Model.transform.up.z > .85f);
                    Capture(camera, "knife-thrust-front101-r1", new Vector3(1.7f, 1.5f, 2.2f), new Vector3(.1f, 1.25f, .25f));
                    player.Project(withKnife, "");
                    Check("same_body_and_knife_keeps_attempt", player.MeleeMotion.Value.Style == 2);
                    player.Project(example, ""); Tick(knife);
                    Check("item_switch_cancels_knife_attempt_and_model", player.MeleeMotion.Value.Style == 0 && !knife.Visible);
                    player.Project(withKnife, ""); Tick(knife);
                    player.Life.Value = (int)S2LifeState.Dead; Tick(visual); Tick(knife);
                    Check("knife_hidden_after_death", !knife.Visible);
                    await Task.Delay(150);
                    player.Life.Value = (int)S2LifeState.Conscious; Tick(visual); S2AvatarCosmetics.TryApplyToAvatar(target, 0, 0, 0); Tick(knife);
                    Check("knife_rebinds_after_body_recreation", knife.Visible);
                    network.ChangeOwnership(NetworkManager.ServerClientId);
                    var viewNode = new GameObject("Owned ephemeral first person camera"); viewNode.transform.SetParent(target.transform, false); viewNode.transform.localPosition = new Vector3(0, 1.6f, 0);
                    var ownedView = viewNode.AddComponent<Camera>(); ownedView.nearClipPlane = .02f; ownedView.fieldOfView = 65; ownedView.cullingMask = 1 << 30;
                    ownedView.clearFlags = CameraClearFlags.SolidColor; ownedView.backgroundColor = new Color(.22f,.25f,.28f);
                    avatar.Ready.Value = true; player.ArrivalSelectionAllowed.Value = false; Tick(visual); Tick(knife);
                    Check("owner_knife_visible_with_existing_private_hands", knife.Visible && player.IsOwner);
                    Check("owner_knife_entirely_view_layer", knife.Model.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == 30));
                    Capture(ownedView, "knife-owner-carry101-r1", new Vector3(0,1.6f,0), new Vector3(0,1.6f,1));
                    player.ProjectMeleeAttempt(withKnife.BodyId, knifeItem.Id, 2, manager.ServerTime.Time - .195); Tick(knife);
                    Capture(ownedView, "knife-owner-thrust101-r1", new Vector3(0,1.6f,0), new Vector3(0,1.6f,1));
                    player.ArrivalSelectionAllowed.Value = true; Tick(knife); Check("owner_arrival_blocks_knife", !knife.Visible);
                    player.ArrivalSelectionAllowed.Value = false; avatar.Ready.Value = false; Tick(knife); Check("owner_input_not_ready_blocks_knife", !knife.Visible);
                    Check("knife_presentation_does_not_mutate_saved_bytes", originalBytes.SequenceEqual(withKnife.Encode()));
                    network.Despawn(false); Tick(knife); Check("knife_despawn_hidden", !knife.Visible);
                    Check("knife_no_authoritative_root_movement", target.transform.position == Vector3.zero);
                    Check("knife_no_dedicated_or_saved_store", UnityEngine.Object.FindFirstObjectByType<DevGame.S1.Server.S1Dedicated>() == null);
                    await Task.Delay(150);
                    network.SpawnWithOwnership(17); avatar.Ready.Value = false;
                    example = ExpeditionState.Create(Guid.NewGuid(),0,0,0);
                    var factory=typeof(S3ItemTree).GetMethod("Template", BindingFlags.Static|BindingFlags.NonPublic);
                    var p9Tree=(S3ItemTree)factory.Invoke(null,new object[]{S1ItemTemplate.P9,1,Guid.NewGuid(),"p9-visual-only"});
                    example.S3ImportTree(p9Tree); example=S2Rules.ProposeHands(example,p9Tree.RootId);
                    var p9Bytes=example.Encode(); player.Project(example,""); Tick(visual); await Task.Delay(100);
                    var p9Remote=target.GetComponent<S5P9RemotePose>(); Tick(p9Remote);
                    Check("p9_public_bit_existing_template33",player.EquipmentFlags.Value==28+2048 && S5PublicEquipmentRules.HeldFirearmTemplate(player.EquipmentFlags.Value)==S1ItemTemplate.P9);
                    var firstHand=S2RenderClone.FindBone(target.transform,"jnt_r_hand");
                    File.WriteAllText(Path.Combine(DirectoryPath,"P9-REMOTE-GUARDS-r1.json"),new JObject {
                        ["spawned"]=player.IsSpawned,["isClient"]=player.IsClient,["isOwner"]=player.IsOwner,["life"]=player.Life.Value,
                        ["visualCreated"]=visual.VisualCreated,["suppress"]=visual.SuppressVisuals,["mode"]=visual.Mode.ToString(),
                        ["firstHand"]=firstHand!=null?firstHand.name:"null",["firstHandActive"]=firstHand!=null&&firstHand.gameObject.activeInHierarchy,
                        ["allHands"]=new JArray(target.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="jnt_r_hand").Select(t=>new JObject { ["active"]=t.gameObject.activeInHierarchy,["parent"]=t.parent?.name,["path"]=UnityEditor.AnimationUtility.CalculateTransformPath(t,target.transform) }))
                    }.ToString());
                    Check("p9_remote_model_visible_with_ready_false",p9Remote.Visible&&!avatar.Ready.Value);
                    var remoteComponents=p9Remote.Model.GetComponentsInChildren<Component>(true);
                    Check("p9_remote_render_only_no_scripts_audio_colliders_network",remoteComponents.All(c=>c is Transform or MeshFilter or Renderer or LODGroup));
                    Check("p9_remote_two_lods_four_parts",p9Remote.Model.GetComponentsInChildren<MeshRenderer>(true).Length==8&&p9Remote.Model.GetComponent<LODGroup>().GetLODs().Length==2);
                    var muzzleRemote=S2RenderClone.FindBone(p9Remote.Model.transform,"Muzzle");
                    var expectedRemote=S5WeaponGeometry.Muzzle(avatar.ServerEyePosition,avatar.Yaw.Value,Vector3.forward,false,S3WeaponCatalog.P9);
                    Debug.Log("S5_P9_MUZZLE_ACTUAL "+muzzleRemote.position.ToString("F6")+" EXPECTED "+expectedRemote.ToString("F6"));
                    Check("p9_remote_canonical_muzzle_error_below5mm",Vector3.Distance(muzzleRemote.position,expectedRemote)<.005f);
                    Capture(camera,"p9-remote-front101-r1",new Vector3(1.7f,1.5f,2.2f),new Vector3(.1f,1.25f,.25f));
                    Capture(camera,"p9-remote-side101-r1",new Vector3(-2.2f,1.4f,.8f),new Vector3(.1f,1.25f,.25f));
                    network.ChangeOwnership(NetworkManager.ServerClientId);Tick(visual);Tick(p9Remote);UnityEngine.Object.Destroy(viewNode);await Task.Delay(150);
                    Check("p9_no_duplicate_remote_owner_model",!p9Remote.Visible);
                    var p9CameraNode=new GameObject("P9 owned ephemeral camera");p9CameraNode.transform.SetParent(target.transform,false);p9CameraNode.transform.localPosition=new Vector3(0,1.6f,0);
                    var p9Camera=p9CameraNode.AddComponent<Camera>();p9Camera.nearClipPlane=.02f;p9Camera.fieldOfView=65;p9Camera.cullingMask=1<<30;p9Camera.clearFlags=CameraClearFlags.SolidColor;p9Camera.backgroundColor=new Color(.22f,.25f,.28f);
                    var p9View=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("DevGameWeapons/P9/P9View"),p9Camera.transform,false);
                    var p9Pose=p9View.AddComponent<S5P9OwnerPose>();p9Pose.Configure(game,player);Tick(p9Pose);
                    var p9Feedback=p9View.GetComponentInChildren<DevGame.S1.Content.GunFeedback>();
                    File.WriteAllText(Path.Combine(DirectoryPath,"P9-SKIN-BINDING-r1.json"),new JArray(p9View.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(k=>new JObject { ["name"]=k.name,["bonesInsideView"]=k.bones.All(t=>t.IsChildOf(p9View.transform)),["handBones"]=new JArray(k.bones.Where(t=>t.name=="jnt_r_hand").Select(t=>AnimationUtility.CalculateTransformPath(t,p9View.transform))),["boundsCenter"]=V3(k.bounds.center),["boundsSize"]=V3(k.bounds.size),["updateWhenOffscreen"]=k.updateWhenOffscreen })).ToString());
                    Check("p9_owner_has_real_arms_geometry_and_bound_muzzle",p9Pose.Ready&&p9View.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length==2&&p9Feedback.Muzzle!=null);
                    Vector3 Canonical(bool ads)=>S5WeaponGeometry.Muzzle(p9Camera.transform.position,0,p9Camera.transform.forward,ads,S3WeaponCatalog.P9);
                    Check("p9_owner_hip_canonical_muzzle_below5mm",Vector3.Distance(p9Feedback.Muzzle.position,Canonical(false))<.005f);
                    await Task.Delay(100);
                    Capture(p9Camera,"p9-owner-hip101-r1",new Vector3(0,1.6f,0),new Vector3(0,1.6f,1));
                    player.WeaponAiming.Value=true;Tick(p9Pose);await Task.Delay(100);
                    File.WriteAllText(Path.Combine(DirectoryPath,"P9-ADS-GEOMETRY-r1.json"),new JObject {
                        ["aiming"]=player.WeaponAiming.Value,["actual"]=V3(p9Feedback.Muzzle.position),["expected"]=V3(Canonical(true)),
                        ["errorMetres"]=Vector3.Distance(p9Feedback.Muzzle.position,Canonical(true)),
                        ["bones"]=new JArray(p9View.GetComponentsInChildren<Transform>(true).Where(t=>new[]{"jnt_r_arm","jnt_r_fore_arm","jnt_r_hand","Muzzle","RightHandGrip"}.Contains(t.name)).Select(t=>new JObject { ["name"]=t.name,["world"]=V3(t.position),["local"]=V3(t.localPosition) }))
                    }.ToString());
                    Capture(p9Camera,"p9-owner-ads101-r1",new Vector3(0,1.6f,0),new Vector3(0,1.6f,1));
                    Check("p9_owner_ads_canonical_muzzle_below5mm",Vector3.Distance(p9Feedback.Muzzle.position,Canonical(true))<.005f);
                    foreach(var orientation in new[]{new Vector3(15,35,20),new Vector3(-25,-40,-20),new Vector3(0,170,0),new Vector3(0,0,0)})
                    foreach(bool ads in new[]{false,true})
                    {
                        p9Camera.transform.SetPositionAndRotation(new Vector3(0,orientation.y==170?1.05f:1.6f,0),Quaternion.Euler(orientation));
                        player.WeaponAiming.Value=ads;Tick(p9Pose);
                        Check("p9_owner_muzzle_pitch_yaw_roll_height_"+orientation+"_ads"+ads,Vector3.Distance(p9Feedback.Muzzle.position,Canonical(ads))<.005f);
                    }
                    p9Camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity);player.WeaponAiming.Value=true;Tick(p9Pose);
                    player.WeaponBolt.Value=(byte)S3BoltState.Open;Tick(p9Pose);
                    await Task.Delay(100);Capture(p9Camera,"p9-owner-slide-open101-r1",new Vector3(0,1.6f,0),new Vector3(0,1.6f,1));
                    var slide=p9View.GetComponentsInChildren<Transform>(true).First(t=>t.name=="P9_Slide_LOD0");var slideBack=slide.localPosition;
                    player.WeaponBolt.Value=(byte)S3BoltState.Closed;Tick(p9Pose);
                    Check("p9_slide_open_and_closed_are_distinct",Vector3.Distance(slide.localPosition,slideBack)>.026f);
                    player.WeaponAction.Value=(int)ExpeditionAction.ReloadMagazine;player.ActionDuration.Value=3;player.ActionEnds.Value=(float)(manager.ServerTime.Time+1.5);Tick(p9Pose);
                    var magazine=p9View.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="P9_Magazine_LOD0");
                    var magDropped=magazine.localPosition;
                    Check("p9_reload_visual_magazine_drop_above12cm",magDropped.y<-.12f);
                    var leftHand=p9View.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="jnt_l_hand");
                    var p9Geometry=p9View.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="P9 model");
                    var leftContact=S2RenderClone.FindBone(p9Geometry,"LeftHandGrip").position+p9Geometry.TransformVector(magDropped);
                    var actualPalm=leftHand.position+p9Camera.transform.forward*.065f+p9Camera.transform.right*.012f;
                    Check("p9_reload_support_palm_follows_magazine_below5mm",Vector3.Distance(actualPalm,leftContact)<.005f);
                    Check("p9_reload_keeps_canonical_muzzle_below5mm",Vector3.Distance(p9Feedback.Muzzle.position,Canonical(true))<.005f);
                    await Task.Delay(100);camera.cullingMask=1<<30;Capture(camera,"p9-reload-side101-r1",new Vector3(.65f,1.55f,.65f),new Vector3(0,1.44f,.38f));
                    player.WeaponAction.Value=0;player.ActionEnds.Value=0;Tick(p9Pose);Check("p9_reload_visual_restores_magazine",Mathf.Abs(magazine.localPosition.y)<.001f);
                    Check("p9_pose_does_not_mutate_saved_items_or_root",p9Bytes.SequenceEqual(example.Encode())&&target.transform.position==Vector3.zero);
                    network.Despawn(false);Tick(p9Remote);Check("p9_despawn_hides_public_model",!p9Remote.Visible);
                    propNode = UnityEngine.Object.Instantiate(propPrefab);
                    propNode.name = "Owned isolated authored physical prop"; propNode.transform.position = new Vector3(10, 1, 0);
                    var propBody = propNode.GetComponent<Rigidbody>(); propBody.useGravity = false;
                    var prop = propNode.GetComponent<S4WorldPropReplica>();
                    prop.PrepareServer(Guid.NewGuid(), Guid.NewGuid(), 1, S4WorldPropStage.Flight, propNode.transform.position, Quaternion.identity, _ => false, (_, __) => true);
                    propNode.GetComponent<NetworkObject>().Spawn(); Check("prop_registered_as_actual_server_network_behaviour", prop.IsServer && prop.IsSpawned); prop.Accept(1, S4WorldPropStage.Flight, propNode.transform.position, Quaternion.identity, Vector3.right, Vector3.zero);
                    await Task.Delay(150);
                    Check("prop_flight_advances_with_linear_velocity", !propBody.isKinematic && propBody.position.x > 10.02f && prop.CurrentVelocity.x > .5f && prop.CurrentVelocity.x <= 1.001f);
                    var velocity = prop.CurrentVelocity; prop.FreezeForCommit(); var frozen = propBody.position; await Task.Delay(80);
                    Check("prop_freeze_keeps_saved_velocity_and_pose", prop.AwaitingCommit && propBody.isKinematic && propBody.position == frozen && (prop.CurrentVelocity - velocity).sqrMagnitude < .00000001f);
                    prop.Accept(1, S4WorldPropStage.Settling, frozen, Quaternion.identity, velocity, Vector3.zero);
                    Check("prop_resume_restores_saved_velocity", !prop.AwaitingCommit && !propBody.isKinematic && (prop.CurrentVelocity - velocity).sqrMagnitude < .0001f);
                    prop.Accept(1, S4WorldPropStage.Held, propBody.position, Quaternion.identity, Vector3.zero, Vector3.zero);
                    Check("prop_held_remains_kinematic_without_velocity", propBody.isKinematic && prop.CurrentVelocity == Vector3.zero);
                    File.WriteAllText(Output, new JObject { ["status"] = "ACTUAL_ISOLATED_P9_ROLE_MUZZLE_POSE_RENDER_ONLY_AND_PRIOR_WEAPONS_PASS", ["checks"] = checks, ["grips"] = grips, ["frames"] = frames, ["savedGameOrDatabaseAccessed"] = false, ["nativeTwoClientProof"] = false, ["fullS5Acceptance"] = false }.ToString()); SessionState.SetInt(Key, 2);
                }
                catch (Exception error) { Debug.LogException(error); File.WriteAllText(Output, new JObject { ["status"] = "FAILED", ["error"] = error.ToString(), ["checks"] = checks, ["grips"] = grips, ["frames"] = frames }.ToString()); SessionState.SetInt(Key, 3); }
                finally
                {
                    if (manager != null) { manager.Shutdown(); await Task.Delay(250); }
                    foreach (var node in new[] { propNode, target, resources, cameraNode, lightNode, managerNode }) if (node != null) UnityEngine.Object.DestroyImmediate(node);
                    EditorApplication.ExitPlaymode();
                }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stage >= 2) { SessionState.EraseInt(Key); EditorApplication.Exit(stage == 2 ? 0 : 1); }
        }
    }
}
