using System;
using System.Collections.Generic;
using Unity.Netcode;

namespace DevGame.Prototype.Core
{
    public sealed class PrototypeWorldState : NetworkBehaviour
    {
        public NetworkList<GroundItemEntry> GroundItems;
        private readonly Dictionary<string, long> knownVersions = new Dictionary<string, long>();

        private void Awake() => GroundItems = new NetworkList<GroundItemEntry>();

        public bool TryFind(string id, out GroundItemEntry entry)
        {
            foreach (GroundItemEntry candidate in GroundItems)
                if (candidate.Item.Id.ToString() == id) { entry = candidate; return true; }
            entry = default;
            return false;
        }

        public void ApplyGroundItem(GroundItemEntry entry, bool onGround)
        {
            if (!IsServer) throw new InvalidOperationException("PROTO_SERVER_REQUIRED");
            string id = entry.Item.Id.ToString();
            if (knownVersions.TryGetValue(id, out long knownVersion) && knownVersion > entry.Item.Version) return;
            // Tombstone сохраняет версию исчезнувшего предмета, чтобы поздний ACK не воскресил его на земле.
            if (!knownVersions.ContainsKey(id) && knownVersions.Count >= 768)
                throw new InvalidOperationException("PROTO_GROUND_TRACKING_LIMIT");
            knownVersions[id] = entry.Item.Version;
            for (int index = 0; index < GroundItems.Count; index++)
            {
                if (!GroundItems[index].Item.Id.Equals(entry.Item.Id)) continue;
                if (GroundItems[index].Item.Version > entry.Item.Version) return;
                if (onGround) GroundItems[index] = entry;
                else GroundItems.RemoveAt(index);
                return;
            }
            if (onGround && GroundItems.Count < 512) GroundItems.Add(entry);
        }
    }
}
