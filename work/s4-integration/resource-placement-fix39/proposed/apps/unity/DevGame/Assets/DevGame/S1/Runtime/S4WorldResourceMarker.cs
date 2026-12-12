using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace DevGame.S1
{
    // Query marker в собственной collision tile; solid colliders принадлежат прежней геометрии.
    [DisallowMultipleComponent] public sealed class S4WorldResourceMarker:MonoBehaviour
    {
        public string Anchor,ContentSignature;
        // Только принадлежащие источнику shapes, проверенные producer; ссылки внутри одной collision scene.
        public Collider[] OwnedObstacles=Array.Empty<Collider>();
        static readonly Dictionary<string,List<S4WorldResourceMarker>> live=new Dictionary<string,List<S4WorldResourceMarker>>(StringComparer.Ordinal);
        void OnEnable(){if(string.IsNullOrEmpty(Anchor))return;if(!live.TryGetValue(Anchor,out var list))live[Anchor]=list=new List<S4WorldResourceMarker>();list.Add(this);}
        void OnDisable(){if(Anchor!=null&&live.TryGetValue(Anchor,out var list)){list.Remove(this);if(list.Count==0)live.Remove(Anchor);}}
        static bool Matches(S4WorldResourceMarker marker,string signature,Vector3 point)=>
            marker!=null&&marker.isActiveAndEnabled&&marker.ContentSignature==signature&&(marker.transform.position-point).sqrMagnitude<.0004f&&
            marker.gameObject.scene.GetPhysicsScene()==Physics.defaultPhysicsScene&&marker.TryGetComponent<Collider>(out var shape)&&shape.enabled&&shape.isTrigger;
        public static bool Present(string anchor,string signature,Vector3 point)
        {
            if(!live.TryGetValue(anchor,out var list))return false;
            foreach(var marker in list)if(Matches(marker,signature,point))return true;
            return false;
        }
        public static bool OwnsObstacle(string anchor,string signature,Vector3 point,Collider obstacle)
        {
            if(!(obstacle is BoxCollider)||!obstacle.enabled||!obstacle.gameObject.activeInHierarchy||obstacle.isTrigger||obstacle.attachedRigidbody!=null||!live.TryGetValue(anchor,out var list))return false;
            foreach(var marker in list)
                if(Matches(marker,signature,point)&&marker.gameObject.scene==obstacle.gameObject.scene&&marker.OwnedObstacles!=null&&Array.IndexOf(marker.OwnedObstacles,obstacle)>=0)return true;
            return false;
        }
    }
}
