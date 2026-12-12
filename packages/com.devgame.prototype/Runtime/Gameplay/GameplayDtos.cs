using System;
using UnityEngine;

namespace DevGame.Prototype.Gameplay
{
    [Serializable] public sealed class PositionDto
    {
        public float x;
        public float y;
        public float z;
        public Vector3 ToVector() => new Vector3(x, y, z);
        public static PositionDto From(Vector3 value) => new PositionDto { x = value.x, y = value.y, z = value.z };
    }
    [Serializable] public sealed class ItemDto
    {
        public string item_id;
        public string item_type;
        public long version;
        public string location;
        public string character_id;
        public PositionDto position;
    }
    [Serializable] public sealed class SnapshotDto
    {
        public string character_id;
        public string world_id;
        public string server_id;
        public long version;
        public long checkpoint_sequence;
        public PositionDto position;
        public float health;
        public ItemDto[] items;
    }
    [Serializable] public sealed class LeaseDto
    {
        public string lease_id;
        public long generation;
        public string expires_at;
        public SnapshotDto snapshot;
    }
    [Serializable] public sealed class ItemsDto { public ItemDto[] items; public bool truncated; }
    [Serializable] public sealed class ItemMutationDto { public SnapshotDto snapshot; public ItemDto item; }
    [Serializable] public sealed class ReleaseDto { public bool released; public long generation; }
    [Serializable] public sealed class ErrorBodyDto { public string code; public string message; }
    [Serializable] public sealed class ErrorDto { public ErrorBodyDto error; }
    [Serializable] public sealed class LeaseRequest { public string operation_id; public string owner_id; }
    [Serializable] public sealed class LeaseMutationRequest
    {
        public string operation_id;
        public string lease_id;
        public long generation;
    }
    [Serializable] public sealed class CheckpointRequest
    {
        public string operation_id;
        public string lease_id;
        public long generation;
        public long expected_version;
        public long sequence;
        public PositionDto position;
        public float health;
    }
    [Serializable] public sealed class PickupRequest
    {
        public string operation_id;
        public string character_id;
        public string lease_id;
        public long generation;
        public long expected_version;
    }
    [Serializable] public sealed class DropRequest
    {
        public string operation_id;
        public string character_id;
        public string lease_id;
        public long generation;
        public long expected_version;
        public PositionDto position;
    }
}
