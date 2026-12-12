using System.Collections.Generic;
using UnityEngine;
namespace DevGame.Prototype.Core
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PrototypeWaterVolume:MonoBehaviour
    {
        private static readonly HashSet<PrototypeWaterVolume> volumes=new HashSet<PrototypeWaterVolume>();
        public float SurfaceLocalY=1;
        public float SurfaceY=>transform.TransformPoint(new Vector3(0,SurfaceLocalY,0)).y;
        private BoxCollider box;
        private void Awake(){box=GetComponent<BoxCollider>();box.isTrigger=true;}
        private void OnEnable(){volumes.Add(this);}
        private void OnDisable(){volumes.Remove(this);}
        private void OnValidate(){var shape=GetComponent<BoxCollider>();if(shape!=null)shape.isTrigger=true;}
        public bool Contains(Vector3 point)
        {
            if(!isActiveAndEnabled)return false;if(box==null)box=GetComponent<BoxCollider>();if(box==null||!box.enabled)return false;
            Vector3 local=transform.InverseTransformPoint(point)-box.center,half=box.size*.5f;
            return Mathf.Abs(local.x)<=half.x&&Mathf.Abs(local.y)<=half.y&&Mathf.Abs(local.z)<=half.z&&point.y<=SurfaceY;
        }
        public static bool TryFind(Vector3 bodyPoint,out PrototypeWaterVolume found,int sceneHandle=-1)
        {found=null;foreach(var volume in volumes)if(volume!=null&&(sceneHandle<0||volume.gameObject.scene.handle==sceneHandle)&&volume.Contains(bodyPoint)&&(found==null||volume.SurfaceY>found.SurfaceY))found=volume;return found!=null;}
    }
}
