from pathlib import Path
import hashlib,json,difflib,uuid
ROOT=Path('/Users/vokinsilok/DevGame')
OUT=ROOT/'work/s4-staged/WorldLifecycle'
WH=ROOT/'work/s4-staged/WorldHost'
S03=ROOT/'work/s4-staged/composed/source-03/source-overlay'
baselines={}
original_baseline_sources={'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3WorldPresentation.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3WorldPresentation.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4NetworkInterest.cs': 'work/s4-staged/WorldStreaming/source/Assets/DevGame/S1/Runtime/S4NetworkInterest.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2CombatServer.cs': 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2CombatServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs': 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2ProjectionServer.cs': 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2ProjectionServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CalendarServer.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Server/S3CalendarServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3SpawnServer.cs': 'work/s4-staged/composed/source-03/source-overlay/apps/unity/DevGame/Assets/DevGame/S1/Server/S3SpawnServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs': 'work/s4-staged/WorldHost/proposed/apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleAuthorityServer.cs': 'work/s4-staged/composed/source-03/source-overlay/apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleAuthorityServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleLifecycleServer.cs': 'work/s4-staged/composed/source-03/source-overlay/apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleLifecycleServer.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleTransactionsServer.cs': 'work/s4-staged/composed/source-03/source-overlay/apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleTransactionsServer.cs', 'packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs': 'work/s4-staged/composed/source-03/source-overlay/packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs'}
def read_target(path):
    for src in (OUT/'frozen-baselines'/path,WH/'proposed'/path,WH/'source'/path,S03/path,ROOT/path):
        if src.exists():
            before=src.read_text();baselines[path]=(src,before);return before
    raise FileNotFoundError(path)
def proposed(path,text):
    p=OUT/'proposed'/path;p.parent.mkdir(parents=True,exist_ok=True);p.write_text(text)
def replace(text,old,new,count=1):
    if text.count(old)!=count:raise ValueError((old[:100],text.count(old),count))
    return text.replace(old,new)
def new(path,text):
    p=OUT/'source'/path;p.parent.mkdir(parents=True,exist_ok=True);p.write_text(text)
    (p.with_name(p.name+'.meta')).write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame:s4-world-lifecycle:'+path).hex+'\n')
RT='apps/unity/DevGame/Assets/DevGame/S1/Runtime/'
SV='apps/unity/DevGame/Assets/DevGame/S1/Server/'
new(RT+'S4WorldBootstrap.cs',r'''using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.Prototype.Core;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1
{
    // Узкий S1 read-contract JSON. S4.WorldContent уже зависит от S1; обратной assembly reference нет.
    [Serializable] public sealed class S4BootstrapManifest
    {
        public string Schema, Revision, GeometryState;
        public S4SurfaceManifest Surface;
        public S4BootstrapAnchor[] Anchors;
        public string[] BuildScenes;
    }
    [Serializable] public sealed class S4BootstrapAnchor
    {
        public string Id, Kind, CollisionScene;
        public Vector3 Position;
        public bool GeometricallyMeasured;
    }

    // Явно привязывается к НОВОМУ derivative bootstrap. Не производит/не импортирует/не seed-ит мир.
    [DisallowMultipleComponent]
    public sealed class S4WorldBootstrap : MonoBehaviour
    {
        public TextAsset OriginalManifest;
        public string ExpectedRevision, ExpectedManifestSha256, InitialArrivalAnchorId;
        public S4SurfaceStreaming Surface { get; private set; }
        public Guid WorldId { get; private set; }
        public string Revision { get; private set; }
        public string ManifestSha256 { get; private set; }
        public bool Initialized { get; private set; }
        public bool Stopping { get; private set; }
        public bool IsShutdownComplete => Stopping && (Surface == null || Surface.IsShutdownComplete);
        public string GeometryGeneration { get; private set; }
        S4BootstrapManifest manifest;

        public void Initialize(Guid world, bool dedicated)
        {
            if (Initialized)
            {
                if (Stopping || WorldId != world) throw new InvalidOperationException("S4_BOOTSTRAP_SCOPE_CHANGED");
                return;
            }
            if (Stopping || world == Guid.Empty || OriginalManifest == null ||
                string.IsNullOrWhiteSpace(ExpectedRevision) || ExpectedRevision.Length > 128 || !HashText(ExpectedManifestSha256))
                throw new InvalidOperationException("S4_AUTHORED_MANIFEST_REQUIRED");
            byte[] bytes = OriginalManifest.bytes;
            if (bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024) throw new InvalidOperationException("S4_MANIFEST_SIZE");
            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(digest, ExpectedManifestSha256, StringComparison.Ordinal)) throw new InvalidOperationException("S4_MANIFEST_HASH_MISMATCH");
            var parsed = JsonUtility.FromJson<S4BootstrapManifest>(Encoding.UTF8.GetString(bytes));
            if (parsed == null || parsed.Schema != "devgame-original-world-v1" || parsed.Revision != ExpectedRevision ||
                parsed.GeometryState != "generated-pending-T4" || parsed.Surface == null ||
                !Guid.TryParse(parsed.Surface.WorldId, out var declared) || declared != world ||
                parsed.Surface.Tiles == null || parsed.Surface.Tiles.Length != checked(parsed.Surface.Columns * parsed.Surface.Rows) ||
                parsed.Surface.Tiles.Length == 0 || parsed.BuildScenes == null || parsed.BuildScenes.Length > 33000 ||
                parsed.Surface.Tiles.Any(t => t == null || t.ContentRevision != parsed.Revision || string.IsNullOrEmpty(t.VisualScene)))
                throw new InvalidOperationException("S4_AUTHORED_MANIFEST_INVALID");
            var installed = new HashSet<string>(parsed.BuildScenes, StringComparer.Ordinal);
            if (!installed.Contains(gameObject.scene.path)) throw new InvalidOperationException("S4_DERIVATIVE_BOOTSTRAP_NOT_DECLARED");
            foreach (var tile in parsed.Surface.Tiles)
                if (!installed.Contains(tile.CollisionScene) || !installed.Contains(tile.VisualScene) ||
                    !Application.CanStreamedLevelBeLoaded(tile.CollisionScene) || !Application.CanStreamedLevelBeLoaded(tile.VisualScene))
                    throw new InvalidOperationException("S4_AUTHORED_SCENES_NOT_INSTALLED");
            // Старый generic Python bootstrap/global inventory не участвует в S4. Любое его присутствие — blocker.
            foreach (var scene in Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt))
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.GetComponentsInChildren<PrototypeWorldState>(true).Length != 0 ||
                        root.GetComponentsInChildren<MonoBehaviour>(true).Any(b => b != null && b.GetType().FullName == "DevGame.Prototype.Composition.PrototypeBootstrap"))
                        throw new InvalidOperationException("S4_LEGACY_GLOBAL_GROUND_PROJECTION_FORBIDDEN");
                    // В bootstrap остаются services/ссылки; единственный static collision owner — tile loader.
                    foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                        if (collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy)
                            throw new InvalidOperationException("S4_LEGACY_BOOTSTRAP_COLLISION_PRESENT");
                }
            Surface = GetComponent<S4SurfaceStreaming>() ?? gameObject.AddComponent<S4SurfaceStreaming>();
            Surface.Initialize(parsed.Surface, world, dedicated); // ДО restore motors/physics users.
            manifest = parsed; WorldId = world; Revision = parsed.Revision; ManifestSha256 = digest;
            GeometryGeneration = Guid.NewGuid().ToString("N"); Initialized = true;
            // Controller сохраняется вместе с AsyncOperation, в том числе при смене bootstrap scene.
            DontDestroyOnLoad(gameObject);
        }
        public Vector3 InitialArrival()
        {
            if (!Initialized || string.IsNullOrWhiteSpace(InitialArrivalAnchorId) || manifest.Anchors == null)
                throw new InvalidOperationException("S4_AUTHORED_ARRIVAL_REQUIRED");
            var found = manifest.Anchors.Where(a => a != null && a.Id == InitialArrivalAnchorId).ToArray();
            if (found.Length != 1 || !found[0].GeometricallyMeasured || found[0].Kind != "player-arrival-candidate" ||
                !manifest.Surface.Tiles.Any(t => t.CollisionScene == found[0].CollisionScene))
                throw new InvalidOperationException("S4_AUTHORED_ARRIVAL_INVALID");
            return found[0].Position;
        }
        public bool CollisionReady(string space, Vector3 point, float radius)
        {
            if (!Initialized || Stopping) return false;
            if (space == S4InterestIndex.Surface) return Surface.IsCollisionReady(point, radius);
            if (!TryRoom(space, out var room)) return false;
            return GetComponent<S3WorldPresentation>()?.IsRoomCollisionReady(room, point, radius) ?? false;
        }
        public void Pin(Guid id, string space, Vector3 point, float radius)
        {
            if (!Initialized || Stopping) throw new InvalidOperationException("S4_BOOTSTRAP_NOT_RUNNING");
            if (space == S4InterestIndex.Surface) Surface.PinCollision(id, point, radius);
            else if (!TryRoom(space, out _)) throw new InvalidOperationException("S4_PHYSICS_SPACE");
        }
        public void Release(Guid id) { if (Surface != null) Surface.ReleasePin(id); }
        public IPrototypeWorldStreaming ForSpace(Func<string> authoritativeSpace) => new ScopedStreaming(this, authoritativeSpace);
        public void BeginShutdown()
        {
            if (Stopping) return; Stopping = true;
            if (Surface != null) Surface.BeginShutdown();
        }
        void OnDestroy()
        {
            if (Surface != null && Initialized && !IsShutdownComplete)
                Debug.LogError("S4_CONTROLLER_DESTROYED_BEFORE_ASYNC_UNLOAD_COMPLETE");
        }
        public static string Space(Guid room) => room == Guid.Empty ? S4InterestIndex.Surface : "bunker:" + room.ToString("N");
        public static bool TryRoom(string space, out Guid room)
        { room = Guid.Empty; return space != null && space.StartsWith("bunker:", StringComparison.Ordinal) && Guid.TryParseExact(space.Substring(7), "N", out room) && room != Guid.Empty; }
        static bool HashText(string value) => value != null && value.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        sealed class ScopedStreaming : IPrototypeWorldStreaming
        {
            readonly S4WorldBootstrap owner; readonly Func<string> scope;
            public ScopedStreaming(S4WorldBootstrap owner, Func<string> scope) { this.owner = owner; this.scope = scope ?? throw new ArgumentNullException(nameof(scope)); }
            public bool IsCollisionReady(Vector3 point, float radius) => owner != null && owner.CollisionReady(scope(), point, radius);
            // Пользователь не может перезаписать общий список targets или остановить чужие physics users.
            public void SetTargets(IReadOnlyList<Transform> values) { }
            public void BeginShutdown() { }
            public bool IsShutdownComplete => owner == null || owner.IsShutdownComplete;
        }
    }
}
''')
new(RT+'S4WorldClientLifecycle.cs',r'''using System;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    public sealed class S4WorldClientLifecycle : MonoBehaviour
    {
        S1Game game; S4WorldBootstrap content;
        string admission, challenge;
        ulong generation, positionRevision;
        Guid pin;
        Vector3 destination;
        bool pending;
        double deadline, nextAck;
        IPrototypeWorldStreaming scoped;
        readonly List<Transform> targets = new List<Transform>(1);
        public string CurrentSpace { get; private set; }
        public IPrototypeWorldStreaming Streaming => scoped;
        public void Bind(S1Game owner, Guid world, string currentAdmission)
        {
            if (game != null) throw new InvalidOperationException("S4_CLIENT_ALREADY_BOUND");
            game = owner; content = game.GetComponent<S4WorldBootstrap>(); admission = currentAdmission;
            if (game.IsDedicated || game.Network.IsServer || content == null || !content.Initialized || content.WorldId != world || string.IsNullOrEmpty(admission))
                throw new InvalidOperationException("S4_CLIENT_CONTENT_NOT_BOUND");
            scoped = content.ForSpace(() => CurrentSpace);
            game.Network.CustomMessagingManager.RegisterNamedMessageHandler("s4-world-offer", ReceiveOffer);
        }
        void ReceiveOffer(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || reader.Length - reader.Position > 24576) return;
            try
            {
                reader.ReadValueSafe(out string json); var value = JObject.Parse(json);
                if ((string)value["world"] != content.WorldId.ToString("D") || (string)value["revision"] != content.Revision ||
                    (string)value["manifest"] != content.ManifestSha256 || (string)value["admission"] != admission ||
                    !Guid.TryParseExact((string)value["challenge"], "N", out var nonce) || nonce == Guid.Empty ||
                    (ulong?)value["generation"] is not ulong current || current == 0 ||
                    (ulong?)value["positionRevision"] is not ulong revision || revision == 0)
                    throw new InvalidOperationException("S4_CLIENT_WORLD_CONTENT_MISMATCH");
                if (generation != 0 && current != generation) throw new InvalidOperationException("S4_CLIENT_ADMISSION_CHANGED");
                if (revision < positionRevision) return;
                if (revision == positionRevision)
                {
                    if (challenge != nonce.ToString("N")) throw new InvalidOperationException("S4_CLIENT_CHALLENGE_CHANGED");
                    return; // Update повторяет тот же ACK; старый offer не сбрасывает deadline/lease.
                }
                string space = (string)value["space"];
                if (space != S4InterestIndex.Surface && !S4WorldBootstrap.TryRoom(space, out _)) throw new InvalidOperationException("S4_CLIENT_SPACE");
                var point = value["position"]?.ToObject<Vector3>() ?? throw new InvalidOperationException("S4_CLIENT_POSITION");
                if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z)) throw new InvalidOperationException("S4_CLIENT_POSITION");
                var rooms = GetComponent<S3WorldPresentation>() ?? gameObject.AddComponent<S3WorldPresentation>();
                rooms.ConfigureS4RoomScope(content.WorldId, (string)value["geometryGeneration"]);
                if (value["room"] is JObject room) rooms.ApplyRooms(new[] { room.ToObject<S3StorageBunker>() });
                if (pin != Guid.Empty) content.Release(pin);
                pin = Guid.NewGuid(); content.Pin(pin, space, point, 2);
                generation = current; positionRevision = revision; challenge = nonce.ToString("N");
                CurrentSpace = space; destination = point; pending = true;
                deadline = Time.realtimeSinceStartupAsDouble + 40; nextAck = 0;
            }
            catch (Exception) { Fail("S4_CLIENT_WORLD_CONTENT_REJECTED"); }
        }
        void Update()
        {
            if (game == null || !game.Network.IsConnectedClient || content.Stopping) return;
            targets.Clear();
            var player = game.LocalPlayer;
            if (player != null && CurrentSpace == S4InterestIndex.Surface) targets.Add(player.transform);
            content.Surface.SetTargets(targets);
            if (pending && !content.CollisionReady(CurrentSpace, destination, 2))
            {
                if (!string.IsNullOrEmpty(content.Surface.Failure) || Time.realtimeSinceStartupAsDouble > deadline) Fail("S4_CLIENT_COLLISION_NOT_READY");
                return;
            }
            if (challenge == null || Time.realtimeSinceStartupAsDouble < nextAck) return;
            pending = false; nextAck = Time.realtimeSinceStartupAsDouble + 1;
            var reply = new JObject { ["world"] = content.WorldId.ToString("D"), ["revision"] = content.Revision,
                ["manifest"] = content.ManifestSha256, ["admission"] = admission, ["challenge"] = challenge,
                ["generation"] = generation, ["positionRevision"] = positionRevision };
            string json = reply.ToString(Newtonsoft.Json.Formatting.None);
            using (var writer = new FastBufferWriter(json.Length * 2 + 32, Allocator.Temp))
            { writer.WriteValueSafe(json); game.Network.CustomMessagingManager.SendNamedMessage("s4-world-accept", NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced); }
            // Сохраняем destination pin до появления/реального прибытия local transform и смены targets.
            if (pin != Guid.Empty && player != null && (player.transform.position - destination).sqrMagnitude < 4 && content.CollisionReady(CurrentSpace, player.transform.position, 1))
            { content.Release(pin); pin = Guid.Empty; }
        }
        void Fail(string code) { game.Status = code; Debug.LogError(code); game.BeginShutdown(); }
        public void StopUsers()
        {
            pending = false; challenge = null;
            if (pin != Guid.Empty) content?.Release(pin); pin = Guid.Empty;
            if (game != null && game.Network.CustomMessagingManager != null)
                game.Network.CustomMessagingManager.UnregisterNamedMessageHandler("s4-world-offer");
        }
    }
}
''')
new(SV+'S4WorldLifecycleServer.cs',r'''using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevGame.Prototype.Core;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4Peer
        {
            public ulong Client, Generation, PositionRevision;
            public Session Session;
            public Guid Pin;
            public GameObject ArrivalReservation;
            public string Challenge, Space;
            public Vector3 Destination;
            public bool Offered, Accepted;
            public double Deadline, NextOffer;
        }
        public sealed class S4ActorRegistration
        {
            internal NetworkObject Object;
            internal S4NetworkInterest.Publication Publication;
            internal Func<string> Space;
            internal Func<ulong?> Owner;
            internal Action StopPhysics;
            internal bool PinOwner;
        }
        sealed class S4PendingPin { public Guid Id; public double Expires; }
        readonly Dictionary<Session,S4Peer> s4Peers = new Dictionary<Session,S4Peer>();
        readonly Dictionary<NetworkObject,S4ActorRegistration> s4Publications = new Dictionary<NetworkObject,S4ActorRegistration>();
        readonly Dictionary<string,S4PendingPin> s4PendingDestinations = new Dictionary<string,S4PendingPin>(StringComparer.Ordinal);
        readonly Dictionary<Guid,List<Guid>> s4RequestPins = new Dictionary<Guid,List<Guid>>();
        readonly List<Transform> s4PhysicsTargets = new List<Transform>();
        readonly List<S4ActorRegistration> s4PublicationScratch = new List<S4ActorRegistration>();
        readonly List<Session> s4PeerScratch = new List<Session>();
        S4NetworkInterest s4Interest;
        ulong s4ObserverSerial, s4ObjectSerial;
        double s4NextInterest;
        int s4Capacity = 500;
        S4WorldBootstrap S4Content => game.GetComponent<S4WorldBootstrap>();
        int S4AdmissionLimit => S4WorldEnabled ? s4Capacity : 50;
        int S4SpawnSlotLimit => S4WorldEnabled ? checked(s4Capacity * 2) : 100;
        Guid CurrentBunkerId(S3Realm realm, Guid character) => realm?.Storage?.Visits.SingleOrDefault(v => v.CharacterId == character)?.BunkerId ?? Guid.Empty;
        string S4CharacterSpace(Guid character) => S4WorldBootstrap.Space(CurrentBunkerId(s3Realm, character));
        static S4InterestPosition S4Position(Transform value) => new S4InterestPosition(value.position.x, value.position.y, value.position.z);
        bool S4LiveAdmission(ulong client, Session session)
        {
            return !stopping && session != null && !session.Closing && !session.Detached && session.State != null &&
                session.Authority != null && session.Authority.IsActive(Time.realtimeSinceStartupAsDouble) &&
                sessions.TryGetValue(client,out var current) && ReferenceEquals(current,session) &&
                game.Network.ConnectedClients.ContainsKey(client) && (string)session.Ticket?["server_id"] == serverId;
        }
        void InitializeS4WorldLifecycle()
        {
            if (!S4WorldEnabled) return;
            if (!int.TryParse(Environment.GetEnvironmentVariable("DEVGAME_S4_CAPACITY") ?? "500", out s4Capacity) || s4Capacity < 1 || s4Capacity > 1000)
                throw new InvalidOperationException("S4_CONFIGURED_CAPACITY_INVALID");
            (S4Content ?? throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(worldId,true);
        }
        void ActivateS4WorldInterest()
        {
            if (!S4WorldEnabled) return;
            // NGO2.13.3: dedicated уже StartServer; ни одного avatar/vehicle ещё не опубликовано.
            s4Interest = new S4NetworkInterest(game.Network,worldId,(observer,entity) =>
                sessions.TryGetValue(observer.ClientId,out var session) && S4LiveAdmission(observer.ClientId,session) &&
                s4Peers.TryGetValue(session,out var peer) && peer.Accepted && peer.Generation == observer.Generation &&
                entity.WorldId == worldId, code => Debug.LogError(code));
            game.Network.CustomMessagingManager.RegisterNamedMessageHandler("s4-world-accept",AcceptS4WorldContent);
        }
        S4Peer S4PeerFor(ulong client, Session session)
        {
            if (!s4Peers.TryGetValue(session,out var peer))
            {
                peer = new S4Peer { Client=client, Session=session, Generation=checked(++s4ObserverSerial) };
                if (peer.Generation == 0) throw new InvalidOperationException("S4_OBSERVER_GENERATION_OVERFLOW");
                s4Peers.Add(session,peer);
            }
            else if (peer.Client != client) throw new InvalidOperationException("S4_OBSERVER_PEER_REUSED");
            return peer;
        }
        void BeginS4PlayerConnection(ulong client, Session session)
        {
            var peer=S4PeerFor(client,session);
            OfferS4Position(peer,new Vector3(session.State.X,session.State.Y,session.State.Z),S4CharacterSpace(session.Character));
        }
        void OfferS4Position(S4Peer peer, Vector3 position, string space)
        {
            if (peer.Pin != Guid.Empty) S4Content.Release(peer.Pin);
            peer.Pin=Guid.NewGuid();S4Content.Pin(peer.Pin,space,position,2);
            peer.PositionRevision=checked(peer.PositionRevision+1);peer.Challenge=Guid.NewGuid().ToString("N");
            peer.Destination=position;peer.Space=space;peer.Accepted=false;peer.Offered=true;
            peer.Deadline=Time.realtimeSinceStartupAsDouble+45;peer.NextOffer=0;
            SendS4WorldOffer(peer);
        }
        void SendS4WorldOffer(S4Peer peer)
        {
            if (!S4LiveAdmission(peer.Client,peer.Session)) return;
            peer.NextOffer=Time.realtimeSinceStartupAsDouble+1;
            var offer=new JObject { ["world"]=worldId.ToString("D"),["revision"]=S4Content.Revision,["manifest"]=S4Content.ManifestSha256,
                ["admission"]=DevGame.S2.Communication.S2Communication.AdmissionScope((string)peer.Session.Ticket["session_id"],(string)peer.Session.Ticket["generation"]),
                ["challenge"]=peer.Challenge,["generation"]=peer.Generation,["positionRevision"]=peer.PositionRevision,
                ["geometryGeneration"]=s4WorldBoot.ToString("N"),["space"]=peer.Space,["position"]=JObject.FromObject(peer.Destination) };
            if (S4WorldBootstrap.TryRoom(peer.Space,out var roomId))
                offer["room"]=S3ProjectRoom(s3Realm.Storage.Bunkers.Single(b=>b.Id==roomId)); // Только геометрия текущего instance.
            string json=offer.ToString(Newtonsoft.Json.Formatting.None);
            using(var writer=new FastBufferWriter(json.Length*2+32,Allocator.Temp))
            { writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s4-world-offer",peer.Client,writer,NetworkDelivery.ReliableSequenced); }
        }
        void AcceptS4WorldContent(ulong sender,FastBufferReader reader)
        {
            if (reader.Length-reader.Position>4096 || !sessions.TryGetValue(sender,out var session) || !S4LiveAdmission(sender,session) ||
                !s4Peers.TryGetValue(session,out var peer) || !peer.Offered) return;
            try
            {
                reader.ReadValueSafe(out string json);var value=JObject.Parse(json);
                string admission=DevGame.S2.Communication.S2Communication.AdmissionScope((string)session.Ticket["session_id"],(string)session.Ticket["generation"]);
                if ((string)value["world"]!=worldId.ToString("D") || (string)value["revision"]!=S4Content.Revision ||
                    (string)value["manifest"]!=S4Content.ManifestSha256 || (string)value["admission"]!=admission ||
                    (string)value["challenge"]!=peer.Challenge || (ulong?)value["generation"]!=peer.Generation ||
                    (ulong?)value["positionRevision"]!=peer.PositionRevision) return; // Старый/случайный ready не допускается.
                peer.Accepted=true;
                // Не переносим/не двигаем/не выставляем Ready из ACK: серверная collision/restore обязательна отдельно.
            }
            catch(Exception) { game.Network.DisconnectClient(sender,"S4_WORLD_CONTENT_INVALID_ACK"); }
        }
        IPrototypeWorldStreaming S4StreamingFor(Session session)
        {
            return S4Content.ForSpace(()=>s4Peers.TryGetValue(session,out var peer)&&peer.Accepted?S4CharacterSpace(session.Character):"pending");
        }
        void CompleteS4AvatarSpawn(ulong client,Session session,S4NetworkInterest.Publication prepared)
        {
            var network=session.Player.GetComponent<NetworkObject>();
            var tracked=new S4ActorRegistration { Object=network,Publication=prepared,Space=()=>S4CharacterSpace(session.Character),
                Owner=()=>S4LiveAdmission(client,session)?client:(ulong?)null,PinOwner=true,StopPhysics=()=> { if(session.Player!=null&&session.Player.IsSpawned)session.Player.Avatar.StopServerSimulation(); } };
            CompleteS4Registration(tracked);
            session.Player.S4WorldSpace.Value=new FixedString64Bytes(tracked.Space());
        }
        // Реальный callable путь для будущих NPC/props. Root передаёт server scope/transform; не данные client intent.
        // Вызывать после collision-ready и подготовки physics, ДО network Spawn. Callback выполняет настоящий Spawn.
        public S4ActorRegistration PublishS4Actor(NetworkObject value,Func<string> authoritativeSpace,Action<NetworkObject> spawn,Action stopPhysics)
        {
            if (!S4WorldEnabled || s4Interest==null || value==null || authoritativeSpace==null || spawn==null || stopPhysics==null ||
                !S4Content.CollisionReady(authoritativeSpace(),value.transform.position,2)) throw new InvalidOperationException("S4_ACTOR_PHYSICS_NOT_READY");
            if(s4Publications.ContainsKey(value)||s4Publications.Count>=16384)throw new InvalidOperationException("S4_ACTOR_REGISTRATION_LIMIT");
            var tracked=new S4ActorRegistration { Object=value,Space=authoritativeSpace,StopPhysics=stopPhysics,Publication=s4Interest.PrepareSpawn(value) };
            bool complete=false;
            try { spawn(value);CompleteS4Registration(tracked);complete=true;return tracked; }
            catch { if(value.IsSpawned)value.Despawn(false);if(complete)ForgetS4Despawn(value);else s4Interest.AbortUnspawned(tracked.Publication);throw; }
        }
        void CompleteS4Registration(S4ActorRegistration tracked)
        {
            if(s4Publications.Count>=16384)throw new InvalidOperationException("S4_ACTOR_REGISTRATION_LIMIT");
            s4Interest.CompleteSpawn(tracked.Publication,checked(++s4ObjectSerial),tracked.Space(),S4Position(tracked.Object.transform),
                S4InterestPolicy.NearbyShell,tracked.Owner?.Invoke(),tracked.PinOwner&&tracked.Owner?.Invoke()!=null);
            s4Publications.Add(tracked.Object,tracked);
        }
        void SpawnS4VehicleNetworkObject(S4LiveVehicle live)
        {
            if(!S4WorldEnabled){live.Network.Spawn(false);return;}
            // PrepareSpawn заменяет старый callback только S4. Владение машиной не даёт дальнюю телеметрию.
            live.Network.CheckObjectVisibility=null;
            PublishS4Actor(live.Network,()=>S4InterestIndex.Surface,n=>n.Spawn(false),()=>live.Motor.UnbindServer());
        }
        void ForgetS4Despawn(NetworkObject value)
        {
            if (!S4WorldEnabled || s4Interest==null || !s4Publications.TryGetValue(value,out var tracked)) return;
            s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(value);
        }
        public void DespawnS4Actor(S4ActorRegistration actor,bool destroy)
        {
            if(actor==null||!s4Publications.TryGetValue(actor.Object,out var current)||!ReferenceEquals(actor,current))throw new InvalidOperationException("S4_ACTOR_REGISTRATION_STALE");
            actor.StopPhysics();actor.Object.Despawn(destroy);ForgetS4Despawn(actor.Object);
        }
        void RefreshS4WorldLifecycle(bool immediate=false)
        {
            if(!S4WorldEnabled||s4Interest==null||stopping)return;
            double now=Time.realtimeSinceStartupAsDouble;
            if(!immediate&&now<s4NextInterest)return;s4NextInterest=now+.2;
            s4PeerScratch.Clear();s4PeerScratch.AddRange(s4Peers.Keys);
            foreach(var session in s4PeerScratch)
            {
                var peer=s4Peers[session];
                if(!S4LiveAdmission(peer.Client,session))
                {
                    if(!game.Network.ConnectedClients.ContainsKey(peer.Client))s4Interest.ForgetDisconnected(peer.Client,peer.Generation);
                    if(!sessions.Values.Contains(session)){ReleaseS4Peer(peer);s4Peers.Remove(session);}continue;
                }
                if(!peer.Offered)continue;
                if(!peer.Accepted)
                {
                    if(now>peer.Deadline||!string.IsNullOrEmpty(S4Content.Surface.Failure)){game.Network.DisconnectClient(peer.Client,"S4_WORLD_COLLISION_NOT_READY");continue;}
                    if(now>=peer.NextOffer)SendS4WorldOffer(peer);
                }
                if(peer.Accepted&&(peer.Pin==Guid.Empty||S4Content.CollisionReady(peer.Space,peer.Destination,2)))
                {
                    if(session.Player==null||!session.Player.IsSpawned)
                    {
                        if(peer.ArrivalReservation!=null){foreach(var c in peer.ArrivalReservation.GetComponents<Collider>())c.enabled=false;Destroy(peer.ArrivalReservation);peer.ArrivalReservation=null;}
                        PublishConnectedPlayer(peer.Client,session);
                    }
                    if(session.Player!=null&&session.Player.IsSpawned)
                    {
                        s4Interest.UpdateObserver(peer.Client,peer.Generation,S4CharacterSpace(session.Character),S4Position(session.Player.transform),400,450);
                        if(peer.Pin!=Guid.Empty){S4Content.Release(peer.Pin);peer.Pin=Guid.Empty;}
                    }
                }
            }
            s4PublicationScratch.Clear();s4PublicationScratch.AddRange(s4Publications.Values);
            foreach(var tracked in s4PublicationScratch)
            {
                if(tracked.Object==null||!tracked.Object.IsSpawned){s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(tracked.Object);continue;}
                var owner=tracked.Owner?.Invoke();
                s4Interest.UpdateObject(tracked.Publication,tracked.Space(),S4Position(tracked.Object.transform),S4InterestPolicy.NearbyShell,owner,tracked.PinOwner&&owner.HasValue);
            }
            UpdateS4PhysicsTargets();
            s4Interest.RefreshAll(); // hide → show → commit, любые NGO failures внутри отключают peer.
            foreach(var key in s4PendingDestinations.Where(p=>p.Value.Expires<now).Select(p=>p.Key).ToArray())
            {S4Content.Release(s4PendingDestinations[key].Id);s4PendingDestinations.Remove(key);}
        }
        void UpdateS4PhysicsTargets()
        {
            if(!S4WorldEnabled)return;s4PhysicsTargets.Clear();
            // Retained disconnected avatar не удаляется и не перестаёт удерживать поверхность.
            foreach(var session in sessions.Values)if(session.Player!=null&&S4CharacterSpace(session.Character)==S4InterestIndex.Surface)s4PhysicsTargets.Add(session.Player.transform);
            foreach(var live in s4LiveVehicles.Values)if(live.Object!=null)s4PhysicsTargets.Add(live.Object.transform);
            foreach(var tracked in s4Publications.Values)
                if(tracked.Object!=null&&tracked.Object.GetComponent<S1Player>()==null&&tracked.Object.GetComponent<S4VehicleReplica>()==null&&tracked.Space()==S4InterestIndex.Surface)s4PhysicsTargets.Add(tracked.Object.transform);
            S4Content.Surface.SetTargets(s4PhysicsTargets);
        }
        void ReleaseS4Peer(S4Peer peer)
        {
            if(peer.Pin!=Guid.Empty)S4Content.Release(peer.Pin);peer.Pin=Guid.Empty;
            if(peer.ArrivalReservation!=null){foreach(var c in peer.ArrivalReservation.GetComponents<Collider>())c.enabled=false;Destroy(peer.ArrivalReservation);peer.ArrivalReservation=null;}
        }
        async Task WaitS4Collision(Guid pin,string space,Vector3 position,float radius,double maximumSeconds=30)
        {
            S4Content.Pin(pin,space,position,radius);double until=Time.realtimeSinceStartupAsDouble+maximumSeconds;
            while(!S4Content.CollisionReady(space,position,radius))
            {
                if(stopping||S4Content.Stopping)throw new OperationCanceledException();
                if(!string.IsNullOrEmpty(S4Content.Surface.Failure)||Time.realtimeSinceStartupAsDouble>until)throw new InvalidOperationException("S4_COLLISION_CONTENT_NOT_READY");
                await Task.Delay(25,lifetime.Token);
            }
        }
        async Task<Vector3> ChooseS4InitialArrival(ulong client,Session session)
        {
            var peer=S4PeerFor(client,session);var anchor=S4Content.InitialArrival();var pin=Guid.NewGuid();
            try
            {
                await WaitS4Collision(pin,S4InterestIndex.Surface,anchor,10,12);Physics.SyncTransforms();
                // Только измеренная authored площадка, реальные опоры/свободная капсула; слот не превращается в координату.
                for(int ring=0;ring<=5;ring++)for(int sector=0;sector<(ring==0?1:12);sector++)
                {
                    float angle=sector*Mathf.PI/6;var near=anchor+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(ring*1.4f);
                    if(!Physics.Raycast(near+Vector3.up*2,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||hit.normal.y<.7f)continue;
                    var foot=hit.point+Vector3.up*.09f;
                    if(Physics.OverlapCapsule(foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.32f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).Length!=0)continue;
                    var reserve=new GameObject("Резерв authored S4 arrival");reserve.transform.position=foot+Vector3.up*.9f;
                    var capsule=reserve.AddComponent<CapsuleCollider>();capsule.height=1.8f;capsule.radius=.32f;
                    peer.ArrivalReservation=reserve;peer.Pin=pin;pin=Guid.Empty;return foot;
                }
                throw new InvalidOperationException("S4_AUTHORED_ARRIVAL_OCCUPIED");
            }
            finally{if(pin!=Guid.Empty)S4Content.Release(pin);}
        }
        // Не-async caller может запросить preload, но не получает ready. Pin переживает отказ до следующего retry/TTL.
        bool RequireS4Destination(S3Work work,Guid character,Guid room,Vector3 point,float radius)
        {
            if(!S4WorldEnabled)return true;
            string space=S4WorldBootstrap.Space(room);
            string key=character.ToString("N")+":"+space+":"+point.x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+point.y.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+":"+point.z.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            if(!s4PendingDestinations.TryGetValue(key,out var pin))
            {
                if(s4PendingDestinations.Count>=4096)throw new InvalidOperationException("S4_DESTINATION_PRELOAD_LIMIT");
                pin=new S4PendingPin{Id=Guid.NewGuid()};s4PendingDestinations.Add(key,pin);
            }
            pin.Expires=Time.realtimeSinceStartupAsDouble+30;S4Content.Pin(pin.Id,space,point,radius);
            if(!S4Content.CollisionReady(space,point,radius))return false;
            if(!work.S4CollisionPins.Contains(pin.Id))work.S4CollisionPins.Add(pin.Id);
            return true;
        }
        void ReleaseS4WorkPins(S3Work work)
        {
            if(!S4WorldEnabled||work==null)return;UpdateS4PhysicsTargets();
            foreach(var pin in work.S4CollisionPins){S4Content.Release(pin);foreach(var key in s4PendingDestinations.Where(p=>p.Value.Id==pin).Select(p=>p.Key).ToArray())s4PendingDestinations.Remove(key);}
            work.S4CollisionPins.Clear();
        }
        // До s3Lane и до immutable transaction: ожидание контента не блокирует atomic world frames.
        async Task<bool> PrepareS4RequestPhysics(Session actor,Guid operation,JObject request)
        {
            if(!S4WorldEnabled)return true;
            if(s4RequestPins.ContainsKey(operation))return false; // SAME op уже удерживает собственные pins/ожидание.
            var pins=new List<Guid>();s4RequestPins.Add(operation,pins);
            try
            {
                string action=(string)request["action"];var args=S3Args(request);var targets=new List<(Vector3 Point,Guid Room)>();
                if(action=="spawn-select")
                {
                    string id=(string)args["point"]??"camp";
                    if(id=="continue")targets.Add((new Vector3(actor.State.X,actor.State.Y,actor.State.Z),CurrentBunkerId(s3Realm,actor.Character)));
                    else
                    {
                        var chars=new Dictionary<Guid,ExpeditionState>{{actor.Character,actor.State}};var settings=SpawnSettings(s3Realm,actor.Character,chars);
                        var selection=S3SpawnRules.ResolveSelection(s3Realm.Spawn,s3Realm.Society,actor.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),id,(string)args["kit"]??"base",SpawnAccess(s3Realm,actor.Character,actor.State),settings);
                        foreach(var point in new[]{selection.Point}.Concat(selection.BaseAlternatives).GroupBy(p=>p.Id).Select(g=>g.First()))targets.Add((new Vector3(point.X,point.Y,point.Z),point.BunkerId));
                    }
                }
                if(action=="storage")
                {
                    var settings=StorageSettings(s3Realm,new Dictionary<Guid,ExpeditionState>{{actor.Character,actor.State}});
                    var command=S3Enum<S3StorageAction>(args,"command");
                    if(command==S3StorageAction.EnterBunker)
                    {
                        var room=s3Realm.Storage.Bunkers.Single(b=>b.Id==S3Id(args,"bunker"));
                        if(!S3StorageRules.CanEnter(s3Realm.Society,s3Realm.Storage,room,actor.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds()))throw new InvalidOperationException("Нет доступа к помещению");
                        var p=S3StorageRules.InteriorPoint(room,settings.Entrances.Single(e=>e.Id==room.EntranceId).Interior);targets.Add((new Vector3(p.X,p.Y,p.Z),room.Id));
                    }
                    if(command==S3StorageAction.ExitBunker)
                    {var p=s3Realm.Storage.Visits.Single(v=>v.CharacterId==actor.Character).Outside;targets.Add((new Vector3(p.X,p.Y,p.Z),Guid.Empty));}
                    if(command==S3StorageAction.Travel)
                    {var p=settings.Routes.Single(r=>r.Id==(string)args["route"]).Destinations.Single(d=>d.Id==(string)args["destination"]&&d.Enabled).Position;targets.Add((new Vector3(p.X,p.Y,p.Z),Guid.Empty));}
                }
                if(targets.Count>16)throw new InvalidOperationException("S4_DESTINATION_REQUEST_LIMIT");
                foreach(var target in targets){Guid pin=Guid.NewGuid();pins.Add(pin);await WaitS4Collision(pin,S4WorldBootstrap.Space(target.Room),target.Point,6);}
                if(actor.Closing||actor.Authority==null||!actor.Authority.IsActive(Time.realtimeSinceStartupAsDouble))throw new InvalidOperationException("Сессия завершена до загрузки назначения");
                return true;
            }
            catch(Exception e)
            {
                ReleaseS4RequestPhysics(operation);SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["error"]=e is OperationCanceledException?"Загрузка назначения прервана":"Назначение ещё не готово. Повторите позже"});return false;
            }
        }
        void ReleaseS4RequestPhysics(Guid operation)
        {
            if(!S4WorldEnabled||!s4RequestPins.TryGetValue(operation,out var pins))return;
            UpdateS4PhysicsTargets();foreach(var pin in pins)S4Content.Release(pin);s4RequestPins.Remove(operation);
        }
        void CompleteS4WorldTransfer(S3Work work)
        {
            if(!S4WorldEnabled)return;
            foreach(var session in work.Sessions.Where(s=>s.Player!=null))
            {
                string space=S4CharacterSpace(session.Character);session.Player.S4WorldSpace.Value=new FixedString64Bytes(space);
                var previous=ExpeditionState.Decode(work.Before[session.Character]);var next=session.State;
                if((new Vector3(next.X,next.Y,next.Z)-new Vector3(previous.X,previous.Y,previous.Z)).sqrMagnitude>.01f ||
                    CurrentBunkerId(work.Realm,session.Character)!=CurrentBunkerIdFromBefore(work,session.Character))
                {
                    if(s4Peers.TryGetValue(session,out var peer)&&S4LiveAdmission(peer.Client,session))OfferS4Position(peer,new Vector3(next.X,next.Y,next.Z),space);
                }
            }
            UpdateS4PhysicsTargets();RefreshS4WorldLifecycle(true);
        }
        Guid CurrentBunkerIdFromBefore(S3Work work,Guid character) => work.S4BeforeRooms.TryGetValue(character,out var room)?room:Guid.Empty;
        bool PrepareS4ProjectileSweep(Round round,Vector3 delta)
        {
            if(!S4WorldEnabled)return true;
            if(round.CollisionPin==Guid.Empty)round.CollisionPin=Guid.NewGuid();
            Vector3 center=round.Position+delta*.5f;float radius=delta.magnitude*.5f+.15f;
            S4Content.Pin(round.CollisionPin,round.Space,center,radius);
            if(S4Content.CollisionReady(round.Space,center,radius)){round.StreamingBlockedAt=0;return true;}
            if(round.StreamingBlockedAt==0)round.StreamingBlockedAt=Time.realtimeSinceStartupAsDouble;
            if(!string.IsNullOrEmpty(S4Content.Surface.Failure)||Time.realtimeSinceStartupAsDouble-round.StreamingBlockedAt>5)
            {Debug.LogError("S4_PROJECTILE_COLLISION_UNAVAILABLE");CombatPersistenceFailed=true;}
            return false;
        }
        void RemoveRoundAt(int index)
        {if(S4WorldEnabled&&rounds[index].CollisionPin!=Guid.Empty)S4Content.Release(rounds[index].CollisionPin);rounds.RemoveAt(index);}
        async Task DrainS4SurfaceAfterUsersStopped()
        {
            if(!S4WorldEnabled)return;
            foreach(var tracked in s4Publications.Values)tracked.StopPhysics?.Invoke();
            foreach(var round in rounds)if(round.CollisionPin!=Guid.Empty)S4Content.Release(round.CollisionPin);rounds.Clear();
            foreach(var peer in s4Peers.Values)ReleaseS4Peer(peer);
            S4Content.BeginShutdown();
            // Нет timeout→ready и Destroy(controller): неотменяемая AsyncOperation остаётся с живым owner.
            while(!S4Content.IsShutdownComplete)await Task.Delay(25);
        }
    }
}
''')
p=SV+'S1Dedicated.cs';s=read_target(p)
s=replace(s,'public double BlockedAt; public S3WeaponProfile Profile;','public double BlockedAt, StreamingBlockedAt; public Guid CollisionPin; public string Space; public S3WeaponProfile Profile;')
s=replace(s,'            try {\n                field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token);','            try {\n                InitializeS4WorldLifecycle();\n                field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token);')
s=replace(s,'                ActivateS4Vehicles();','                ActivateS4WorldInterest();\n                ActivateS4Vehicles();')
s=replace(s,'sessions.Values.Count(s=>!s.Closing) >= 50','sessions.Values.Count(s=>!s.Closing) >= S4AdmissionLimit')
s=replace(s,'Enumerable.Range(0,100)','Enumerable.Range(0,S4SpawnSlotLimit)')
s=replace(s,'Vector3 spawn = new Vector3(-4+2*(session.SpawnSlot%5),game.spawnA.position.y,-2-2*(session.SpawnSlot/5));','Vector3 spawn = S4WorldEnabled ? await ChooseS4InitialArrival(client,session) : new Vector3(-4+2*(session.SpawnSlot%5),game.spawnA.position.y,-2-2*(session.SpawnSlot/5));')
s=replace(s,'ExpeditionState.Create(session.Character, spawn.x, spawn.y + .15f, spawn.z)','ExpeditionState.Create(session.Character, spawn.x, S4WorldEnabled ? spawn.y : spawn.y + .15f, spawn.z)')
s=replace(s,'            var obj = session.Player!=null?session.Player.gameObject:Instantiate(game.playerPrefab);','            if(S4WorldEnabled){BeginS4PlayerConnection(client,session);return;}\n            PublishConnectedPlayer(client,session);\n        }\n        void PublishConnectedPlayer(ulong client,Session session)\n        {\n            var obj = session.Player!=null?session.Player.gameObject:Instantiate(game.playerPrefab);')
s=replace(s,'            if(networkObject.IsSpawned)networkObject.Despawn(false);','            if(networkObject.IsSpawned){networkObject.Despawn(false);ForgetS4Despawn(networkObject);}')
s=replace(s,'            avatar.Streaming = game; avatar.Authority = session.Authority;','            avatar.Streaming = S4WorldEnabled ? S4StreamingFor(session) : game; avatar.Authority = session.Authority;')
s=replace(s,'            obj.GetComponent<NetworkObject>().SpawnAsPlayerObject(client, true);','            S4NetworkInterest.Publication publication=S4WorldEnabled?s4Interest.PrepareSpawn(networkObject):null;\n            try { networkObject.SpawnAsPlayerObject(client,true);if(S4WorldEnabled)CompleteS4AvatarSpawn(client,session,publication); }\n            catch { if(networkObject.IsSpawned){networkObject.Despawn(false);ForgetS4Despawn(networkObject);}else if(S4WorldEnabled)s4Interest.AbortUnspawned(publication);throw; }')
s=replace(s,'["capacity"] = 50','["capacity"] = S4AdmissionLimit')
s=replace(s,'SampleS4TerritoryBoundary();SetS4HostStreamingTargets();StepS4VehicleRuntime();','SampleS4TerritoryBoundary();UpdateS4PhysicsTargets();StepS4VehicleRuntime();RefreshS4WorldLifecycle();')
s=replace(s,'Profile=profile });','Space=S4WorldEnabled?S4CharacterSpace(shooter):S4InterestIndex.Surface,Profile=profile });')
s=replace(s,'Round round = rounds[i]; if(round.BlockedAt==0)round.Age += dt;','Round round = rounds[i];')
s=replace(s,'                float length = delta.magnitude;','                if(!PrepareS4ProjectileSweep(round,delta))continue;\n                if(round.BlockedAt==0)round.Age += dt;\n                float length = delta.magnitude;')
s=s.replace('rounds.RemoveAt(i)','RemoveRoundAt(i)')
s=replace(s,'s.Player.Avatar.DetachServerBody();var networkObject=s.Player.GetComponent<NetworkObject>();networkObject.DontDestroyWithOwner=true;if(networkObject.IsSpawned)networkObject.RemoveOwnership();','s.Player.Avatar.DetachServerBody();var networkObject=s.Player.GetComponent<NetworkObject>();networkObject.DontDestroyWithOwner=true;if(networkObject.IsSpawned)networkObject.RemoveOwnership();\n                RefreshS4WorldLifecycle(true);')
s=replace(s,'            if (game.Network.IsListening) game.Network.Shutdown();','            await DrainS4SurfaceAfterUsersStopped();\n            if (game.Network.IsListening) game.Network.Shutdown();')
# Храним путь ошибки S4 в safe boot diagnostics.
s=replace(s,'code.StartsWith("S3_",StringComparison.Ordinal)?code','code.StartsWith("S3_",StringComparison.Ordinal)||code.StartsWith("S4_",StringComparison.Ordinal)?code')
proposed(p,s)
p=SV+'S3WorldServer.cs';s=read_target(p)
s=replace(s,'            public List<GameObject> Reservations=new List<GameObject>();','            public List<GameObject> Reservations=new List<GameObject>();\n            public List<Guid> S4CollisionPins=new List<Guid>();\n            public Dictionary<Guid,Guid> S4BeforeRooms=new Dictionary<Guid,Guid>();')
s=replace(s,'            await s3Lane.WaitAsync(lifetime.Token);\n#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)','            if(!await PrepareS4RequestPhysics(actor,operation,request)){s3Queued--;return;}\n            await s3Lane.WaitAsync(lifetime.Token);\n#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)')
s=replace(s,'                UnlockS3Work(work);s3Lane.Release();s3Queued--;}','                UnlockS3Work(work);ReleaseS4RequestPhysics(operation);s3Lane.Release();s3Queued--;}')
s=replace(s,'                    work.Characters.Add(id,state);work.Versions.Add(id,version);work.Before.Add(id,state.Encode());','                    work.Characters.Add(id,state);work.Versions.Add(id,version);work.Before.Add(id,state.Encode());work.S4BeforeRooms[id]=CurrentBunkerId(s3Realm,id);')
s=replace(s,'AbortS4VehicleWork(work);ProjectS4VehicleSeatsAfterUnlock(work);}','AbortS4VehicleWork(work);ProjectS4VehicleSeatsAfterUnlock(work);ReleaseS4WorkPins(work);}')
s=replace(s,'            PresentS3Geometry(s3Realm);\n            SyncS3CommunicationMemberships();','            PresentS3Geometry(s3Realm);\n            CompleteS4WorldTransfer(work);\n            SyncS3CommunicationMemberships();')
proposed(p,s)
p=SV+'S3CalendarServer.cs';s=read_target(p)
s=replace(s,'S3StoragePoint around,bool searchNearby=true)','S3StoragePoint around,bool searchNearby=true,Guid destinationRoom=default)')
s=replace(s,'            Physics.SyncTransforms();\n            foreach(var offset in offsets)','            if(!RequireS4Destination(work,characterId,destinationRoom,new Vector3(around.X,around.Y,around.Z),searchNearby?6:2))return null;\n            Physics.SyncTransforms();\n            foreach(var offset in offsets)')
s=replace(s,'S3StorageRules.InteriorPoint(bunker,entrance.Interior),false)','S3StorageRules.InteriorPoint(bunker,entrance.Interior),false,bunker.Id)')
proposed(p,s)
p=SV+'S3SpawnServer.cs';s=read_target(p)
s=replace(s,'new S3StoragePoint{X=original.X,Y=original.Y,Z=original.Z},false)','new S3StoragePoint{X=original.X,Y=original.Y,Z=original.Z},false,CurrentBunkerId(work.Realm,work.Actor))')
s=replace(s,'                requested="camp";','                if(S4WorldEnabled)throw new InvalidOperationException("Сохранённая точка пока не готова. Координаты сохранены; повторите позже");\n                requested="camp";')
s=replace(s,'new S3StoragePoint{X=point.X,Y=point.Y,Z=point.Z});if(safe==null)continue;','new S3StoragePoint{X=point.X,Y=point.Y,Z=point.Z},true,point.BunkerId);if(safe==null)continue;')
proposed(p,s)
p=SV+'S4VehicleLifecycleServer.cs';s=read_target(p)
s=replace(s,'            foreach(var vehicle in s3Realm.Vehicles.Vehicles.Where(v=>v.Location==S4VehicleLocation.World))CreateS4VehicleObject(vehicle);','''            foreach(var vehicle in s3Realm.Vehicles.Vehicles.Where(v=>v.Location==S4VehicleLocation.World))
            {
                Guid pin=Guid.NewGuid();
                try
                {
                    if(S4WorldEnabled){var p=vehicle.Pose;var definition=content.Resolve(vehicle.ModelId);await WaitS4Collision(pin,S4InterestIndex.Surface,new Vector3(p.X,p.Y,p.Z),definition.IssueHalfExtents.magnitude+1);}
                    CreateS4VehicleObject(vehicle);UpdateS4PhysicsTargets();
                }
                finally{if(S4WorldEnabled)S4Content.Release(pin);}
            }''')
s=replace(s,'live.Motor.BindServer(game.Network,this,s4VehicleStreaming,live.Id);live.Network.Spawn(false);','live.Motor.BindServer(game.Network,this,s4VehicleStreaming,live.Id);SpawnS4VehicleNetworkObject(live);')
s=replace(s,'                    live.Network.Spawn(false);live.Replica.ServerBind','                    SpawnS4VehicleNetworkObject(live);live.Replica.ServerBind')
s=replace(s,'if(removed.Network.IsSpawned)removed.Network.Despawn(true);else Destroy(removed.Object);','if(removed.Network.IsSpawned){removed.Network.Despawn(true);ForgetS4Despawn(removed.Network);}else Destroy(removed.Object);')
proposed(p,s)
p=SV+'S4VehicleAuthorityServer.cs';s=read_target(p)
s=replace(s,'            if(!live.Network.IsSpawned)return;','            if(S4WorldEnabled)return; // Единственный S4 publisher — S4NetworkInterest, включая occupants.\n            if(!live.Network.IsSpawned)return;')
proposed(p,s)
p=SV+'S2PersistenceServer.cs';s=read_target(p)
s=replace(s,'if(obj.IsSpawned)obj.Despawn(true);else Destroy(s.Player.gameObject);','if(obj.IsSpawned){obj.Despawn(true);ForgetS4Despawn(obj);}else Destroy(s.Player.gameObject);')
proposed(p,s)
p=RT+'S3WorldPresentation.cs';s=read_target(p)
needle='        public bool IsRoomCollisionReady(Vector3 position,float radius)'
s=replace(s,needle,'''        public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)
        {
            if(roomId==Guid.Empty||s4RoomWorld==Guid.Empty||!rooms.TryGetValue(roomId,out var room)||
                !Finite(position.x)||!Finite(position.y)||!Finite(position.z)||!Finite(radius)||radius<0||
                room.Root==null||!room.Root.gameObject.activeInHierarchy||room.Level<1||
                room.RequiredColliders.Length<2+4*room.Level||!room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy))return false;
            Vector3 local=position-room.Origin;
            return Mathf.Abs(local.x)+radius<9&&local.z-radius>-2&&local.z+radius<8+3*(room.Level-1)&&local.y>=-.1f&&local.y<3.4f;
        }
'''+needle)
proposed(p,s)
p=RT+'S1Player.cs';s=read_target(p)
s=replace(s,'        public readonly NetworkVariable<uint> Shots','        public readonly NetworkVariable<FixedString64Bytes> S4WorldSpace=new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Owner);\n        public readonly NetworkVariable<uint> Shots')
proposed(p,s)
p='packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs';s=read_target(p)
s=replace(s,'new NetworkVariable<float>(100);','new NetworkVariable<float>(100, NetworkVariableReadPermission.Owner);')
s=replace(s,'public readonly NetworkVariable<bool> InDanger = new NetworkVariable<bool>();','public readonly NetworkVariable<bool> InDanger = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Owner);')
s=replace(s,'public readonly NetworkVariable<FixedString128Bytes> Status = new NetworkVariable<FixedString128Bytes>();','public readonly NetworkVariable<FixedString128Bytes> Status = new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Owner);')
proposed(p,s)
p=RT+'S1Game.cs';s=read_target(p)
s=replace(s,'public bool IsShutdownComplete => Network == null || !Network.IsListening;','public bool IsShutdownComplete => (Network == null || !Network.IsListening) && (!S4WorldProfile || GetComponent<S4WorldBootstrap>()==null || GetComponent<S4WorldBootstrap>().IsShutdownComplete);\n        bool s4ShutdownRunning,s4QuitRequested;')
s=replace(s,'            S2Controls.Load();','            if(S4WorldProfile&&!IsDedicated)Application.wantsToQuit+=S4ClientWantsToQuit;\n            S2Controls.Load();')
s=replace(s,'                    StartCommunication(null);','                    if(S4WorldProfile)(GetComponent<S4WorldClientLifecycle>()??gameObject.AddComponent<S4WorldClientLifecycle>()).Bind(this,Guid.Parse(s3ServerId),s3AdmissionScope);\n                    StartCommunication(null);')
s=replace(s,'                local.Avatar.Streaming = this;','                local.Avatar.Streaming = S4WorldProfile ? GetComponent<S4WorldClientLifecycle>()?.Streaming : this;')
s=replace(s,'            Network.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None));','            if(S4WorldProfile){if(!Guid.TryParse(s3ServerId,out var world)){Status="S4_WORLD_ID_REQUIRED";return;}(GetComponent<S4WorldBootstrap>()??throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(world,false);}\n            Network.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None));')
s=replace(s,'if(S4WorldProfile){var rooms=GetComponent<S3WorldPresentation>();if(rooms!=null&&rooms.TryRoomGeometryReady(position,out bool roomReady))return roomReady&&rooms.IsRoomCollisionReady(position,radius);return GetComponent<S4SurfaceStreaming>()?.IsCollisionReady(position,radius)??false;}','if(S4WorldProfile)return GetComponent<S4WorldBootstrap>()?.CollisionReady(S4InterestIndex.Surface,position,radius)??false;')
s=replace(s,'        public void BeginShutdown() { if (Network != null) Network.Shutdown(); }\n        void OnDestroy() { if (Network != null && Network.IsListening) Network.Shutdown(); }',r'''        public void BeginShutdown()
        {
            if(!S4WorldProfile){if(Network!=null)Network.Shutdown();return;}
            if(IsDedicated)return; // Dedicated останавливает/сохраняет пользователей своим штатным Shutdown.
            if(!s4ShutdownRunning){s4ShutdownRunning=true;_ = ShutdownS4Client();}
        }
        bool S4ClientWantsToQuit()
        {
            if(IsShutdownComplete)return true;
            s4QuitRequested=true;BeginShutdown();return false;
        }
        async Task ShutdownS4Client()
        {
            GetComponent<S4WorldClientLifecycle>()?.StopUsers();
            if(Network!=null)Network.Shutdown();
            var bootstrap=GetComponent<S4WorldBootstrap>();bootstrap?.BeginShutdown();
            while(bootstrap!=null&&!bootstrap.IsShutdownComplete)await Task.Delay(25);
            if(s4QuitRequested&&!Application.isEditor)Application.Quit();
        }
        void OnDestroy()
        {
            Application.wantsToQuit-=S4ClientWantsToQuit;
            if(Network!=null&&Network.IsListening)Network.Shutdown();
            var bootstrap=GetComponent<S4WorldBootstrap>();
            if(S4WorldProfile&&bootstrap!=null&&!bootstrap.IsShutdownComplete)Debug.LogError("S4_UNEXPECTED_DESTROY_BEFORE_SURFACE_DRAIN");
        }''')
proposed(p,s)
def patch_written(path,old,new,count=1,kind='proposed'):
    p=OUT/kind/path;p.write_text(replace(p.read_text(),old,new,count))
patch_written(RT+'S4WorldClientLifecycle.cs','            if (game != null) throw new InvalidOperationException("S4_CLIENT_ALREADY_BOUND");','            if (game != null) StopUsers();\n            generation=positionRevision=0;challenge=null;CurrentSpace=null;pending=false;',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            public bool Offered, Accepted;','            public bool Offered, Accepted, AvatarPublished;',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','                    if(session.Player==null||!session.Player.IsSpawned)','                    if(!peer.AvatarPublished)',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','                        PublishConnectedPlayer(peer.Client,session);','                        PublishConnectedPlayer(peer.Client,session);peer.AvatarPublished=true;',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            (S4Content ?? throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(worldId,true);','            (S4Content ?? throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(worldId,true);\n            SetPopulationPublication(PublishS4PopulationObject);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','        void SpawnS4VehicleNetworkObject(S4LiveVehicle live)',r'''        readonly Dictionary<Guid,Guid> s4ExternalPhysicsPins=new Dictionary<Guid,Guid>();
        public bool PrepareS4ActorPhysics(Guid actor,string authoritativeSpace,Vector3 position,float radius)
        {
            if(!S4WorldEnabled||actor==Guid.Empty||stopping)return false;
            if(!s4ExternalPhysicsPins.TryGetValue(actor,out var pin))
            {
                if(s4ExternalPhysicsPins.Count>=16384)throw new InvalidOperationException("S4_ACTOR_PRELOAD_LIMIT");
                pin=Guid.NewGuid();s4ExternalPhysicsPins.Add(actor,pin);
            }
            S4Content.Pin(pin,authoritativeSpace,position,radius);
            return S4Content.CollisionReady(authoritativeSpace,position,radius);
        }
        public void ReleaseS4ActorPhysics(Guid actor)
        {
            if(!s4ExternalPhysicsPins.TryGetValue(actor,out var pin))return;
            UpdateS4PhysicsTargets();S4Content.Release(pin);s4ExternalPhysicsPins.Remove(actor);
        }
        bool PublishS4PopulationObject(Guid uid,GameObject root,bool spawn)
        {
            if(!S4WorldEnabled||s4Interest==null||root==null)return false;
            var network=root.GetComponent<NetworkObject>();if(network==null)return false;
            if(spawn)
            {
                if(network.IsSpawned||!PrepareS4ActorPhysics(uid,S4InterestIndex.Surface,root.transform.position,2))return false;
                PublishS4Actor(network,()=>S4InterestIndex.Surface,n=>n.Spawn(false),()=>StopPopulationReplicaPhysics(uid));
                ReleaseS4ActorPhysics(uid);return network.IsSpawned&&s4Publications.ContainsKey(network);
            }
            if(!network.IsSpawned){ReleaseS4ActorPhysics(uid);return !s4Publications.ContainsKey(network);}
            if(!s4Publications.TryGetValue(network,out var registration))return false;
            DespawnS4Actor(registration,false);ReleaseS4ActorPhysics(uid);
            return !network.IsSpawned&&!s4Publications.ContainsKey(network);
        }
        void SpawnS4VehicleNetworkObject(S4LiveVehicle live)''',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            S4Content.Surface.SetTargets(s4PhysicsTargets);','            foreach(var target in PopulationCollisionTargets)if(target!=null&&!s4PhysicsTargets.Contains(target))s4PhysicsTargets.Add(target);\n            S4Content.Surface.SetTargets(s4PhysicsTargets);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','        Guid CurrentBunkerId(S3Realm realm, Guid character)',r'''        bool CanAdmitS4Body(Guid character)
        {
            if(!S4WorldEnabled)return true;
            // Admission резервирует место до загрузки State. Retained тело остаётся в бюджете до настоящего despawn.
            int occupied=sessions.Values.Count(s=>!s.Closing||s.Detached&&s.Player!=null);
            bool replacesRetained=sessions.Values.Any(s=>s.Character==character&&s.Detached&&s.Player!=null);
            return occupied-(replacesRetained?1:0)<s4Capacity;
        }
        Guid CurrentBunkerId(S3Realm realm, Guid character)''',kind='source')
patch_written(SV+'S1Dedicated.cs','sessions.Values.Count(s=>!s.Closing) >= S4AdmissionLimit','(!S4WorldEnabled && sessions.Values.Count(s=>!s.Closing) >= 50)')
patch_written(SV+'S1Dedicated.cs','                    !heldAccounts.Add(id)) return;','                    !CanAdmitS4Body(id) || !heldAccounts.Add(id)) return;')
p=SV+'S4VehicleTransactionsServer.cs';s=read_target(p)
s=replace(s,'                if(!s4VehicleStreaming.IsCollisionReady(near,2))continue;','                if(S4WorldEnabled?!RequireS4Destination(work,character,Guid.Empty,near,2):!s4VehicleStreaming.IsCollisionReady(near,2))continue;')
s=replace(s,'                if(!s4VehicleStreaming.IsCollisionReady(new Vector3(definition.X,definition.Y,definition.Z),2))continue;','                if(S4WorldEnabled&&definition.BunkerId!=Guid.Empty)continue; // Аварийный выход из транспорта остаётся на surface.\n                if(S4WorldEnabled?!RequireS4Destination(work,character,Guid.Empty,new Vector3(definition.X,definition.Y,definition.Z),6):!s4VehicleStreaming.IsCollisionReady(new Vector3(definition.X,definition.Y,definition.Z),2))continue;')
proposed(p,s)
# После сохранения adapter fence остаётся закрытым, а повторный Prepare корректно разворачивает только свой closed callback.
p=RT+'S4NetworkInterest.cs';src=OUT/'frozen-baselines'/p;s=src.read_text();baselines[p]=(src,s)
s=replace(s,'        public sealed class Publication','''        internal sealed class VisibilityFence
        {
            internal readonly Publication Publication;
            internal VisibilityFence(Publication publication){Publication=publication;}
            internal bool Allows(ulong client)=>Publication.Controller.CanPublish(Publication,client);
        }
        public sealed class Publication''')
s=replace(s,'            internal bool Registered, Closed;','            internal bool Registered, Closed;\n            internal VisibilityFence Fence;')
s=replace(s,'            var publication = new Publication { Controller = this, Object = value, PreviousVisibility = value.CheckObjectVisibility };\n            publication.Visibility = client => CanPublish(publication, client);','''            var previous = value.CheckObjectVisibility;
            if(previous?.Target is VisibilityFence old)
            {
                if(!ReferenceEquals(old.Publication.Controller,this)||!old.Publication.Closed)
                    throw new InvalidOperationException("S4_INTEREST_PREPARE_ACTIVE_FENCE");
                previous=old.Publication.PreviousVisibility;
            }
            var publication = new Publication { Controller = this, Object = value, PreviousVisibility = previous };
            publication.Fence=new VisibilityFence(publication);
            publication.Visibility = publication.Fence.Allows;''')
proposed(p,s)
patch_written(SV+'S4WorldLifecycleServer.cs','return occupied-(replacesRetained?1:0)<s4Capacity;','return occupied-(replacesRetained?1:0)<Math.Min(s4Capacity,S4DurableWorldMaximumBodies);',kind='source')
patch_written(SV+'S1Dedicated.cs','                if (session.Closing || !session.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || stopping) throw new InvalidOperationException("ADMISSION_EXPIRED");','                await EnsureS4FirstWorldForAdmission(session);\n                if (session.Closing || !session.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || stopping) throw new InvalidOperationException("ADMISSION_EXPIRED");')
patch_written(SV+'S4WorldLifecycleServer.cs','                s4Peers.TryGetValue(session,out var peer) && peer.Accepted && peer.Generation == observer.Generation &&','                s4Peers.TryGetValue(session,out var peer) && (peer.Accepted || entity.PinnedToOwner&&entity.OwnerClient==observer.ClientId) && peer.Generation == observer.Generation &&',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','        bool pending;','        bool pending, ackComplete;',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','generation=positionRevision=0;challenge=null;CurrentSpace=null;pending=false;','generation=positionRevision=0;challenge=null;CurrentSpace=null;pending=ackComplete=false;',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','CurrentSpace = space; destination = point; pending = true;','CurrentSpace = space; destination = point; pending = true; ackComplete = false;',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','if (pending && !content.CollisionReady(CurrentSpace, destination, 2))','if (pending && !content.CollisionReady(CurrentSpace, destination, .5f))',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','if (challenge == null || Time.realtimeSinceStartupAsDouble < nextAck)','if (challenge == null || ackComplete || Time.realtimeSinceStartupAsDouble < nextAck)',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','if (pin != Guid.Empty && player != null && (player.transform.position - destination).sqrMagnitude < 4 && content.CollisionReady(CurrentSpace, player.transform.position, 1))','if (pin != Guid.Empty && player != null && player.S4WorldSpace.Value.ToString()==CurrentSpace && (player.transform.position - destination).sqrMagnitude < 4 && content.CollisionReady(CurrentSpace, player.transform.position, .5f))',kind='source')
patch_written(RT+'S4WorldClientLifecycle.cs','{ content.Release(pin); pin = Guid.Empty; }','{ content.Release(pin); pin = Guid.Empty; ackComplete = true; }',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','peer.Pin==Guid.Empty||S4Content.CollisionReady(peer.Space,peer.Destination,2)','peer.Pin==Guid.Empty||S4Content.CollisionReady(peer.Space,peer.Destination,.5f)',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','target.Point,6);','target.Point,target.Room==Guid.Empty?6:.5f);',kind='source')
patch_written(SV+'S3CalendarServer.cs','searchNearby?6:2))return null;','destinationRoom==Guid.Empty?(searchNearby?6:2):.5f))return null;')
patch_written(SV+'S3CalendarServer.cs','                Vector3 near=new Vector3(around.X+offset.x,around.Y,around.Z+offset.y);','                Vector3 near=new Vector3(around.X+offset.x,around.Y,around.Z+offset.y);\n                if(S4WorldEnabled&&!S4Content.CollisionReady(S4WorldBootstrap.Space(destinationRoom),near,.4f))continue;')
patch_written(RT+'S4WorldBootstrap.cs','DontDestroyOnLoad(gameObject);','DontDestroyOnLoad(transform.root.gameObject);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','["geometryGeneration"]=s4WorldBoot.ToString("N"),["space"]=peer.Space,["position"]=JObject.FromObject(peer.Destination)','["geometryGeneration"]=s4WorldBoot.ToString("N"),["space"]=peer.Space,["position"]=new JObject{["x"]=peer.Destination.x,["y"]=peer.Destination.y,["z"]=peer.Destination.z}',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','                peer.Accepted=true;','                if(Time.realtimeSinceStartupAsDouble>peer.Deadline)return;\n                peer.Accepted=true;',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','                if(!peer.Accepted)\n                {','                if(!peer.Accepted||peer.Pin!=Guid.Empty)\n                {',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','                        if(peer.Pin!=Guid.Empty){S4Content.Release(peer.Pin);peer.Pin=Guid.Empty;}','                        if(peer.Pin!=Guid.Empty){UpdateS4PhysicsTargets();S4Content.Release(peer.Pin);peer.Pin=Guid.Empty;}',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            if(!work.S4CollisionPins.Contains(pin.Id))work.S4CollisionPins.Add(pin.Id);','            if(!work.S4CollisionPins.Contains(pin.Id))work.S4CollisionPins.Add(pin.Id);\n            pin.Expires=double.PositiveInfinity; // Удерживается через неизвестный durable outcome до Unlock после ACK/abort.',kind='source')
patch_written(SV+'S1Dedicated.cs','                if (mutantHealth > 0 && bodyDistance','                if (!S4WorldEnabled && mutantHealth > 0 && bodyDistance')
patch_written(SV+'S3WorldServer.cs','            await s3Lane.WaitAsync(lifetime.Token);\n#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)','            try{await s3Lane.WaitAsync(lifetime.Token);}catch(OperationCanceledException){ReleaseS4RequestPhysics(operation);s3Queued--;return;}\n#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)')
p=SV+'S2SurvivalServer.cs';s=read_target(p)
s=replace(s,'            var kind = (S2Action)action;','            var kind = (S2Action)action;\n            if(S4WorldEnabled&&(kind==S2Action.ChooseArrival||kind==S2Action.Respawn)){Say(s,"Выберите точку через штатное меню входа мира");return;}')
s=replace(s,'target.Player == null || Vector3.Distance(target.Player.transform.position, s.Player.transform.position) > 2.5f','target.Player == null || S4WorldEnabled&&S4CharacterSpace(target.Character)!=S4CharacterSpace(s.Character) || Vector3.Distance(target.Player.transform.position, s.Player.transform.position) > 2.5f')
s=replace(s,'patient.Player == null || Vector3.Distance(patient.Player.transform.position, s.Player.transform.position) > 2.5f','patient.Player == null || S4WorldEnabled&&S4CharacterSpace(patient.Character)!=S4CharacterSpace(s.Character) || Vector3.Distance(patient.Player.transform.position, s.Player.transform.position) > 2.5f')
proposed(p,s)
p=SV+'S2CombatServer.cs';s=read_target(p)
s=replace(s,'            if(victim==null||!Vulnerable(victim)||','            if(victim==null||S4WorldEnabled&&round.Space!=S4CharacterSpace(victim.Character)||!Vulnerable(victim)||')
s=replace(s,'||candidate==actor||!Vulnerable(candidate)||','||candidate==actor||S4WorldEnabled&&S4CharacterSpace(actor.Character)!=S4CharacterSpace(candidate.Character)||!Vulnerable(candidate)||')
s=replace(s,'            bool mutant=mutantHealth>0&&','            bool mutant=!S4WorldEnabled&&mutantHealth>0&&')
proposed(p,s)
patch_written(SV+'S2PersistenceServer.cs','            var items=new JArray(inventory.Where','            if(S4WorldEnabled&&target.HasValue&&(!sessions.TryGetValue(target.Value,out var inspected)||S4CharacterSpace(inspected.Character)!=S4CharacterSpace(s.Character)))throw new InvalidOperationException("Персонаж находится в другом помещении");\n            var items=new JArray(inventory.Where')
patch_written(SV+'S4WorldLifecycleServer.cs','int S4AdmissionLimit => S4WorldEnabled ? s4Capacity : 50;','int S4AdmissionLimit => S4WorldEnabled ? Math.Min(s4Capacity,S4DurableWorldMaximumBodies) : 50;',kind='source')
patch_written(RT+'S3WorldPresentation.cs','        public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)',r'''        public bool IsRoomGeometryReady(Guid roomId)
        {
            return roomId!=Guid.Empty&&s4RoomWorld!=Guid.Empty&&rooms.TryGetValue(roomId,out var room)&&room.Level>=1&&
                room.Root!=null&&room.Root.gameObject.activeInHierarchy&&room.RequiredColliders.Length>=2+4*room.Level&&
                room.RequiredColliders.All(c=>c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy);
        }
        public bool IsRoomCollisionReady(Guid roomId,Vector3 position,float radius)''')
patch_written(RT+'S4WorldBootstrap.cs','        public void Pin(Guid id, string space, Vector3 point, float radius)',r'''        public bool RoomGeometryReady(string space)
        {
            return Initialized&&!Stopping&&TryRoom(space,out var room)&&
                (GetComponent<S3WorldPresentation>()?.IsRoomGeometryReady(room)??false);
        }
        public void Pin(Guid id, string space, Vector3 point, float radius)''',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            if(S4Content.CollisionReady(round.Space,center,radius)){round.StreamingBlockedAt=0;return true;}','            if(round.Space==S4InterestIndex.Surface?S4Content.CollisionReady(round.Space,center,radius):S4Content.RoomGeometryReady(round.Space)){round.StreamingBlockedAt=0;return true;}',kind='source')

p=SV+'S2ProjectionServer.cs';s=read_target(p)
s=replace(s,'            var utc=DateTimeOffset.UtcNow;',r"""            if(S4WorldEnabled)
            {
                // S2Corpse payload не содержит durable room scope. До CorpseSpace никакого XYZ-only shell leak.
                foreach(var pair in sessions)
                    if(pair.Value.Player!=null&&!pair.Value.Closing&&!pair.Value.Detached&&game.Network.ConnectedClients.ContainsKey(pair.Key))
                        using(var writer=new FastBufferWriter(16,Allocator.Temp)){writer.WriteValueSafe("[]");game.Network.CustomMessagingManager.SendNamedMessage("s2-corpses",pair.Key,writer,NetworkDelivery.ReliableSequenced);}
                return;
            }
            var utc=DateTimeOffset.UtcNow;""")
proposed(p,s)
patch_written(SV+'S2PersistenceServer.cs','            if(current.Vitals.Life!=S2LifeState.Conscious||current.Vitals.Sleeping)throw new InvalidOperationException("Обыск сейчас недоступен");','            if(S4WorldEnabled)throw new InvalidOperationException("S4_CORPSE_SPACE_MIGRATION_REQUIRED: вещи сохранены, обыск закрыт до привязки помещения");\n            if(current.Vitals.Life!=S2LifeState.Conscious||current.Vitals.Sleeping)throw new InvalidOperationException("Обыск сейчас недоступен");')
patch_written(SV+'S2PersistenceServer.cs','            if(S4WorldEnabled&&target.HasValue','            if(S4WorldEnabled&&!target.HasValue)throw new InvalidOperationException("S4_CORPSE_SPACE_MIGRATION_REQUIRED");\n            if(S4WorldEnabled&&target.HasValue')
patch_written(SV+'S4WorldLifecycleServer.cs','            if(!S4WorldEnabled||s4Interest==null||root==null)return false;','            if(!S4WorldEnabled||s4Interest==null)return false;\n            if(root==null){if(!spawn){ReleaseS4ActorPhysics(uid);return true;}return false;}',kind='source')
patch_written(RT+'S1Game.cs','Initialize(world,false);}','Initialize(world,false);(GetComponent<S4PopulationContent>()??throw new InvalidOperationException("S4_POPULATION_CONTENT_REQUIRED")).ReadRoles(DevGame.S1.Zone.ZonePopulationProfiles.Create(),Network);}')


patch_written(SV+'S4WorldLifecycleServer.cs','        void RefreshS4WorldLifecycle(bool immediate=false)',r"""        bool s4RefreshingInterest;
        void RefreshS4WorldLifecycle(bool immediate=false)
        {
            if(s4RefreshingInterest){s4NextInterest=0;return;}
            s4RefreshingInterest=true;
            try{RefreshS4WorldLifecycleCore(immediate);}
            catch(Exception){Debug.LogError("S4_INTEREST_LIFECYCLE_FAILED");if(!stopping)_=Shutdown();}
            finally{s4RefreshingInterest=false;}
        }
        void RefreshS4WorldLifecycleCore(bool immediate)""",kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','        readonly List<Transform> s4PhysicsTargets = new List<Transform>();','        readonly List<Transform> s4PhysicsTargets = new List<Transform>();\n        readonly HashSet<Transform> s4PhysicsTargetSet = new HashSet<Transform>();',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','            if(!S4WorldEnabled)return;s4PhysicsTargets.Clear();','            if(!S4WorldEnabled)return;s4PhysicsTargets.Clear();s4PhysicsTargetSet.Clear();',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','s4PhysicsTargets.Add(session.Player.transform);','AddS4PhysicsTarget(session.Player.transform);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','s4PhysicsTargets.Add(live.Object.transform);','AddS4PhysicsTarget(live.Object.transform);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','s4PhysicsTargets.Add(tracked.Object.transform);','AddS4PhysicsTarget(tracked.Object.transform);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','foreach(var target in PopulationCollisionTargets)if(target!=null&&!s4PhysicsTargets.Contains(target))s4PhysicsTargets.Add(target);','foreach(var target in PopulationCollisionTargets)AddS4PhysicsTarget(target);',kind='source')
patch_written(SV+'S4WorldLifecycleServer.cs','        void ReleaseS4Peer(S4Peer peer)','        void AddS4PhysicsTarget(Transform value){if(value!=null&&s4PhysicsTargetSet.Add(value))s4PhysicsTargets.Add(value);}\n        void ReleaseS4Peer(S4Peer peer)',kind='source')

# Только упаковка source artifacts; не импорт, не C# compilation и не исполнение игры.
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
relative=lambda p:str(p.relative_to(ROOT))
parent_hash=sha(WH/'MANIFEST.json')
if parent_hash!='63860b35d9843ace7e0bb327d4f16889fbf9c8bb6157cef117a81a15c9ac0968':
    raise RuntimeError('WorldHost parent changed; explicit rebase required')
records=[];patch=[]
for path,(source,before) in sorted(baselines.items()):
    after=(OUT/'proposed'/path).read_text()
    meta=None
    for candidate in (source.with_name(source.name+'.meta'),S03/(path+'.meta'),ROOT/(path+'.meta')):
        if candidate.exists():meta=candidate;break
    record={'path':path,'original_baseline_file':original_baseline_sources.get(path,relative(source)),'baseline_file':relative(source),'before_sha256':sha(source),'after_sha256':sha(OUT/'proposed'/path),'proposed_file':relative(OUT/'proposed'/path)}
    if meta is not None:record['meta_file']=relative(meta);record['meta_sha256']=sha(meta)
    records.append(record)
    patch.extend(difflib.unified_diff(before.splitlines(True),after.splitlines(True),fromfile='a/'+path,tofile='b/'+path))
(OUT/'integration.patch').write_text(''.join(patch))
copy_mapping=[{'source':relative(p),'target':str(p.relative_to(OUT/'source')),'sha256':sha(p)} for p in sorted((OUT/'source').rglob('*')) if p.is_file()]
requires=[
 'WorldStreaming latest surface/index/tile source + BindScope/SameStructure from ZoneEvents; S4NetworkInterest target uses latest WorldStreaming baseline explicitly',
 'DurableWorldFrames S4DurableWorldMaximumBodies=512 and pending/recovery S1Dedicated fences; combine same target hunks explicitly',
 'WorldBootstrap EnsureS4FirstWorldForAdmission(Session) after durable PrepareCharacter, no fake coordinator',
 'PopulationInstall + PopulationHost SetPopulationPublication(Func<Guid,GameObject,bool,bool>), PopulationCollisionTargets, StopPopulationReplicaPhysics(Guid)',
 'VehicleClientServer pins ReserveS4VehicleIssue through RequireS4Destination; combine shared S3World/Authority hunks explicitly',
 'Existing unknown corpse room scope is an explicit S4 privacy/gameplay blocker; no inventory broadcast is authorized',
 'S4 coherent world/content/save/catalog/protocol/build identity bump before integration; current ABI/profile unchanged in this source proposal'
]
base={'parent':'S4_WORLD_HOST_1','parent_manifest':relative(WH/'MANIFEST.json'),'parent_manifest_sha256':parent_hash,'ancestor':'S4_SOURCE_03','ancestor_source_set_sha256':'5f410462120670f13653de8e6cd35d858d772aa19be3c4470b8ec9aab4f19213','patch':relative(OUT/'integration.patch'),'targets':records,'copy_mapping':copy_mapping,'requires':requires}
(OUT/'COMPOSE_BASELINES.json').write_text(json.dumps(base,ensure_ascii=False,indent=2)+'\n')
(OUT/'HANDOFF.md').write_text('''# S4 WorldLifecycle — фактические точки включения

07.11.2026. **Написано source-only. Не интегрировано, не компилировалось, не тестировалось, не проверено в игре.** Только `WorldLifecycle/`; active apps/packages/scenes/CURRENT, runtime/процессы, БД/сохранения и чужие пакеты не менялись. Не запускались Unity/compiler/тесты/сервисы/UI/download. Это исходники lifecycle, не новая запущенная игра и не capacity PASS.

Parent — `S4_WORLD_HOST_1`, MANIFEST SHA63860b35… поверх source03. В COMPOSE_BASELINES указаны точный исходный файл, before/after SHA каждого target и неизменённый meta SHA. Особый target `S4NetworkInterest` намеренно основан на **latest WorldStreaming**, не старом source03. `frozen-baselines/` сохраняет ровно использованные before bytes (включая3 source03-unchanged active fallback), без rebase на timing43. `integration.patch` меняет только существующие C#; `copy_mapping` — только три новых C# и их стабильные `.meta`. Исходники скрипта производят только этот пакет.

## Реальное включение

- `S1Dedicated.RestoreWorldAndStart`: `InitializeS4WorldLifecycle` **до** survival/combat/realm/vehicle restore. S1 читает узкий JSON contract самого manifest, без assembly reference S1→S4.WorldContent. Проверены WorldId, pinned SHA256/Revision, schema/geometry-state, полный tile list, единая ContentRevision и установленные build scene paths. Новый derivative bootstrap должен содержать `S4WorldBootstrap` с настоящим TextAsset, expected pins и `InitialArrivalAnchorId` (`player-arrival-candidate`, реально измеренный). Сцены/buildsettings не меняются. Старый generic PrototypeBootstrap/PrototypeWorldState и чужая bootstrap static collision отвергаются: старый GroundItems не превращён в public metadata.
- После `StartServer` создаётся `S4NetworkInterest`, **до** vehicles/avatar publication. Avatar и vehicle hooks вызывают PrepareSpawn→actual Spawn/SpawnAsPlayerObject без observers→CompleteSpawn с actual NGO ID. Generic `PublishS4Actor` — вызываемый сервером путь для NPC/props, не незадействованный интерфейс. PopulationHost получает реальный `SetPopulationPublication` callback; до spawn он pin-ит collision и проверяет ready, после него обновляет targets и освобождает pin. Отдельного visibility publisher для S4 vehicles нет.
- Client до StartClient загружает тот же pinned manifest своего admission world и регистрирует настоящие16 population prefab через S4PopulationContent.ReadRoles (без server assembly reference). Server offer содержит точные world/revision/hash, admission scope, server-issued generation/positionRevision, одноразовый challenge, server destination/space и геометрию только посещённой комнаты. Client подтверждает только после собственной collision-ready. ACK проверяется по фактическому sender/session/lease/challenge/content и не устанавливает Avatar.Ready. Сервер отдельно ждёт collision и обычного физического restore; случайный/старый ready не подходит. Reconnect даёт новое generation, повторный spawn разворачивает только собственный **closed** visibility fence. Неизвестные объекты остаются закрыты.
- Observer/объектные позиции берутся с server transforms, максимум раз в200мс; source bound16384 registrations. Авторитетный `CurrentBunkerId` берётся из realm visits, space=`bunker:<instance>`, не из совпадения XYZ. Собственный avatar pinned owner; ownership машины не разрешает дальнюю телеметрию. Retained disconnect-body остаётся collider/target/nearby shell до настоящего штатного freeze/despawn; observer старой сессии забывается отдельно. Despawn hooks и generation не воскресают при reused NGO ID.
- New S4 admission default500/config1…1000 дополнительно ограничен **min(config, DurableWorldFrames512)**. Считаются admitting+active+retained bodies, reconnect заменяет свой retained slot. Это source budget, не доказательство онлайна. S3 сохраняет cap50/slots100. Новые S4 тела возникают только у measured authored arrival через настоящий raycast/capsule-free reservation; старые durable XYZ не заменяются сеткой/телепортом. Main `EnsureS4FirstWorldForAdmission` вызывается после durable PrepareCharacter до Approved.
- Пользовательские travel/room/arrival/spawn назначения preloaded **до s3Lane**, затем повторно fenced штатными rules/ReserveS3Point. Pins остаются через immutable durable commit, transfer, authoritative space/target update и Unlock. Внутренний синхронный запрос неготового назначения только ставит bounded preload и возвращает false, без переноса/ложной готовности; pending async never ready. Continue в S4 не падает обратно в camp. Старые S2 ChooseArrival/Respawn intents закрыты, действителен S3 spawn-select. Vehicle restore pin-ит реальные saved poses до создания motors; exit targets тоже pin-ятся. Projectile sweep pin удерживается до завершения, raycast только при реальной готовности surface/точного room geometry; невидимый legacy mutant отключён в S4. Есть публичные Prepare/ReleaseS4ActorPhysics для будущих серверных пользователей.
- Shutdown: сначала штатные durable drains и остановка пользователей/physics, затем BeginShutdown и await IsShutdownComplete. Controller/root сохраняется DontDestroyOnLoad, нет timeout→ready или Destroy при pending AsyncOperation. Client quit тоже задерживается до unload; unexpected destruction даёт явную ошибку.

## Privacy и обязательные оставшиеся seams

S1Player Items/Inventory/vitals уже Owner. Найденные generic PrototypeAvatar Health/InDanger/Status с Everyone переведены в Owner (это требует coherent identity bump, регрессия всех потребителей — в T4). Private unconscious inspection/aid и projectile/knife target проверяют реальный room instance. Public avatar appearance/Life и public vehicle motion остаются nearby shell; inventory/cargo не объявлены public metadata.

**Явный blocker: S2Corpse не хранит durable room/world space.** `S2ProjectionServer.ProjectCorpses` сейчас radius140 XYZ-only; `S2PersistenceServer.LootCorpse`/inspection тоже знают лишь XYZ. Этот пакет НЕ объявляет их безопасными. Нельзя выводить death-space из текущего посещения/владельца после respawn. Временно именно S4 отправляет пустой corpse shell list и закрывает corpse inspection/loot явным S4_CORPSE_SPACE_MIGRATION_REQUIRED; чужое содержимое не передаётся. До полного S4 требуется атомарный durable corpse-space на death/loot/restore с failclosed legacy migration. Main выделяет отдельный CorpseSpace пакет. Корпуса/предметы/сохранения не удалены и не переписаны ради passed.

Обязательна явная композиция с DurableWorldFrames (512 + pending/recovery), Main WorldBootstrap (first real-character bootstrap), PopulationInstall/Host и VehicleClientServer. В последнем ReserveS4VehicleIssue должен удерживать `RequireS4Destination(work,actor,Guid.Empty,near,radius)` до ACK/target update. Его writer уведомлён; его файлы здесь не переписывались. Shared S1Dedicated/S3World/VehicleAuthority hunks Main объединяет, full proposed файл чужие изменения не заменяет. Restore/Activate Population добавляет его пакет: restore после WorldHost, activate после interest+vehicles.

Authored manifest/derivative scene/tile geometry/PBR/NavMesh ещё **не изготовлены**. Отсутствующий input оставляет boot/collision failclosed. Common/launcher capacity и profile/catalog/protocol identity — отдельный coherent S4 integration blocker. Никаких T4 результатов этот пакет не даёт: compile/client-dedicated, независимое review, реальные arrival/travel/retained/reconnect/room privacy/observer failures/async shutdown и нагрузки100→250→500/soak8h ещё не проверены.1000 не заявлено.
''')
checkpoint={'package':'WorldLifecycle','status':'written-source-only-not-integrated-not-compiled-not-tested-not-game','parent':'S4_WORLD_HOST_1','parent_manifest_sha256':parent_hash,'new_csharp_files':3,'proposed_csharp_targets':len(records),'checks_executed':[],'active_changes':False,'next':'Main explicit composition with DurableWorldFrames/WorldBootstrap/PopulationHost/VehicleClientServer, durable corpse-space blocker; authored production and coherent identity then unified T4 after resource GO','requires':requires}
(OUT/'CHECKPOINT.json').write_text(json.dumps(checkpoint,ensure_ascii=False,indent=2)+'\n')
paths=[]
for p in sorted(OUT.rglob('*')):
    if p.is_file() and p.name!='MANIFEST.json':paths.append({'path':relative(p),'sha256':sha(p),'bytes':p.stat().st_size})
manifest=dict(checkpoint,copy_mapping=copy_mapping,patch=relative(OUT/'integration.patch'),baselines=relative(OUT/'COMPOSE_BASELINES.json'),paths=paths)
(OUT/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'package':'WorldLifecycle','new_csharp':3,'targets':len(records),'manifest_sha256':sha(OUT/'MANIFEST.json'),'patch_sha256':sha(OUT/'integration.patch'),'baselines_sha256':sha(OUT/'COMPOSE_BASELINES.json'),'checks_executed':[]},ensure_ascii=False))
