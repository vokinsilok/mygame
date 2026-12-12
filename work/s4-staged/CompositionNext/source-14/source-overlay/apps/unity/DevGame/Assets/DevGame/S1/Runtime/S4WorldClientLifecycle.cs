using System;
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
        bool pending, ackComplete;
        double deadline, nextAck;
        IPrototypeWorldStreaming scoped;
        readonly List<Transform> targets = new List<Transform>(1);
        public string CurrentSpace { get; private set; }
        public IPrototypeWorldStreaming Streaming => scoped;
        public void Bind(S1Game owner, Guid world, string currentAdmission)
        {
            if (game != null) StopUsers();
            generation=positionRevision=0;challenge=null;CurrentSpace=null;pending=ackComplete=false;
            game = owner; content = game.GetComponent<S4WorldBootstrap>(); admission = currentAdmission;
            if (game.IsDedicated || game.Network.IsServer || content == null || !content.Initialized || content.WorldId != world || string.IsNullOrEmpty(admission))
                throw new InvalidOperationException("S4_CLIENT_CONTENT_NOT_BOUND");
            scoped = content.ForSpace(() => game.LocalPlayer!=null&&content.PhysicsSpaces.ActorInSpace(game.LocalPlayer.gameObject,CurrentSpace)?CurrentSpace:"pending");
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
                content.BindRemoteGeometryGeneration((string)value["geometryGeneration"]);
                rooms.ConfigureS4RoomScope(content.WorldId, (string)value["geometryGeneration"]);
                if(S4WorldBootstrap.TryRoom(space,out var roomId))
                {
                    if(!(value["room"] is JObject room))throw new InvalidOperationException("S4_CLIENT_ROOM_GEOMETRY_MISSING");
                    var bunker=room.ToObject<S3StorageBunker>();if(bunker==null||bunker.Id!=roomId)throw new InvalidOperationException("S4_CLIENT_ROOM_GEOMETRY_ID");
                    rooms.ApplyRooms(new[]{bunker});
                }
                else if(value["room"]!=null)throw new InvalidOperationException("S4_CLIENT_SURFACE_WITH_ROOM");
                if (pin != Guid.Empty) content.Release(pin);
                pin = Guid.NewGuid(); content.Pin(pin, space, point, 2);
                generation = current; positionRevision = revision; challenge = nonce.ToString("N");
                CurrentSpace = space; content.PhysicsSpaces.SetVisibleSpace(space);content.Surface.SetVisualsEnabled(space==S4InterestIndex.Surface); destination = point; pending = true; ackComplete = false;
                deadline = Time.realtimeSinceStartupAsDouble + 40; nextAck = 0;
            }
            catch (Exception) { Fail("S4_CLIENT_WORLD_CONTENT_REJECTED"); }
        }
        void Update()
        {
            if (game == null || !game.Network.IsConnectedClient || content.Stopping) return;
            targets.Clear();
            var player = game.LocalPlayer;
            if (player != null && CurrentSpace == S4InterestIndex.Surface && content.PhysicsSpaces.ActorInSpace(player.gameObject,CurrentSpace)) targets.Add(player.transform);
            content.Surface.SetTargets(targets);
            // Сервер публикует только объекты текущего observer space. Собственный avatar дополнительно
            // ждёт authoritative S4WorldSpace: offer не даёт права двигаться/переносить server state.
            foreach(var network in game.Network.SpawnManager.SpawnedObjectsList)
            {
                var body=network.GetComponent<S1Player>();if(body==null)continue;
                string space=body.IsOwner?body.S4WorldSpace.Value.ToString():CurrentSpace;
                if(string.IsNullOrEmpty(space)||space!=CurrentSpace)continue;
                if(!content.PhysicsSpaces.ActorInSpace(body.gameObject,space))content.PhysicsSpaces.BindActor(body.gameObject,space,false);
            }
            if (pending && !content.CollisionReady(CurrentSpace, destination, .5f))
            {
                if (!string.IsNullOrEmpty(content.Surface.Failure) || Time.realtimeSinceStartupAsDouble > deadline) Fail("S4_CLIENT_COLLISION_NOT_READY");
                return;
            }
            if (challenge == null || ackComplete || Time.realtimeSinceStartupAsDouble < nextAck) return;
            pending = false; nextAck = Time.realtimeSinceStartupAsDouble + 1;
            var reply = new JObject { ["world"] = content.WorldId.ToString("D"), ["revision"] = content.Revision,
                ["manifest"] = content.ManifestSha256, ["admission"] = admission, ["challenge"] = challenge,
                ["generation"] = generation, ["positionRevision"] = positionRevision };
            string json = reply.ToString(Newtonsoft.Json.Formatting.None);
            using (var writer = new FastBufferWriter(json.Length * 2 + 32, Allocator.Temp))
            { writer.WriteValueSafe(json); game.Network.CustomMessagingManager.SendNamedMessage("s4-world-accept", NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced); }
            // Сохраняем destination pin до появления/реального прибытия local transform и смены targets.
            if (pin != Guid.Empty && player != null && player.S4WorldSpace.Value.ToString()==CurrentSpace && (player.transform.position - destination).sqrMagnitude < 4 && content.CollisionReady(CurrentSpace, player.transform.position, .5f))
            { content.Release(pin); pin = Guid.Empty; ackComplete = true; }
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
