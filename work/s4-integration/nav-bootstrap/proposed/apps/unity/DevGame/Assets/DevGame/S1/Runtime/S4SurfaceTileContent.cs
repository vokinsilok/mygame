using System;
using UnityEngine;
using UnityEngine.AI;

namespace DevGame.S1
{
    public enum S4SurfaceTileRole { Collision, Visual }

    // Один marker на корне подготовленной статической сцены; сетевые актёры создаёт dedicated отдельно.
    public sealed class S4SurfaceTileContent : MonoBehaviour
    {
        public string TileId;
        public string ContentRevision;
        public S4SurfaceTileRole Role;
        public NavMeshData Navigation;
        public Vector3 NavigationPosition=Vector3.zero;
        public Quaternion NavigationRotation=Quaternion.identity;
        NavMeshDataInstance navigationInstance;
        NavMeshData boundNavigation;
        Vector3 boundPosition;
        Quaternion boundRotation;

        public bool NavigationReady=>Application.isPlaying&&Role==S4SurfaceTileRole.Collision&&isActiveAndEnabled&&
            Navigation!=null&&navigationInstance.valid&&boundNavigation==Navigation&&
            boundPosition.Equals(NavigationPosition)&&boundRotation.Equals(NavigationRotation);

        // Только loader после проверки bindings. Editor/OnEnable не регистрируют ещё не привязанный asset.
        public bool BindNavigation()
        {
            if(!Application.isPlaying||Role!=S4SurfaceTileRole.Collision||!isActiveAndEnabled)return false;
            if(NavigationReady)return true;
            RemoveOwnNavigation();
            float length=NavigationRotation.x*NavigationRotation.x+NavigationRotation.y*NavigationRotation.y+
                NavigationRotation.z*NavigationRotation.z+NavigationRotation.w*NavigationRotation.w;
            if(Navigation==null||!float.IsFinite(NavigationPosition.x)||!float.IsFinite(NavigationPosition.y)||
                !float.IsFinite(NavigationPosition.z)||!float.IsFinite(length)||Mathf.Abs(length-1)>.001f)return false;
            try
            {
                navigationInstance=NavMesh.AddNavMeshData(Navigation,NavigationPosition,NavigationRotation);
                if(!navigationInstance.valid){RemoveOwnNavigation();return false;}
                boundNavigation=Navigation;boundPosition=NavigationPosition;boundRotation=NavigationRotation;
                return true;
            }
            catch(Exception){RemoveOwnNavigation();return false;}
        }
        void RemoveOwnNavigation()
        {
            if(navigationInstance.valid)navigationInstance.Remove();
            navigationInstance=default;boundNavigation=null;
        }
        void OnDisable()=>RemoveOwnNavigation();
        void OnDestroy()=>RemoveOwnNavigation();
    }
}
