using System;
using System.Collections;
using System.Collections.Generic;
using DevGame.Prototype.Core;
using Unity.Collections;
using UnityEngine;

namespace DevGame.Prototype.Gameplay
{
    public sealed class PrototypeSession
    {
        private const double HeartbeatSeconds = 10;
        private const double CheckpointSeconds = 2;
        private readonly GameplayApiClient api;
        private readonly PrototypeWorldState world;
        private readonly string characterId;
        private readonly string leaseId;
        private readonly long generation;
        private readonly string characterPath;
        private SnapshotDto persisted;
        private PrototypeAvatar avatar;
        private Vector3 position;
        private float health;
        private long revision;
        private long savedRevision;
        private double lastRenewal;
        private double lastCheckpoint;
        private ItemAction queuedAction;
        private bool closing;
        private readonly SessionSafety safety;
        private bool failureReported;
        public bool Complete { get; private set; }
        public bool Faulted => safety.Faulted;
        public string FailureCode => safety.FailureCode;

        private sealed class ItemAction
        {
            public string Id;
            public long Version;
            public bool Drop;
        }

        public PrototypeSession(GameplayApiClient api, PrototypeWorldState world, PrototypeAvatar avatar, LeaseDto lease, double requestedAt)
        {
            this.api = api;
            this.world = world;
            this.avatar = avatar;
            safety = new SessionSafety(requestedAt);
            avatar.Authority = safety.Authority;
            persisted = lease.snapshot;
            characterId = persisted.character_id;
            leaseId = lease.lease_id;
            generation = lease.generation;
            characterPath = api.ServerPath + "/characters/" + characterId;
            lastRenewal = requestedAt;
            lastCheckpoint = Time.realtimeSinceStartupAsDouble;
            position = persisted.position.ToVector();
            health = persisted.health;
            avatar.SetServerState(position, health);
            ApplyInventory(persisted);
            avatar.ItemIntent += OnItemIntent;
            avatar.StateChanged += Capture;
            avatar.RestoreFailed += Fail;
            avatar.Status.Value = new FixedString128Bytes("Восстановление позы");
            avatar.Ready.Value = false;
        }

        public static bool ValidSnapshot(SnapshotDto snapshot, string characterId)
        {
            if (snapshot == null || snapshot.character_id != characterId || snapshot.server_id != "prototype-zone" ||
                snapshot.world_id != "30000000-0000-0000-0000-000000000001" || snapshot.version <= 0 ||
                snapshot.checkpoint_sequence < 0 || snapshot.position == null || snapshot.items == null || snapshot.items.Length > 128 ||
                !ValidPosition(snapshot.position) || !float.IsFinite(snapshot.health) || snapshot.health < 0 || snapshot.health > 100) return false;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ItemDto item in snapshot.items)
                if (!ValidItem(item) || item.location != "character" || item.character_id != characterId || !ids.Add(item.item_id)) return false;
            return true;
        }

        public static bool ValidItem(ItemDto item) => item != null && Guid.TryParse(item.item_id, out _) && item.version > 0 &&
            (item.item_type == "scrap" || item.item_type == "medkit" || item.item_type == "ration") &&
            ((item.location == "ground" && item.position != null && ValidPosition(item.position) && string.IsNullOrEmpty(item.character_id)) ||
             (item.location == "character" && item.position == null && Guid.TryParse(item.character_id, out _)));

        private static bool ValidPosition(PositionDto value) => float.IsFinite(value.x) && float.IsFinite(value.y) &&
            float.IsFinite(value.z) && Mathf.Abs(value.x) <= 100000 && Mathf.Abs(value.y) <= 100000 && Mathf.Abs(value.z) <= 100000;

        public static InventoryEntry ToInventory(ItemDto item) => new InventoryEntry {
            Id = new FixedString64Bytes(item.item_id), Type = new FixedString32Bytes(item.item_type), Version = item.version };

        public static GroundItemEntry ToGround(ItemDto item) => new GroundItemEntry {
            Item = ToInventory(item), Position = item.position == null ? Vector3.zero : item.position.ToVector() };

