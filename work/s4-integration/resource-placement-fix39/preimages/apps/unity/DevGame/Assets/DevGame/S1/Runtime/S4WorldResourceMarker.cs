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
        static readonly Dictionary<string,List<S4WorldResourceMarker>> live=new Dictionary<string,List<S4WorldResourceMarker>>(StringComparer.Ordinal);
        void OnEnable(){if(string.IsNullOrEmpty(Anchor))return;if(!live.TryGetValue(Anchor,out var list))live[Anchor]=list=new List<S4WorldResourceMarker>();list.Add(this);}
        void OnDisable(){if(Anchor!=null&&live.TryGetValue(Anchor,out var list)){list.Remove(this);if(list.Count==0)live.Remove(Anchor);}}
        public static bool Present(string anchor,string signature,Vector3 point)
        {
            if(!live.TryGetValue(anchor,out var list))return false;
            foreach(var marker in list)if(marker!=null&&marker.isActiveAndEnabled&&marker.ContentSignature==signature&&(marker.transform.position-point).sqrMagnitude<.0004f&&
                marker.gameObject.scene.GetPhysicsScene()==Physics.defaultPhysicsScene&&marker.TryGetComponent<Collider>(out var shape)&&shape.enabled&&shape.isTrigger)return true;
            return false;
        }
    }
}
