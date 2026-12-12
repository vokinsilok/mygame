using System;
using UnityEngine;

namespace DevGame.S1
{
    // Аннотация реального здания, а не объём защиты. Крыша/стены всё равно проверяются raycast.
    public sealed class S4ShelterStructure : MonoBehaviour
    {
        public string StructureId;
        Guid world;
        string space, generation;

        // Runtime scope выдаёт владелец загруженной геометрии; не serializable client input.
        public void BindScope(Guid worldId, string spaceId, string geometryGeneration)
        {
            if (worldId == Guid.Empty || string.IsNullOrWhiteSpace(spaceId) || string.IsNullOrWhiteSpace(geometryGeneration))
                throw new ArgumentException("S4_SHELTER_STRUCTURE_SCOPE");
            world = worldId; space = spaceId; generation = geometryGeneration;
        }

        public bool SameStructure(S4ShelterStructure other)
        {
            if (other == null) return false;
            if (ReferenceEquals(this, other)) return true;
            return world != Guid.Empty && other.world == world && !string.IsNullOrWhiteSpace(StructureId) &&
                string.Equals(StructureId, other.StructureId, StringComparison.Ordinal) &&
                string.Equals(space, other.space, StringComparison.Ordinal) &&
                string.Equals(generation, other.generation, StringComparison.Ordinal);
        }
    }
}
