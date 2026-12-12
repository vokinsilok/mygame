#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DevGame.Prototype.Composition;
using DevGame.Prototype.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.QA
{
    // Файлы управляют только диагностическим клиентским вводом; авторитетное состояние не меняется.
    public sealed class PrototypeQaProbe : MonoBehaviour
    {
        [Serializable] private sealed class Command
        {
            public long id;
            public string action = "", itemId = "", rawCase = "custom";
            public float x, z, yaw, duration = 1;
            public bool sprint;
            public long itemVersion;
            public uint sequence;
            public int count = 1;
        }

        [Serializable] private sealed class ItemState
        {
            public string id, type;
            public long version;
            public Vector3 position;
        }

        [Serializable] private sealed class AvatarState
        {
            public ulong networkId, ownerClientId;
            public bool owner, ready, inDanger;
            public Vector3 position, visualPosition;
            public float health, yaw;
            public string status;
            public AvatarRestoreDiagnostics restore;
        }

        [Serializable] private sealed class State
        {
            public string utc, unityVersion, role = "not-ready", bootstrapStatus = "", probeError = "";
            public int processId, frame, activeSessions, sceneCount, loadedChunks, pending, streamFailed;
            public double realtime;
            public bool connected, dedicated, localAvatar, ready, inDanger, inputActive, shutdownComplete, nonfiniteProductState;
            public Vector3 position, visualPosition;
            public float health, yaw;
            public string avatarStatus = "";
            public uint lastAcceptedInputSequence, rejectedInputCount;
            public AvatarNativeDiagnostics nativeInput;
            public long lastCommandId;
            public string lastCommandAction = "", lastCommandResult = "";
            public List<AvatarState> avatars = new List<AvatarState>();
            public List<ItemState> inventory = new List<ItemState>();
            public List<ItemState> ground = new List<ItemState>();
            public int avatarTotal, inventoryTotal, groundTotal;
        }

        private const float PollInterval = .1f, StateInterval = .2f, MaximumInputSeconds = 5;
        private const int MaximumCommandBytes = 16384;
        private string directory;
        private PrototypeBootstrap bootstrap;
        private readonly State state = new State();
        private double nextPoll, nextState, inputExpires;
        private bool ownsDirectory;
        private int consecutiveWriteFailures;
        private string lastBadFile = "";

#if DEVELOPMENT_BUILD
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (!UnityEngine.Debug.isDebugBuild || Array.IndexOf(args, "--prototype-dev") < 0) return;
            int option = Array.IndexOf(args, "--prototype-qa-dir");
            if (option < 0 || option + 1 >= args.Length || string.IsNullOrWhiteSpace(args[option + 1])) return;
            if (FindFirstObjectByType<PrototypeQaProbe>() != null) return;
            var probe = new GameObject("Prototype QA probe — development only").AddComponent<PrototypeQaProbe>();
            probe.directory = Path.GetFullPath(args[option + 1]);
        }
#endif

        private void Start()
        {
            if (string.IsNullOrEmpty(directory)) { enabled = false; return; }
            try
            {
                Directory.CreateDirectory(directory);
                // Новый каталог процесса исключает повтор старой команды после reconnect/restart.
                if (File.Exists(Path.Combine(directory, "command.json")) || File.Exists(Path.Combine(directory, "state.json")))
                    throw new IOException("PROTO_QA_DIRECTORY_NOT_FRESH");
                state.processId = Process.GetCurrentProcess().Id;
                state.unityVersion = Application.unityVersion;
                using (var file = new FileStream(Path.Combine(directory, "probe-owner.txt"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(file)) writer.Write(state.processId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                ownsDirectory = true;
                WriteState();
                UnityEngine.Debug.Log("PROTO_QA_PROBE_STARTED");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                UnityEngine.Debug.LogError("PROTO_QA_PROBE_SETUP_FAILED " + exception.GetType().Name);
                enabled = false;
            }
        }

        private void Update()
        {
            if (!ownsDirectory) return;
            if (bootstrap == null) bootstrap = FindFirstObjectByType<PrototypeBootstrap>();
            double now = Time.realtimeSinceStartupAsDouble;
            if (inputExpires > 0 && now >= inputExpires) ClearInput();
            if (now >= nextPoll) { nextPoll = now + PollInterval; ReadCommand(); }
            if (now >= nextState) { nextState = now + StateInterval; WriteState(); }
        }

        private void ReadCommand()
        {
            string path = Path.Combine(directory, "command.json");
            if (!File.Exists(path)) return;
            try
            {
                var file = new FileInfo(path);
                string stamp = file.LastWriteTimeUtc.Ticks + ":" + file.Length;
                if (stamp == lastBadFile) return;
                if (file.Length <= 0 || file.Length > MaximumCommandBytes)
                { state.probeError = "PROTO_QA_COMMAND_SIZE"; lastBadFile = stamp; return; }
                Command command;
                try { command = JsonUtility.FromJson<Command>(File.ReadAllText(path)); }
                catch (ArgumentException) { state.probeError = "PROTO_QA_COMMAND_JSON"; lastBadFile = stamp; return; }
                if (command == null || command.id <= 0) { state.probeError = "PROTO_QA_COMMAND_ID"; lastBadFile = stamp; return; }
                if (command.id <= state.lastCommandId) return;
                state.lastCommandId = command.id; state.lastCommandAction = command.action; state.probeError = "";
                state.lastCommandResult = Execute(command);
                WriteState();
            }
            catch (IOException) { state.probeError = "PROTO_QA_COMMAND_IO"; }
            catch (UnauthorizedAccessException) { state.probeError = "PROTO_QA_COMMAND_ACCESS"; }
        }

        private string Execute(Command command)
        {
            if (command.action == "snapshot") return "observed";
            if (command.action == "quit")
            {
                ClearInput(); state.lastCommandResult = "quit-requested"; WriteState(); Application.Quit(); return "quit-requested";
            }
            if (bootstrap == null || bootstrap.IsDedicated) return "client-required";
            PrototypeAvatar avatar = bootstrap.LocalAvatar;
            if (avatar == null || !avatar.IsSpawned || !avatar.IsOwner || !avatar.Ready.Value) return "owner-avatar-not-ready";
#if !UNITY_SERVER
            switch (command.action)
            {
                case "set_input":
                    if (!Finite(command.x) || !Finite(command.z) || !Finite(command.yaw) || command.yaw < 0 || command.yaw >= 360 ||
                        command.x * command.x + command.z * command.z > 1.001f || !ValidDuration(command.duration)) return "input-invalid";
                    avatar.SetDiagnosticInput(new Vector2(command.x, command.z), command.yaw, command.sprint);
                    inputExpires = Time.realtimeSinceStartupAsDouble + command.duration;
                    return "input-submitted";
                case "clear_input": ClearInput(); return "input-cleared";
                case "raw_intent":
                    if (command.count < 1 || command.count > 100 || !ValidDuration(command.duration) ||
                        !Finite(command.x) || !Finite(command.z) || !Finite(command.yaw)) return "raw-command-invalid";
                    Vector2 movement = new Vector2(command.x, command.z); float yaw = command.yaw;
                    switch (command.rawCase)
                    {
                        case "custom": break;
                        case "nan-x": movement.x = float.NaN; break;
                        case "nan-yaw": yaw = float.NaN; break;
                        case "oversize": movement = new Vector2(10, 10); break;
                        case "yaw-range": yaw = 999; break;
                        default: return "raw-case-invalid";
                    }
                    for (int i = 0; i < command.count; i++)
                        avatar.SendDiagnosticRawIntent(unchecked(command.sequence + (uint)i), movement, yaw, command.sprint);
                    inputExpires = Time.realtimeSinceStartupAsDouble + command.duration;
                    return "raw-rpc-submitted";
                case "pickup":
                case "drop":
                    if (!Guid.TryParse(command.itemId, out _) || command.itemVersion <= 0) return "item-command-invalid";
                    avatar.RequestItem(command.itemId, command.itemVersion, command.action == "drop");
                    return "item-rpc-submitted";
                case "capture":
                    if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return "graphics-unavailable";
                    ScreenCapture.CaptureScreenshot(Path.Combine(directory, "capture-" + command.id + ".png"));
                    return "capture-requested";
                default: return "action-unsupported";
            }
#else
            return "client-command-unavailable";
#endif
        }

        private void ClearInput()
        {
#if !UNITY_SERVER
            if (bootstrap != null && bootstrap.LocalAvatar != null) bootstrap.LocalAvatar.ClearDiagnosticInput();
#endif
            inputExpires = 0;
        }

        private void WriteState()
        {
            if (!ownsDirectory) return;
            state.utc = DateTime.UtcNow.ToString("O"); state.frame = Time.frameCount;
            state.nonfiniteProductState = false;
            state.realtime = Time.realtimeSinceStartupAsDouble; state.inputActive = inputExpires > 0;
            state.connected = bootstrap != null && bootstrap.IsConnected;
            state.dedicated = bootstrap != null && bootstrap.IsDedicated;
            state.role = state.dedicated ? "dedicated" : state.connected ? "client" : "not-ready";
            state.bootstrapStatus = bootstrap == null ? "bootstrap-missing" : bootstrap.DiagnosticStatus;
            state.activeSessions = bootstrap == null ? 0 : bootstrap.ActiveSessionCount;
            state.sceneCount = SceneManager.sceneCount;
            var streamer = FindFirstObjectByType<DevGame.Prototype.ChunkSceneStreamer>();
            state.loadedChunks = streamer == null ? -1 : streamer.LoadedCount;
            state.pending = streamer == null ? -1 : streamer.PendingCount;
            state.streamFailed = streamer == null ? -1 : streamer.FailedCount;
            state.shutdownComplete = streamer != null && streamer.IsShutdownComplete;
            state.avatars.Clear(); state.inventory.Clear(); state.ground.Clear();
            PrototypeAvatar[] avatars = FindObjectsByType<PrototypeAvatar>(FindObjectsSortMode.None);
            state.avatarTotal = avatars.Length;
            foreach (PrototypeAvatar avatar in avatars)
            {
                if (!avatar.IsSpawned || state.avatars.Count >= 4) continue;
                state.avatars.Add(new AvatarState { networkId = avatar.NetworkObjectId, ownerClientId = avatar.OwnerClientId,
                    owner = avatar.IsOwner, ready = avatar.Ready.Value, inDanger = avatar.InDanger.Value,
                    position = Safe(avatar.Position.Value), visualPosition = Safe(avatar.transform.position), health = Safe(avatar.Health.Value),
                    yaw = Safe(avatar.Yaw.Value), status = avatar.Status.Value.ToString(), restore = SafeRestore(avatar.RestoreDiagnostics) });
            }
            PrototypeAvatar local = bootstrap == null ? null : bootstrap.LocalAvatar;
            state.localAvatar = local != null && local.IsSpawned;
            state.inventoryTotal = 0; state.groundTotal = 0;
            if (state.localAvatar)
            {
                state.ready = local.Ready.Value; state.position = Safe(local.Position.Value); state.visualPosition = Safe(local.transform.position);
                state.health = Safe(local.Health.Value); state.yaw = Safe(local.Yaw.Value); state.inDanger = local.InDanger.Value;
                state.avatarStatus = local.Status.Value.ToString(); state.lastAcceptedInputSequence = local.LastAcceptedInputSequence.Value;
                state.rejectedInputCount = local.RejectedInputCount.Value;
                state.nativeInput = SafeNative(local.NativeDiagnostics);
                state.inventoryTotal = local.Inventory.Count;
                for (int i = 0; i < Math.Min(128, local.Inventory.Count); i++)
                {
                    InventoryEntry entry = local.Inventory[i];
                    state.inventory.Add(new ItemState { id = entry.Id.ToString(), type = entry.Type.ToString(), version = entry.Version });
                }
            }
            else
            {
                state.ready = false; state.position = Vector3.zero; state.visualPosition = Vector3.zero;
                state.health = 0; state.yaw = 0; state.inDanger = false; state.avatarStatus = "";
                state.lastAcceptedInputSequence = 0; state.rejectedInputCount = 0;
                state.nativeInput = null;
            }
            PrototypeWorldState world = bootstrap == null ? null : bootstrap.WorldState;
            if (world != null && world.IsSpawned)
            {
                state.groundTotal = world.GroundItems.Count;
                for (int i = 0; i < Math.Min(512, world.GroundItems.Count); i++)
                {
                    GroundItemEntry entry = world.GroundItems[i];
                    state.ground.Add(new ItemState { id = entry.Item.Id.ToString(), type = entry.Item.Type.ToString(),
                        version = entry.Item.Version, position = Safe(entry.Position) });
                }
            }
            string temporary = Path.Combine(directory, "state.json.tmp"), destination = Path.Combine(directory, "state.json");
            try
            {
                File.WriteAllText(temporary, JsonUtility.ToJson(state, true));
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
                consecutiveWriteFailures = 0;
            }
            catch (IOException) { StateWriteFailed("PROTO_QA_STATE_IO_FAILED"); }
            catch (UnauthorizedAccessException) { StateWriteFailed("PROTO_QA_STATE_ACCESS_FAILED"); }
        }

        private AvatarRestoreDiagnostics SafeRestore(AvatarRestoreDiagnostics value) => new AvatarRestoreDiagnostics {
            phase = value.phase, snapshot = Safe(value.snapshot), beforeEnable = Safe(value.beforeEnable),
            afterEnable = Safe(value.afterEnable), firstMove = Safe(value.firstMove), latest = Safe(value.latest),
            supportPoint = Safe(value.supportPoint), supportNormal = Safe(value.supportNormal),
            supportDrop = Safe(value.supportDrop), verticalSpeed = Safe(value.verticalSpeed),
            snapshotFrame = value.snapshotFrame, enabledFrame = value.enabledFrame, firstMoveFrame = value.firstMoveFrame,
            physicsSteps = value.physicsSteps, collisionFlags = value.collisionFlags, grounded = value.grounded
        };

        private AvatarNativeDiagnostics SafeNative(AvatarNativeDiagnostics value) => new AvatarNativeDiagnostics {
            focused = value.focused, cursorLocked = value.cursorLocked, armed = value.armed,
            rawW = value.rawW, rawA = value.rawA, rawS = value.rawS, rawD = value.rawD, rawSprint = value.rawSprint,
            source = value.source, desired = new Vector2(Safe(value.desired.x), Safe(value.desired.y)),
            lastSentMove = new Vector2(Safe(value.lastSentMove.x), Safe(value.lastSentMove.y)),
            lastSentSequence = value.lastSentSequence, sampledAt = value.sampledAt, lastSentAt = value.lastSentAt,
            lastKeyChangeAt = value.lastKeyChangeAt, lastFocusChangeAt = value.lastFocusChangeAt
        };

        private void StateWriteFailed(string code)
        {
            consecutiveWriteFailures++;
            if (consecutiveWriteFailures == 1) UnityEngine.Debug.LogWarning(code);
            // Ошибка evidence не должна превращаться в бесконечный поток логов или движение без контроля.
            if (consecutiveWriteFailures >= 3) { ClearInput(); enabled = false; UnityEngine.Debug.LogError("PROTO_QA_STATE_UNAVAILABLE"); }
        }
        private float Safe(float value)
        {
            if (Finite(value)) return value;
            state.nonfiniteProductState = true;
            return 0;
        }
        private Vector3 Safe(Vector3 value) => new Vector3(Safe(value.x), Safe(value.y), Safe(value.z));
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool ValidDuration(float value) => Finite(value) && value > 0 && value <= MaximumInputSeconds;
        private void OnDestroy() { if (ownsDirectory) ClearInput(); }
    }
}
#endif
