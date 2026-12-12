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
    public static class S5RemoteWeaponCheck98
    {
        const string Key = "DevGame.S5.RemoteWeapon98";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly JArray checks = new JArray(), frames = new JArray(), grips = new JArray();
        static string DirectoryPath => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../../work/s5-completion/remote-held98"));
        static string Output => Path.Combine(DirectoryPath, "actual-remote98-r9.json");
        static S5RemoteWeaponCheck98() { EditorApplication.playModeStateChanged += Changed; }
        static void Check(string name, bool pass) { checks.Add(new JObject { ["case"] = name, ["passed"] = pass }); if (!pass) throw new InvalidOperationException("S5_REMOTE98_" + name); }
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
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(Output) || !Environment.GetCommandLineArgs().Contains("--s5-remote-weapon-qa")) throw new InvalidOperationException("S5_REMOTE98_EXPLICIT_GRAPHICAL_ONLY");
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
                        Capture(camera, label + "-front98-r9", new Vector3(2.6f, 1.5f, 3.2f), new Vector3(0, 1.1f, 0));
                        Capture(camera, label + "-side98-r9", new Vector3(-3.2f, 1.3f, .7f), new Vector3(0, 1.1f, .15f));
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
                    File.WriteAllText(Output, new JObject { ["status"] = "ACTUAL_ISOLATED_REMOTE_WEAPON_ROLE_GRIP_AND_RENDER_ONLY_CHECKS_PASS", ["checks"] = checks, ["grips"] = grips, ["frames"] = frames, ["savedGameOrDatabaseAccessed"] = false, ["nativeTwoClientProof"] = false, ["fullS5Acceptance"] = false }.ToString()); SessionState.SetInt(Key, 2);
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
