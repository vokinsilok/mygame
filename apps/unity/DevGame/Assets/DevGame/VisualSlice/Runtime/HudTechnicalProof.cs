using System;
using System.IO;
using System.Linq;
using DevGame.Prototype.Composition;
using UnityEngine;
#if !UNITY_SERVER
using UnityEngine.UI;
#endif

namespace DevGame.VisualSlice
{
    public sealed class HudTechnicalProof : MonoBehaviour
    {
        private string directory;
        private double next;
        [Serializable] private sealed class State
        {
            public string utc;
            public bool batchMode, dedicated, connected, ready, inventoryOpen, actionPending;
            public int canvases, eventSystems, cameras, menuCameras;
            public string[] visibleTexts;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            string[] args = Environment.GetCommandLineArgs(); int option = Array.IndexOf(args, "--hud-proof-dir");
            if (!Debug.isDebugBuild || Array.IndexOf(args, "--prototype-dev") < 0 || option < 0 || option + 1 >= args.Length) return;
            var root = new GameObject("HUD proof / development only");
            var proof = root.AddComponent<HudTechnicalProof>(); proof.directory = Path.GetFullPath(args[option + 1]);
            Directory.CreateDirectory(proof.directory); DontDestroyOnLoad(root);
        }
        private void Update()
        {
            if (directory == null || Time.realtimeSinceStartupAsDouble < next) return;
            next = Time.realtimeSinceStartupAsDouble + .25;
            var bootstrap = FindFirstObjectByType<PrototypeBootstrap>();
            var state = new State { utc = DateTime.UtcNow.ToString("O"), batchMode = Application.isBatchMode,
                dedicated = bootstrap != null && bootstrap.IsDedicated,
                inventoryOpen = false, actionPending = false, connected = bootstrap != null && bootstrap.IsConnected, ready = bootstrap != null && bootstrap.LocalAvatar != null && bootstrap.LocalAvatar.Ready.Value,
                canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                eventSystems = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(b => b != null && b.GetType().FullName == "UnityEngine.EventSystems.EventSystem"),
                cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                menuCameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(c => c.name == "Камера подключения"), visibleTexts = Array.Empty<string>() };
#if !UNITY_SERVER
            var hud = FindFirstObjectByType<VisualSliceHud>();
            state.inventoryOpen = hud != null && hud.InventoryOpen; state.actionPending = hud != null && hud.ActionPending;
            state.visibleTexts = FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled && t.GetComponentInParent<Canvas>() != null).Select(t => t.text).ToArray();
#endif
            try
            {
                string temp = Path.Combine(directory, "ui-state.tmp"); File.WriteAllText(temp, JsonUtility.ToJson(state, true));
                string destination = Path.Combine(directory, "ui-state.json");
                if (File.Exists(destination)) File.Replace(temp, destination, null); else File.Move(temp, destination);
            }
            catch (IOException) { Debug.LogWarning("HUD_PROOF_WRITE_IO"); }
            catch (UnauthorizedAccessException) { Debug.LogWarning("HUD_PROOF_WRITE_ACCESS"); }
        }
    }
}
