using System;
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
            public bool Offered, Accepted, AvatarPublished;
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
        readonly HashSet<Transform> s4PhysicsTargetSet = new HashSet<Transform>();
        readonly List<S4ActorRegistration> s4PublicationScratch = new List<S4ActorRegistration>();
        readonly List<Session> s4PeerScratch = new List<Session>();
        S4NetworkInterest s4Interest;
        ulong s4ObserverSerial, s4ObjectSerial;
        double s4NextInterest;
        int s4Capacity = 500;
        S4WorldBootstrap S4Content => game.GetComponent<S4WorldBootstrap>();
        int S4AdmissionLimit => S4WorldEnabled ? Math.Min(s4Capacity,S4DurableWorldMaximumBodies) : 50;
        int S4SpawnSlotLimit => S4WorldEnabled ? checked(s4Capacity * 2) : 100;
        bool CanAdmitS4Body(Guid character)
        {
            if(!S4WorldEnabled)return true;
            // Admission резервирует место до загрузки State. Retained тело остаётся в бюджете до настоящего despawn.
            int occupied=sessions.Values.Count(s=>!s.Closing||s.Detached&&s.Player!=null);
            occupied+=heldAccounts.Count(id=>id!=character&&!sessions.Values.Any(s=>s.Character==id&&(!s.Closing||s.Detached&&s.Player!=null)));
            bool replacesRetained=sessions.Values.Any(s=>s.Character==character&&s.Detached&&s.Player!=null);
            return occupied-(replacesRetained?1:0)<Math.Min(s4Capacity,S4DurableWorldMaximumBodies);
        }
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
            SetPopulationPublication(PublishS4PopulationObject);
        }
        void ActivateS4WorldInterest()
        {
            if (!S4WorldEnabled) return;
            // NGO2.13.3: dedicated уже StartServer; ни одного avatar/vehicle ещё не опубликовано.
            s4Interest = new S4NetworkInterest(game.Network,worldId,(observer,entity) =>
                sessions.TryGetValue(observer.ClientId,out var session) && S4LiveAdmission(observer.ClientId,session) &&
                s4Peers.TryGetValue(session,out var peer) && (peer.Accepted || entity.PinnedToOwner&&entity.OwnerClient==observer.ClientId) && peer.Generation == observer.Generation &&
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
                ["geometryGeneration"]=S4Content.GeometryGeneration,["space"]=peer.Space,["position"]=new JObject{["x"]=peer.Destination.x,["y"]=peer.Destination.y,["z"]=peer.Destination.z} };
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
                if(Time.realtimeSinceStartupAsDouble>peer.Deadline)return;
                peer.Accepted=true;
                // Не переносим/не двигаем/не выставляем Ready из ACK: серверная collision/restore обязательна отдельно.
            }
            catch(Exception) { game.Network.DisconnectClient(sender,"S4_WORLD_CONTENT_INVALID_ACK"); }
        }
        IPrototypeWorldStreaming S4StreamingFor(Session session)
        {
            return S4Content.ForSpace(()=>s4Peers.TryGetValue(session,out var peer)&&peer.Accepted&&session.Player!=null&&S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,S4CharacterSpace(session.Character))?S4CharacterSpace(session.Character):"pending");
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
            try { S4Content.PhysicsSpaces.BindActor(value.gameObject,authoritativeSpace(),false);spawn(value);CompleteS4Registration(tracked);complete=true;return tracked; }
            catch { if(value.IsSpawned)value.Despawn(false);if(complete)ForgetS4Despawn(value);else s4Interest.AbortUnspawned(tracked.Publication);throw; }
        }
        void CompleteS4Registration(S4ActorRegistration tracked)
        {
            if(s4Publications.Count>=16384)throw new InvalidOperationException("S4_ACTOR_REGISTRATION_LIMIT");
            s4Interest.CompleteSpawn(tracked.Publication,checked(++s4ObjectSerial),tracked.Space(),S4Position(tracked.Object.transform),
                S4InterestPolicy.NearbyShell,tracked.Owner?.Invoke(),tracked.PinOwner&&tracked.Owner?.Invoke()!=null);
            s4Publications.Add(tracked.Object,tracked);
        }
        readonly Dictionary<Guid,Guid> s4ExternalPhysicsPins=new Dictionary<Guid,Guid>();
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
            if(!S4WorldEnabled||s4Interest==null)return false;
            if(root==null){if(!spawn){ReleaseS4ActorPhysics(uid);return true;}return false;}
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
            S4Content.PhysicsSpaces.ReleaseActor(value.gameObject);s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(value);
        }
        public void DespawnS4Actor(S4ActorRegistration actor,bool destroy)
        {
            if(actor==null||!s4Publications.TryGetValue(actor.Object,out var current)||!ReferenceEquals(actor,current))throw new InvalidOperationException("S4_ACTOR_REGISTRATION_STALE");
            actor.StopPhysics();actor.Object.Despawn(destroy);ForgetS4Despawn(actor.Object);
        }
        bool s4RefreshingInterest;
        void RefreshS4WorldLifecycle(bool immediate=false)
        {
            if(s4RefreshingInterest){s4NextInterest=0;return;}
            s4RefreshingInterest=true;
            try{RefreshS4WorldLifecycleCore(immediate);}
            catch(Exception){Debug.LogError("S4_INTEREST_LIFECYCLE_FAILED");if(!stopping)_=Shutdown();}
            finally{s4RefreshingInterest=false;}
        }
        void RefreshS4WorldLifecycleCore(bool immediate)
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
                if(!peer.Accepted||peer.Pin!=Guid.Empty)
                {
                    if(now>peer.Deadline||!string.IsNullOrEmpty(S4Content.Surface.Failure)){game.Network.DisconnectClient(peer.Client,"S4_WORLD_COLLISION_NOT_READY");continue;}
                    if(now>=peer.NextOffer)SendS4WorldOffer(peer);
                }
                if(peer.Accepted&&(peer.Pin==Guid.Empty||S4Content.CollisionReady(peer.Space,peer.Destination,.5f)))
                {
                    if(!peer.AvatarPublished)
                    {
                        if(peer.ArrivalReservation!=null){foreach(var c in peer.ArrivalReservation.GetComponents<Collider>())c.enabled=false;Destroy(peer.ArrivalReservation);peer.ArrivalReservation=null;}
                        PublishConnectedPlayer(peer.Client,session);peer.AvatarPublished=true;
                    }
                    if(session.Player!=null&&session.Player.IsSpawned)
                    {
                        s4Interest.UpdateObserver(peer.Client,peer.Generation,S4CharacterSpace(session.Character),S4Position(session.Player.transform),400,450);
                        if(peer.Pin!=Guid.Empty){UpdateS4PhysicsTargets();S4Content.Release(peer.Pin);peer.Pin=Guid.Empty;}
                    }
                }
            }
            s4PublicationScratch.Clear();s4PublicationScratch.AddRange(s4Publications.Values);
            foreach(var tracked in s4PublicationScratch)
            {
                if(tracked.Object==null||!tracked.Object.IsSpawned){if(tracked.Object!=null)S4Content.PhysicsSpaces.ReleaseActor(tracked.Object.gameObject);s4Interest.AfterDespawn(tracked.Publication);s4Publications.Remove(tracked.Object);continue;}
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
            if(!S4WorldEnabled)return;s4PhysicsTargets.Clear();s4PhysicsTargetSet.Clear();
            // Retained disconnected avatar не удаляется и не перестаёт удерживать поверхность.
            foreach(var session in sessions.Values)if(session.Player!=null&&S4CharacterSpace(session.Character)==S4InterestIndex.Surface)AddS4PhysicsTarget(session.Player.transform);
            foreach(var live in s4LiveVehicles.Values)if(live.Object!=null)AddS4PhysicsTarget(live.Object.transform);
            foreach(var tracked in s4Publications.Values)
                if(tracked.Object!=null&&tracked.Object.GetComponent<S1Player>()==null&&tracked.Object.GetComponent<S4VehicleReplica>()==null&&tracked.Space()==S4InterestIndex.Surface)AddS4PhysicsTarget(tracked.Object.transform);
            foreach(var target in PopulationCollisionTargets)AddS4PhysicsTarget(target);
            S4Content.Surface.SetTargets(s4PhysicsTargets);
        }
        void AddS4PhysicsTarget(Transform value){if(value!=null&&S4Content.PhysicsSpaces.IsSurfaceObject(value.gameObject)&&s4PhysicsTargetSet.Add(value))s4PhysicsTargets.Add(value);}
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
                    if(!S4PhysicsScene(S4InterestIndex.Surface).Raycast(near+Vector3.up*2,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||hit.normal.y<.7f)continue;
                    var foot=hit.point+Vector3.up*.09f;
                    if(S4PhysicsQuery.OverlapCapsule(S4PhysicsScene(S4InterestIndex.Surface),foot+Vector3.up*.34f,foot+Vector3.up*1.5f,.32f,Physics.DefaultRaycastLayers).Length!=0)continue;
                    var reserve=new GameObject("Резерв authored S4 arrival");S4Content.PhysicsSpaces.MoveTransient(reserve,S4InterestIndex.Surface);reserve.transform.position=foot+Vector3.up*.9f;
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
            pin.Expires=double.PositiveInfinity; // Удерживается через неизвестный durable outcome до Unlock после ACK/abort.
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
                // Только preload оплачиваемого Travel; исходный request/operation для quote и fingerprint не меняются.
                if(action=="service-quote"&&(string)args["action"]=="storage"&&args["params"] is JObject travel&&
                    (string)travel["command"]=="Travel")
                {action="storage";args=travel;}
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
                foreach(var target in targets){Guid pin=Guid.NewGuid();pins.Add(pin);await WaitS4Collision(pin,S4WorldBootstrap.Space(target.Room),target.Point,target.Room==Guid.Empty?6:.5f);}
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
        PhysicsScene S4PhysicsScene(string space) => S4WorldEnabled?S4Content.PhysicsSpaces.ForSpace(space):Physics.defaultPhysicsScene;
        PhysicsScene S4ActorPhysics(Session session)
        {
            if(!S4WorldEnabled)return Physics.defaultPhysicsScene;
            string space=S4CharacterSpace(session.Character);
            if(session.Player==null||!S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,space))throw new InvalidOperationException("S4_ACTOR_PHYSICS_SCOPE_MISMATCH");
            return S4PhysicsScene(space);
        }
        bool BindS4CommittedSpace(Session session)
        {
            if(!S4WorldEnabled||session.Player==null)return false;
            string space=S4CharacterSpace(session.Character);
            bool changed=!S4Content.PhysicsSpaces.ActorInSpace(session.Player.gameObject,space);
            if(changed)S4Content.PhysicsSpaces.BindActor(session.Player.gameObject,space,true);
            return changed;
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
            if(round.Space==S4InterestIndex.Surface?S4Content.CollisionReady(round.Space,center,radius):S4Content.RoomGeometryReady(round.Space)){round.StreamingBlockedAt=0;return true;}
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
