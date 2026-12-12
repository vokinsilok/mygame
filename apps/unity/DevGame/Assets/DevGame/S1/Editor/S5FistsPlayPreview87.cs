using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S1.Editor
{
    [InitializeOnLoad]
    public static class S5FistsPlayPreview87
    {
        const string Flag = "DevGame.S5.Fists87.Preview";
        static double deadline;
        static readonly JArray frames = new JArray();
        static string output;
        static Camera camera;
        static RenderTexture texture;
        static GameObject rig;
        static S5FistsPlayPreview87() { if (SessionState.GetBool(Flag, false)) Register(); }
        static void Register()
        {
            EditorApplication.playModeStateChanged -= Changed; EditorApplication.playModeStateChanged += Changed;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        public static void StartRemote() { SessionState.SetBool(Flag + ".remote", true); Start(); }
        public static void Start()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new IOException("S5_FISTS_PREVIEW_IDLE_REQUIRED");
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
            string label = Environment.GetEnvironmentVariable("DEVGAME_S5_FISTS_PREVIEW_LABEL") ?? "r8";
            if (!System.Text.RegularExpressions.Regex.IsMatch(label, "^[a-z0-9-]{1,24}$")) throw new IOException("S5_FISTS_PREVIEW_LABEL_INVALID");
            output = Path.Combine(repo, "work/s5-completion/fists-presentation87/preview-" + label);
            if (Directory.Exists(output)) throw new IOException("S5_FISTS_PREVIEW_CREATE_ONLY");
            Directory.CreateDirectory(output); SessionState.SetString(Flag + ".output", output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Flag, true); SessionState.SetBool(Flag + ".ran", false); SessionState.SetBool(Flag + ".done", false);
            Register(); EditorApplication.isPlaying = true;
        }
        static void Changed(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Flag + ".done", false))
            { SessionState.SetBool(Flag, false); SessionState.SetBool(Flag + ".remote", false); EditorApplication.Exit(SessionState.GetInt(Flag + ".exit", 1)); }
        }
        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (SessionState.GetBool(Flag + ".ran", false))
            { if (!SessionState.GetBool(Flag + ".done", false) && EditorApplication.timeSinceStartup > deadline) Finish(1); return; }
            SessionState.SetBool(Flag + ".ran", true); deadline = EditorApplication.timeSinceStartup + 40;
            try
            {
                if (UnityEngine.Object.FindFirstObjectByType<S1Game>() != null) throw new IOException("S5_FISTS_PREVIEW_EMPTY_SCENE_REQUIRED");
                output = SessionState.GetString(Flag + ".output", "");
                Application.runInBackground = true;
                camera = new GameObject("Isolated first-person fists camera").AddComponent<Camera>();
                camera.fieldOfView = 75; camera.nearClipPlane = .025f; camera.farClipPlane = 5;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.16f, .19f, .22f); camera.cullingMask = 1 << 30;
                texture = new RenderTexture(1600, 900, 24); texture.Create(); camera.targetTexture = texture;
                bool remote = SessionState.GetBool(Flag + ".remote", false);
                Transform aimSpace;
                if (remote)
                {
                    var profile = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S1/Prefabs/S1Player.prefab").GetComponent<DevGame.V01.Presentation.RemoteCharacterPresentation>().profile;
                    if (profile == null || profile.modelPrefab == null) throw new IOException("S5_MELEE_REMOTE_MODEL_REQUIRED");
                    var actor = new GameObject("Isolated remote visual root"); actor.transform.rotation = Quaternion.Euler(0,180,0);
                    var mount = new GameObject("Existing remote model mount"); mount.transform.SetParent(actor.transform,false); mount.transform.localPosition = profile.mountOffset;
                    rig = UnityEngine.Object.Instantiate(profile.modelPrefab,mount.transform,false);
                    var eye = new GameObject("Remote body forward eye basis"); eye.transform.SetParent(actor.transform,false); eye.transform.localPosition = Vector3.up*1.6f; aimSpace = eye.transform;
                    camera.transform.position = new Vector3(0,1.3f,-2.5f); camera.transform.rotation = Quaternion.LookRotation(Vector3.forward);
                    camera.fieldOfView = 50; camera.farClipPlane = 10;
                    foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true)) renderer.enabled = true;
                }
                else
                {
                    rig = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S3/Content/Approved/M700Gameplay.prefab"));
                    rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); aimSpace = camera.transform;
                    foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
                        renderer.enabled = renderer.name.StartsWith("FP_L_Sleeve_Glove", StringComparison.Ordinal) || renderer.name.StartsWith("FP_R_Sleeve_Glove", StringComparison.Ordinal);
                }
                foreach (var node in rig.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                foreach (var skin in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.updateWhenOffscreen = true;
                foreach (var setup in new[] { (35f, -25f, 2f), (25f, 145f, 1f) })
                {
                    var light = new GameObject("Isolated preview light").AddComponent<Light>(); light.type = LightType.Directional;
                    light.transform.rotation = Quaternion.Euler(setup.Item1, setup.Item2, 0); light.intensity = setup.Item3;
                }
                var runner = camera.gameObject.AddComponent<S5MeleePreviewRig87>();
                runner.Driver = new S5MeleePoseDriver(aimSpace, rig.transform, !remote); runner.Capture = Capture; runner.Finished = Finish;
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }
        static void Capture(string name, float elapsed, bool left)
        {
            camera.Render(); var previous = RenderTexture.active; RenderTexture.active = texture;
            var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            try
            {
                pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0); pixels.Apply();
                string path = Path.Combine(output, name + ".png"); File.WriteAllBytes(path, pixels.EncodeToPNG());
                using (var algorithm = SHA256.Create())
                    frames.Add(new JObject { ["name"] = name, ["elapsed"] = elapsed, ["leftStrike"] = left, ["frame"] = Time.frameCount,
                        ["sha256"] = BitConverter.ToString(algorithm.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(),
                        ["hands"] = JArray.FromObject(rig.GetComponentsInChildren<Transform>(true).Where(t => t.name == "jnt_l_hand" || t.name == "jnt_r_hand").Select(t => new { name = t.name, position = new { x = t.position.x, y = t.position.y, z = t.position.z } })) });
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
        }
        static void Finish(int code)
        {
            if (SessionState.GetBool(Flag + ".done", false)) return;
            if (frames.Count != 4 || frames.Select(f => (string)f["sha256"]).Distinct().Count() < 3) code = 1;
            File.WriteAllText(Path.Combine(output, "RESULT.json"), new JObject { ["scope"] = "ACTUAL_ISOLATED_PLAY_MODE_POSE_RENDER_NOT_NETWORK_OR_WEAPON_CLASS",
                ["isPlaying"] = Application.isPlaying, ["frames"] = frames, ["exitCode"] = code, ["sourceRigChanged"] = false,
                ["networkOrDatabaseStarted"] = false, ["visualReviewRequired"] = true }.ToString());
            if (texture != null) { texture.Release(); UnityEngine.Object.Destroy(texture); }
            SessionState.SetBool(Flag + ".done", true); SessionState.SetInt(Flag + ".exit", code); EditorApplication.isPlaying = false;
        }
    }
}
