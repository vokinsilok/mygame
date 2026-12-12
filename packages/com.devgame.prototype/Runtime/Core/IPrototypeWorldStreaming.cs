using System.Collections.Generic;
using UnityEngine;

namespace DevGame.Prototype.Core
{
    public interface IPrototypeWorldStreaming
    {
        void SetTargets(IReadOnlyList<Transform> targets);
        bool IsCollisionReady(Vector3 position, float radius);
        void BeginShutdown();
        bool IsShutdownComplete { get; }
    }

    public interface IPrototypeWorldLayout
    {
        Vector3 SpawnPosition { get; }
        bool TryGetDangerZone(out Vector3 center, out Vector2 radii);
    }
}
