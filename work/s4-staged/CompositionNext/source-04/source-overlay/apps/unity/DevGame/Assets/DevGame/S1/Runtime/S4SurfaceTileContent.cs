using UnityEngine;

namespace DevGame.S1
{
    public enum S4SurfaceTileRole { Collision, Visual }

    // Один marker на корне подготовленной статической сцены; сетевые актёры создаёт dedicated отдельно.
    public sealed class S4SurfaceTileContent : MonoBehaviour
    {
        public string TileId;
        public string ContentRevision;
        public S4SurfaceTileRole Role;
    }
}
