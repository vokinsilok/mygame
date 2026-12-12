using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DevGame.V01.QA.CharacterTargetR7
{
    /// <summary>Изолированный development стенд: настоящие transport/RPC/controller, без backend/auth.</summary>
    public sealed class TargetR7Harness : MonoBehaviour
    {
        public GameObject avatarPrefab;
        private NetworkManager network;
        private string role, peer, output;
        private double started = -1, nextSample, nextCapture;
        private bool resetIssued, disconnected, reconnectIssued;
        private Camera observer;
        private NetworkObject roleObject; private ulong roleOwner; private bool roleShifted, roleRestored;
        private int frames;
        private readonly Dictionary<ulong, string> labels = new Dictionary<ulong, string>();
        private readonly Dictionary<string, Vector3> positions = new Dictionary<string, Vector3>();
        private readonly Streaming streaming = new Streaming();
        private sealed class Streaming : IPrototypeWorldStreaming
        {
            public bool IsCollisionReady(Vector3 position, float radius) => Mathf.Abs(position.x) < 110 && Mathf.Abs(position.z) < 140;
            public void SetTargets(IReadOnlyList<Transform> targets) { }
            public void BeginShutdown() { }
            public bool IsShutdownComplete => true;
        }
        private void Start()
        {
            if (!Debug.isDebugBuild) { enabled = false; return; }
            role = Arg("-r5Role"); peer = Arg("-r5Peer"); output = Arg("-r5Output");
            if ((role != "server" && role != "client") || string.IsNullOrEmpty(output)) { enabled = false; return; }
            Directory.CreateDirectory(output); Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0; Application.runInBackground = true;
            gameObject.AddComponent<TargetR7Diagnostic>();
            network = gameObject.AddComponent<NetworkManager>(); var transport = gameObject.AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", 19874, "127.0.0.1");
            network.NetworkConfig = new NetworkConfig { NetworkTransport = transport, TickRate = 30, EnableSceneManagement = false, ConnectionApproval = true, ForceSamePrefabs = true };
            network.AddNetworkPrefab(avatarPrefab); network.OnClientConnectedCallback += Connected;
            network.OnClientDisconnectCallback += id => labels.Remove(id);
            network.ConnectionApprovalCallback += (request, response) => {
                string label = Encoding.UTF8.GetString(request.Payload); bool duplicate = false;
                foreach (var value in labels.Values) if (value == label) duplicate = true;
                response.Approved = (label == "A" || label == "B") && !duplicate && labels.Count < 2;
                response.CreatePlayerObject = false; response.Pending = false;
                if (response.Approved) labels[request.ClientNetworkId] = label;
            };
            if (role == "server") network.StartServer(); else Connect();
            Write(new { kind = "startup", role, peer, port = 19874, server_id = "v01-zone", synthetic = true });
        }
        private void Connect() { network.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(peer); network.StartClient(); }
        private void Connected(ulong id)
        {
            if (!network.IsServer) return;
            string label = labels[id]; var go = Instantiate(avatarPrefab); var avatar = go.GetComponent<PrototypeAvatar>();
            avatar.Streaming = streaming; avatar.Authority = new AuthorityWindow(Time.realtimeSinceStartupAsDouble + 120);
            go.transform.SetPositionAndRotation(positions.TryGetValue(label, out var restored) ? restored : new Vector3(label == "A" ? 28.5f : 31.5f, 3.08f, 60), Quaternion.Euler(0, 65, 0));
            go.GetComponent<NetworkObject>().SpawnAsPlayerObject(id); avatar.SetServerState(go.transform.position, 100);
            Write(new { kind = "spawn", label, id, restored = positions.ContainsKey(label) });
        }
        private void Update()
        {
            if (network == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            double elapsed = started < 0 ? -1 : now - started;
#if !UNITY_SERVER
            // Shutdown освобождает SpawnManager; reconnect и deadline не зависят от его существования.
            if (role == "client" && disconnected && !reconnectIssued && elapsed > 24)
            { reconnectIssued = true; Connect(); Write(new { kind = "reconnect", t = elapsed }); }
#endif
            if (elapsed > (role == "server" ? 38 : 32)) { Application.Quit(); return; }
            var objects = network.SpawnManager?.SpawnedObjectsList;
            if (objects == null) return;
            int readyCount = 0;
            foreach (var obj in objects)
            {
                var a = obj.GetComponent<PrototypeAvatar>(); if (a == null) continue; a.Streaming = streaming;
                if (a.Ready.Value) readyCount++;
                if (network.IsServer && labels.TryGetValue(obj.OwnerClientId, out var label)) positions[label] = a.Position.Value;
            }
            if (started < 0 && readyCount == 2) started = now;
            if (started < 0) { if (now > 60) Application.Quit(3); return; }
            double t = now - started;
            if (role == "server" && t > 19 && !roleShifted)
            {
                foreach(var obj in objects) if(labels.TryGetValue(obj.OwnerClientId,out var label) && label=="A") {roleShifted=true;roleObject=obj;roleOwner=obj.OwnerClientId;obj.ChangeOwnership(NetworkManager.ServerClientId);Write(new{kind="role-shift",t,owner=roleOwner});break;}
            }
            if(role=="server" && roleShifted && !roleRestored && t>20) {roleRestored=true;roleObject.ChangeOwnership(roleOwner);Write(new{kind="role-restore",t,owner=roleOwner});}
            if (role == "server" && t > 18 && !resetIssued)
            {
                resetIssued = true;
                foreach (var obj in objects) if (labels.TryGetValue(obj.OwnerClientId, out var label) && label == "A")
                { var a = obj.GetComponent<PrototypeAvatar>(); a.SetServerState(a.Position.Value, a.Health.Value); Write(new { kind = "ready-reset", t }); break; }
            }
#if !UNITY_SERVER
            if (role == "client" && network.IsListening)
            {
                var own = network.LocalClient?.PlayerObject?.GetComponent<PrototypeAvatar>();
                if (own != null && own.Ready.Value)
                {
                    float movement = peer == "A" && t >= 1 && t < 14 ? (t < 3 ? .5f : 1f) : peer == "A" && t >= 26 && t < 28 ? -1f : peer == "A" && t >= 28 && t < 31 ? 1f : 0;
                    bool run = t >= 8 && t < 12;
                    float yaw = t >= 15 ? 110 : 65;
                    own.SetDiagnosticInput(new Vector2(0, movement), yaw, run);
                }
                if (peer == "A" && t > 22 && !disconnected) { disconnected = true; network.Shutdown(); Write(new { kind = "disconnect", t }); }
            }
#endif
            if (now >= nextSample)
            {
                nextSample = now + .05; var rows = new List<object>();
                foreach (var obj in objects)
                {
                    var a = obj.GetComponent<PrototypeAvatar>(); var p = obj.GetComponent<RemoteCharacterPresentation>(); if (a == null || p == null) continue;
                    var d = p.PoseDriver;
                    rows.Add(new { owner = obj.OwnerClientId, own = obj.IsOwner, ready = a.Ready.Value, health = a.Health.Value, root = V(a.transform.position), networkPosition = V(a.Position.Value), yaw = a.Yaw.Value, mode = p.Mode.ToString(), speed = p.EstimatedSpeed, created = p.VisualCreated, driverId = d == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(d), modelId = p.GetComponentInChildren<Animator>()?.GetInstanceID(), idle = p.BlendFrame.IdleWeight, jog = p.BlendFrame.JogWeight, run = p.BlendFrame.RunWeight, phase = p.BlendFrame.Phase, correction = d?.MaximumRequestedCorrection, applied = d?.MaximumAppliedCorrection, reach = d?.MaximumReachError, leftSole = d?.SolePlaneDistance(0), rightSole = d?.SolePlaneDistance(1) });
                }
                Write(new { kind = "sample", t, server = network.IsServer, client = network.IsClient, rows });
            }
            if (t > (role == "server" ? 38 : 32)) Application.Quit();
        }
        private void LateUpdate()
        {
#if !UNITY_SERVER
            if (role != "client" || peer != "B" || started < 0 || network?.SpawnManager == null) return;
            PrototypeAvatar remote = null;
            foreach (var obj in network.SpawnManager.SpawnedObjectsList) if (!obj.IsOwner && obj.TryGetComponent<PrototypeAvatar>(out var a)) { remote = a; break; }
            if (remote == null) return;
            if (observer == null) { observer = new GameObject("R5 remote evidence camera").AddComponent<Camera>(); observer.depth = 100; observer.fieldOfView = 45; observer.nearClipPlane = .05f; }
            observer.transform.position = remote.transform.position + new Vector3(3.5f, 1.5f, -3.5f); observer.transform.LookAt(remote.transform.position + Vector3.up * .9f);
            double t = Time.realtimeSinceStartupAsDouble - started;
            if (t <= 32 && t >= nextCapture) { nextCapture = t + 1 / 12f; StartCoroutine(Capture()); }
#endif
        }
        private IEnumerator Capture()
        {
            yield return new WaitForEndOfFrame();
            string file = "remote-" + (frames++).ToString("D5") + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(output, file));
            File.AppendAllText(Path.Combine(output, "frames.csv"), file + "," + (Time.realtimeSinceStartupAsDouble - started).ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + "\n");
        }
        private void Write(object value) => File.AppendAllText(Path.Combine(output, role == "server" ? "server.ndjson" : peer + ".ndjson"), JsonConvert.SerializeObject(value) + "\n");
        private static float[] V(Vector3 value) => new[] { value.x, value.y, value.z };
        private static string Arg(string name) { var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        private void OnDestroy() { if (network != null && network.IsListening) network.Shutdown(); if (observer != null) Destroy(observer.gameObject); }
    }
}
