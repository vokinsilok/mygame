#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Globalization;
using DevGame.Checkpoints;
using UnityEngine;
namespace DevGame.V01.Gameplay.Server
{
    public static class CheckpointPose
    {
        // Round-trip binary32: сохраняется представимое Unity значение, decimal codec не округляется.
        public static decimal Number(float value)
        {if(!float.IsFinite(value))throw new ArgumentException("POSE_NONFINITE");return decimal.Parse(value.ToString("R",CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture);}
        public static DecimalPosition Position(Vector3 p)=>new DecimalPosition(Number(p.x),Number(p.y),Number(p.z));
        public static DecimalRotation Rotation(Quaternion q)
        {if(q.x!=0||q.z!=0)throw new InvalidOperationException("POSE_UPRIGHT_REQUIRED");return new DecimalRotation(0,Number(q.y),0,Number(q.w));}
        public static Vector3 RestorePosition(CheckpointCapture c)=>new Vector3((float)c.Position.X,(float)c.Position.Y,(float)c.Position.Z);
        public static float RestoreYaw(CheckpointCapture c)
        {if(c.Rotation.X!=0||c.Rotation.Z!=0)throw new InvalidOperationException("POSE_UPRIGHT_REQUIRED");float y=(float)c.Rotation.Y,w=(float)c.Rotation.W;return Mathf.Atan2(2*w*y,1-2*y*y)*Mathf.Rad2Deg;}
    }
}
#endif
