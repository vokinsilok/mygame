using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DevGame.V01.Presentation.R4
{
    /// <summary>Технический r4 sample. Собственные clocks не меняют время дыхания Idle.</summary>
    public sealed class NaturalForwardSample : IDisposable
    {
        public const float MaximumCorrection=.12f;
        public static readonly float[] ReferenceSpeeds={0,.6451613f,3.5f,6};
        private readonly PlayableGraph graph;
        private readonly AnimationMixerPlayable mixer;
        private readonly AnimationClipPlayable[] motions;
        private readonly Transform[] feet, knees, thighs;
        private readonly Vector3[] contactLocal, locks=new Vector3[2];
        private readonly bool[] locked=new bool[2];
        private readonly Vector3[] requested=new Vector3[2],applied=new Vector3[2];
        private readonly SkinnedMeshRenderer skin;
        private readonly Mesh mesh=new Mesh();
        private readonly int[][] soles;
        public float MaximumRequestedCorrection {get;private set;}
        public float MaximumReachError {get;private set;}
        public bool CorrectionWithinBound {get;private set;}=true;
        public double[] ClipTimes=>motions.Select(x=>x.GetTime()).ToArray();
        public float[] Weights {get;private set;}=new float[4];
        public Vector3[] Proxies=>feet.Select((t,i)=>t.TransformPoint(contactLocal[i])).ToArray();
        public float[] SoleHeights {get;private set;}=new float[2];
        public Vector3[] Vertices=>mesh.vertices;
        public NaturalForwardSample(Animator animator,SkinnedMeshRenderer renderer,AnimationClip[] clips,int[] anchors)
        {
            if(clips.Length!=4 || clips.Any(x=>x==null))throw new ArgumentException("CHAR_R4_CLIPS_REQUIRED");
            skin=renderer;var bones=animator.GetComponentsInChildren<Transform>();
            feet=new[]{"l","r"}.Select(s=>bones.Single(t=>t.name=="jnt_"+s+"_foot")).ToArray();
            knees=new[]{"l","r"}.Select(s=>bones.Single(t=>t.name=="jnt_"+s+"_leg")).ToArray();
            thighs=new[]{"l","r"}.Select(s=>bones.Single(t=>t.name=="jnt_"+s+"_up_leg")).ToArray();
            animator.enabled=false;skin.BakeMesh(mesh);var bind=mesh.vertices.Select(skin.transform.TransformPoint).ToArray();
            contactLocal=feet.Select((t,i)=>t.InverseTransformPoint(bind[anchors[i]])).ToArray();
            soles=new[]{Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x<-.08f).ToArray(),Enumerable.Range(0,bind.Length).Where(i=>bind[i].y<.045f&&bind[i].x>.08f).ToArray()};
            animator.runtimeAnimatorController=null;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;animator.enabled=true;
            graph=PlayableGraph.Create("Forward r4 isolated sample");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer=AnimationMixerPlayable.Create(graph,4);motions=new AnimationClipPlayable[4];
            for(int i=0;i<4;i++){motions[i]=AnimationClipPlayable.Create(graph,clips[i]);motions[i].SetApplyFootIK(false);motions[i].SetSpeed(0);graph.Connect(motions[i],0,mixer,i);}
            var output=AnimationPlayableOutput.Create(graph,"Character",animator);output.SetSourcePlayable(mixer);graph.Play();
        }
        public static float[] BlendWeights(float speed)
        {
            if(!float.IsFinite(speed)||speed<0||speed>6.60001f)throw new ArgumentOutOfRangeException(nameof(speed));
            var w=new float[4];if(speed>=6){w[3]=1;return w;}
            int i=0;while(i<2&&speed>ReferenceSpeeds[i+1])i++;
            float f=(speed-ReferenceSpeeds[i])/(ReferenceSpeeds[i+1]-ReferenceSpeeds[i]);w[i]=1-f;w[i+1]=f;return w;
        }
        /// <summary>Время монотонное, displacement — только известное presentation-перемещение, root не записывается.</summary>
        public void Evaluate(float time,float speed,float dt,Vector3 displacement,bool correct=true)
        {
            if(!float.IsFinite(time)||time<0||!float.IsFinite(dt)||dt<0||dt>.25f)throw new ArgumentOutOfRangeException(nameof(time));
            Array.Clear(requested,0,2);Array.Clear(applied,0,2);
            Weights=BlendWeights(speed);MaximumRequestedCorrection=0;MaximumReachError=0;CorrectionWithinBound=true;
            for(int i=0;i<4;i++){motions[i].SetTime(motions[i].GetTime()+dt*(i==3&&speed>6?speed/6:1));mixer.SetInputWeight(i,Weights[i]);}
            graph.Evaluate(0);
            int dominant=1;for(int i=2;i<4;i++)if(Weights[i]>Weights[dominant])dominant=i;
            float seconds=dominant==1?1.2f:dominant==2?.7f:.6f;
            float stance=dominant==1?.62f:dominant==2?.28f:1f/6;
            float rate=dominant==3&&speed>6?speed/6:1;
            for(int side=0;side<2;side++)
            {
                float phase=Mathf.Repeat((float)motions[dominant].GetTime()/seconds+side*.5f,1);
                bool contact=speed>0&&phase<=stance;
                var proxy=feet[side].TransformPoint(contactLocal[side]);
                if(contact&&!locked[side]){locks[side]=proxy;locks[side].y=0;}
                else if(contact)locks[side]-=displacement;
                locked[side]=contact;
                if(!correct)continue;
                // Центральная опора закреплена; 25 мс по краям оставлены для мягкого входа/выхода.
                float envelope=contact?Mathf.SmoothStep(0,1,Mathf.Min(phase,.5f*(stance-phase))/.025f):0;
                var correction=contact?(locks[side]-proxy)*envelope:Vector3.zero;
                Apply(side,correction);
            }
            skin.BakeMesh(mesh);var vertices=mesh.vertices;
            for(int side=0;side<2;side++)
            {
                float low=soles[side].Min(i=>skin.transform.TransformPoint(vertices[i]).y);
                if(correct&&low<0)Apply(side,Vector3.up*(-low));
            }
            skin.BakeMesh(mesh);vertices=mesh.vertices;SoleHeights=soles.Select(ids=>ids.Min(i=>skin.transform.TransformPoint(vertices[i]).y)).ToArray();
        }
        private void Apply(int side,Vector3 correction)
        {
            requested[side]+=correction;float length=requested[side].magnitude;MaximumRequestedCorrection=Mathf.Max(MaximumRequestedCorrection,length);
            if(length>MaximumCorrection)CorrectionWithinBound=false;
            var limited=Vector3.ClampMagnitude(requested[side],MaximumCorrection);correction=limited-applied[side];applied[side]=limited;
            var foot=feet[side];Vector3 target=foot.position+correction;Quaternion rotation=foot.rotation;
            Solve(thighs[side],knees[side],foot,target);foot.rotation=rotation;
            MaximumReachError=Mathf.Max(MaximumReachError,Vector3.Distance(foot.position,target));
        }
        /// <summary>Аналитический IK сохраняет длины двух сегментов и исходную плоскость сгиба.</summary>
        public static void Solve(Transform hip,Transform knee,Transform ankle,Vector3 target)
        {
            Vector3 origin=hip.position,oldKnee=knee.position;float a=Vector3.Distance(origin,oldKnee),b=Vector3.Distance(oldKnee,ankle.position);
            Vector3 direction=target-origin;float raw=direction.magnitude;if(a<1e-6f||b<1e-6f||raw<1e-6f)return;direction/=raw;
            float distance=Mathf.Clamp(raw,Mathf.Abs(a-b)+1e-5f,a+b-1e-5f);
            Vector3 bend=Vector3.ProjectOnPlane(oldKnee-origin,direction).normalized;
            if(bend.sqrMagnitude<.5f)bend=Vector3.ProjectOnPlane(Vector3.forward,direction).normalized;
            float along=(a*a-b*b+distance*distance)/(2*distance);float height=Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            Vector3 desired=origin+direction*along+bend*height;
            hip.rotation=Quaternion.FromToRotation(knee.position-origin,desired-origin)*hip.rotation;
            knee.rotation=Quaternion.FromToRotation(ankle.position-knee.position,target-knee.position)*knee.rotation;
        }
        public void Dispose(){if(graph.IsValid())graph.Destroy();UnityEngine.Object.DestroyImmediate(mesh);}
    }
}
