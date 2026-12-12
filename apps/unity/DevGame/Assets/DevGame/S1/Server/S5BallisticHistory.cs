using System;
using UnityEngine;

namespace DevGame.S1.Server
{
    // Server-owned, transient history. No client timestamp or durable state participates.
    public struct S5BallisticPose
    {
        public double At;
        public Vector3 Position,Scale,Center;
        public Quaternion Rotation;
        public float Radius,Height;
        public bool Protected;
        public string Space;
        public int RestoreFrame;
        public Matrix4x4 LocalToWorld=>Matrix4x4.TRS(Position,Rotation,Scale);
        public Bounds Bounds
        {
            get
            {
                float radius=Radius*Scale.x;
                Vector3 center=LocalToWorld.MultiplyPoint3x4(Center);
                Vector3 ends=Rotation*Vector3.up*(Mathf.Max(0,Height*.5f-Radius)*Scale.x);
                var bounds=new Bounds(center+ends,Vector3.one*(radius*2));
                bounds.Encapsulate(new Bounds(center-ends,Vector3.one*(radius*2)));
                return bounds;
            }
        }
    }

    public sealed class S5BallisticHistory
    {
        public const double MaximumRewindSeconds=.15,MaximumSampleGapSeconds=.1;
        public const int Capacity=32;
        readonly S5BallisticPose[] poses=new S5BallisticPose[Capacity];
        int first,count;
        public int Count=>count;
        public void Clear(){Array.Clear(poses,0,poses.Length);first=count=0;}
        static bool UniformScale(Vector3 scale)=>float.IsFinite(scale.sqrMagnitude)&&scale.x>0&&
            Mathf.Abs(scale.x-scale.y)<.00001f&&Mathf.Abs(scale.x-scale.z)<.00001f;
        public void Record(S5BallisticPose pose)
        {
            if(!double.IsFinite(pose.At)||!UniformScale(pose.Scale)||!float.IsFinite(pose.Position.sqrMagnitude)||
                !float.IsFinite(pose.Center.sqrMagnitude)||!float.IsFinite(pose.Radius)||!float.IsFinite(pose.Height)||
                !float.IsFinite(pose.Rotation.x)||!float.IsFinite(pose.Rotation.y)||!float.IsFinite(pose.Rotation.z)||!float.IsFinite(pose.Rotation.w)||
                pose.Radius<=0||pose.Height<2*pose.Radius||string.IsNullOrEmpty(pose.Space))
            {Clear();return;}
            if(count>0)
            {
                var last=poses[(first+count-1)%Capacity];double dt=pose.At-last.At;
                // Never interpolate through a restore, room change, hitch, scale change or discontinuity.
                if(dt<=0||dt>MaximumSampleGapSeconds||last.Space!=pose.Space||last.RestoreFrame!=pose.RestoreFrame||
                    last.Scale!=pose.Scale||(pose.Position-last.Position).sqrMagnitude>Math.Pow(.1+12*Math.Max(0,dt),2))Clear();
                else if(dt<1d/120)return;
            }
            if(count==Capacity){first=(first+1)%Capacity;count--;}
            poses[(first+count++)%Capacity]=pose;
        }
        public bool TrySample(double at,double now,out S5BallisticPose pose)
        {
            pose=default;
            if(!double.IsFinite(at)||!double.IsFinite(now)||at>now||now-at>MaximumRewindSeconds+.000001||count==0)return false;
            var oldest=poses[first];var newest=poses[(first+count-1)%Capacity];
            if(at<oldest.At||at>newest.At)return false; // no extrapolation or invented pre-join history
            if(at==newest.At){pose=newest;return true;}
            for(int i=count-2;i>=0;i--)
            {
                var a=poses[(first+i)%Capacity];var b=poses[(first+i+1)%Capacity];
                if(at<a.At)continue;
                if(b.At<=a.At||b.At-a.At>MaximumSampleGapSeconds||a.Space!=b.Space||a.RestoreFrame!=b.RestoreFrame)return false;
                float t=(float)((at-a.At)/(b.At-a.At));pose=a;pose.At=at;
                pose.Position=Vector3.Lerp(a.Position,b.Position,t);pose.Rotation=Quaternion.Slerp(a.Rotation,b.Rotation,t);
                pose.Center=Vector3.Lerp(a.Center,b.Center,t);pose.Radius=Mathf.Lerp(a.Radius,b.Radius,t);pose.Height=Mathf.Lerp(a.Height,b.Height,t);
                pose.Protected=a.Protected||b.Protected;return true;
            }
            return false;
        }
        public static double RewindSeconds(ulong serverMeasuredRttMilliseconds,double receivedAt,double launchedAt)
        {
            if(!double.IsFinite(receivedAt)||!double.IsFinite(launchedAt)||launchedAt<receivedAt)return 0;
            // Includes server persistence latency, within the same hard150ms cap. RTT is transport-owned.
            return Math.Min(MaximumRewindSeconds,serverMeasuredRttMilliseconds/2000d+launchedAt-receivedAt);
        }
    }
}
