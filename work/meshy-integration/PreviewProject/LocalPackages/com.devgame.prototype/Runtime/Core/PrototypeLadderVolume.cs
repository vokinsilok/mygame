using System.Collections.Generic;
using UnityEngine;
namespace DevGame.Prototype.Core
{
    public sealed class PrototypeLadderVolume:MonoBehaviour
    {
        private static readonly HashSet<PrototypeLadderVolume> volumes=new HashSet<PrototypeLadderVolume>();
        public Vector3 LocalBottom=Vector3.zero,LocalTop=new Vector3(0,3,0);
        public float AttachDistance=.8f,ClimbSpeed=1.2f;
        public Vector3 Bottom=>transform.TransformPoint(LocalBottom);
        public Vector3 Top=>transform.TransformPoint(LocalTop);
        public Vector3 Closest(Vector3 point)
        {Vector3 a=Bottom,d=Top-a;float denominator=d.sqrMagnitude;return denominator<.01f?a:a+d*Mathf.Clamp01(Vector3.Dot(point-a,d)/denominator);}
        private void OnEnable(){volumes.Add(this);}
        private void OnDisable(){volumes.Remove(this);}
        public static bool TryFind(Vector3 foot,out PrototypeLadderVolume found,int sceneHandle=-1)
        {found=null;float best=float.PositiveInfinity;foreach(var v in volumes){if(v==null||!v.isActiveAndEnabled||sceneHandle>=0&&v.gameObject.scene.handle!=sceneHandle||v.Top.y-v.Bottom.y<.5f)continue;float d=(v.Closest(foot)-foot).sqrMagnitude;float radius=Mathf.Clamp(v.AttachDistance,.2f,1);if(d<=radius*radius&&d<best){found=v;best=d;}}return found!=null;}
    }
}