        public void BeginClose()
        {
            closing = true;
            queuedAction = null;
            if (avatar == null) return;
            Capture(avatar);
            avatar.StopServerSimulation();
            avatar.ItemIntent -= OnItemIntent;
            avatar.StateChanged -= Capture;
            avatar.RestoreFailed -= Fail;
            avatar = null;
        }

        private void Capture(PrototypeAvatar source)
        {
            position = source.transform.position;
            health = source.Health.Value;
            revision++;
        }

        private void OnItemIntent(PrototypeAvatar source, string id, long version, bool drop)
        {
            if (closing || !CheckAuthority() || queuedAction != null) return;
            queuedAction = new ItemAction { Id = id, Version = version, Drop = drop };
        }

        public IEnumerator Run()
        {
            while (!closing && !Faulted)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (!CheckAuthority()) break;
                if (now - lastRenewal >= HeartbeatSeconds) yield return Heartbeat();
                else if (queuedAction != null)
                {
                    ItemAction action = queuedAction;
                    queuedAction = null;
                    yield return MutateItem(action);
                }
                else if (revision != savedRevision && now - lastCheckpoint >= CheckpointSeconds) yield return Checkpoint();
                else yield return null;
            }
            // Новая mutation после неизвестного исхода не может опираться на старую версию профиля.
            if (CheckAuthority() && revision != savedRevision) yield return Checkpoint();
            ApiResult<ReleaseDto> released = null;
            yield return api.Send<ReleaseDto>("POST", characterPath + "/lease/release", LeaseMutation(), result => released = result);
            if (released == null || !released.Success || !released.Value.released)
                Debug.LogWarning("PROTO_LEASE_RELEASE_UNCONFIRMED");
            Complete = true;
        }

        private LeaseMutationRequest LeaseMutation() => new LeaseMutationRequest {
            operation_id = Guid.NewGuid().ToString(), lease_id = leaseId, generation = generation };

        private IEnumerator Heartbeat()
        {
            double began = Time.realtimeSinceStartupAsDouble;
            ApiResult<LeaseDto> result = null;
            yield return api.Send<LeaseDto>("POST", characterPath + "/lease/heartbeat", LeaseMutation(), value => result = value, CheckAuthority);
            if (!CheckAuthority()) yield break;
            if (result == null || !result.Success || result.Value.lease_id != leaseId || result.Value.generation != generation ||
                !AcceptSnapshot(result.Value.snapshot)) { Fail(result?.Code ?? "PROTO_HEARTBEAT_INVALID"); yield break; }
            if (!safety.Renew(Time.realtimeSinceStartupAsDouble, began)) { ReportFailure(); yield break; }
            lastRenewal = began;
        }

        private IEnumerator Checkpoint()
        {
            if (!CheckAuthority()) yield break;
            long capturedRevision = revision;
            var request = new CheckpointRequest {
                operation_id = Guid.NewGuid().ToString(), lease_id = leaseId, generation = generation,
                expected_version = persisted.version, sequence = checked(persisted.checkpoint_sequence + 1),
                position = PositionDto.From(position), health = health };
            ApiResult<SnapshotDto> result = null;
            yield return api.Send<SnapshotDto>("PUT", characterPath + "/checkpoint", request, value => result = value, CheckAuthority);
            if (!CheckAuthority()) yield break;
            lastCheckpoint = Time.realtimeSinceStartupAsDouble;
            if (result == null || !result.Success || !AcceptSnapshot(result.Value)) { Fail(result?.Code ?? "PROTO_CHECKPOINT_INVALID"); yield break; }
            savedRevision = capturedRevision;
        }

        private IEnumerator MutateItem(ItemAction action)
        {
            if (avatar == null || !CheckAuthority() || !avatar.HasServerAuthority() || avatar.Health.Value <= 0) yield break;
            ItemDto inventoryItem = Array.Find(persisted.items, candidate => candidate.item_id == action.Id);
            Vector3 dropPosition = avatar.transform.position + avatar.transform.forward;
            if (action.Drop)
            {
                if (world.GroundItems.Count >= 512 || inventoryItem == null || inventoryItem.version != action.Version ||
                    !avatar.StreamingReadyFor(dropPosition, 0.2f)) { SetStatus("Предмет недоступен"); yield break; }
                if (!Physics.Raycast(dropPosition + Vector3.up * 2, Vector3.down, out RaycastHit ground, 6, ~0, QueryTriggerInteraction.Ignore))
                { SetStatus("Нет поверхности для предмета"); yield break; }
                dropPosition = ground.point + Vector3.up * 0.3f;
            }
            else
            {
                if (!world.TryFind(action.Id, out GroundItemEntry ground) || ground.Item.Version != action.Version ||
                    Vector3.Distance(avatar.transform.position, ground.Position) > PrototypeAvatar.InteractionDistance ||
                    Physics.Linecast(avatar.transform.position + Vector3.up * 1.4f, ground.Position, ~0, QueryTriggerInteraction.Ignore))
                { SetStatus("Предмет далеко или закрыт"); yield break; }
            }
            object request = action.Drop ? (object)new DropRequest {
                operation_id = Guid.NewGuid().ToString(), character_id = characterId, lease_id = leaseId, generation = generation,
                expected_version = action.Version, position = PositionDto.From(dropPosition) } : new PickupRequest {
                operation_id = Guid.NewGuid().ToString(), character_id = characterId, lease_id = leaseId, generation = generation,
                expected_version = action.Version };
            if (!CheckAuthority()) yield break;
            ApiResult<ItemMutationDto> result = null;
            yield return api.Send<ItemMutationDto>("POST", api.ServerPath + "/items/" + action.Id + (action.Drop ? "/drop" : "/pickup"),
                request, value => result = value, CheckAuthority);
            if (!CheckAuthority()) yield break;
            if (result != null && result.Success && ValidItem(result.Value.item) && result.Value.item.item_id == action.Id &&
                (action.Drop ? result.Value.item.location == "ground" :
                 result.Value.item.location == "character" && result.Value.item.character_id == characterId) &&
                AcceptSnapshot(result.Value.snapshot))
            {
                ItemDto item = result.Value.item;
                world.ApplyGroundItem(ToGround(item), item.location == "ground");
                SetStatus(action.Drop ? "Предмет выброшен и сохранён" : "Предмет подобран и сохранён");
                yield break;
            }
            string code = result?.Code ?? "PROTO_ITEM_RESPONSE_INVALID";
            if (result == null || result.Success || result.UnknownOutcome) Fail(code);
            else if (!safety.ObserveItemFailure(result.Status, code)) ReportFailure();
            else SetStatus("Действие отклонено: " + code);
        }

        private bool AcceptSnapshot(SnapshotDto snapshot)
        {
            if (!ValidSnapshot(snapshot, characterId)) return false;
            if (snapshot.version < persisted.version || snapshot.checkpoint_sequence < persisted.checkpoint_sequence) return true;
            persisted = snapshot;
            // ACK несёт сохранённую позу, но активная симуляция могла уже продвинуться дальше.
            ApplyInventory(snapshot);
            return true;
        }

        private void ApplyInventory(SnapshotDto snapshot)
        {
            if (avatar == null) return;
            avatar.Inventory.Clear();
            foreach (ItemDto item in snapshot.items) avatar.Inventory.Add(ToInventory(item));
        }

        private void Fail(string code)
        {
            safety.Fail(code);
            ReportFailure();
        }

        public bool CheckAuthority()
        {
            if (Complete) return false;
            if (safety.Check(Time.realtimeSinceStartupAsDouble)) return true;
            ReportFailure();
            return false;
        }

        private void ReportFailure()
        {
            if (avatar != null) avatar.Ready.Value = false;
            queuedAction = null;
            if (failureReported) return;
            failureReported = true;
            SetStatus("Сессия остановлена: " + FailureCode);
            Debug.LogError("PROTO_SESSION_FAILED " + FailureCode);
        }

        private void SetStatus(string value)
        {
            // Коды API ограничены контрактом, текст не содержит credentials/полного ответа.
            if (avatar != null) avatar.Status.Value = new FixedString128Bytes(value.Length > 50 ? value.Substring(0, 50) : value);
        }
    }
}
