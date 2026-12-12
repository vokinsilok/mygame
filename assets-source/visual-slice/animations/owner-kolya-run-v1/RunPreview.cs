using UnityEngine;

namespace DevGame.VisualSlice.RunPreview
{
    // Управляет только отдельным визуальным sample, не игровым движением.
    public sealed class RunSamplePreview : MonoBehaviour
    {
        public Animator Actor;
        public Camera SourceCamera;
        public float VisualSpeed = 6f;
        public float IdleSeconds = 2.5f;
        public float RunSeconds = 3.6f;
        private Transform[] bones;
        private Vector3[] positions;
        private Quaternion[] rotations;
        private Vector3 origin;
        private Vector3 cameraOrigin;
        private float start;
        public float Elapsed => Time.time - start;
        public bool Running => Elapsed >= IdleSeconds && Elapsed < IdleSeconds + RunSeconds;
        private void Awake()
        {
            bones=Actor.GetComponentsInChildren<Transform>();positions=new Vector3[bones.Length];rotations=new Quaternion[bones.Length];
            for(int n=0;n<bones.Length;n++){positions[n]=bones[n].localPosition;rotations[n]=bones[n].localRotation;}
            origin=transform.position;cameraOrigin=SourceCamera.transform.position;start=Time.time;Actor.applyRootMotion=false;
        }
        public void RestartForCapture(float elapsed)
        {
            start=Time.time-elapsed;Actor.enabled=true;Actor.Play("Idle",0,0);Actor.Update(0);
        }
        private void Update()
        {
            Actor.SetBool("Run",Running);
            float t=Elapsed-IdleSeconds;
            float distance=(RampIntegral(t)-RampIntegral(t-RunSeconds))*VisualSpeed;
            transform.position=origin+Vector3.forward*distance;
            SourceCamera.transform.position=cameraOrigin+Vector3.forward*distance;
        }
        private static float RampIntegral(float time)
        {
            const float transition=.22f;
            if(time<=0)return 0;
            return time<transition?time*time/(2*transition):time-transition*.5f;
        }
        public void RestoreBindPose()
        {
            if(bones==null||Actor==null)return;
            Actor.enabled=false;
            for(int n=0;n<bones.Length;n++){bones[n].localPosition=positions[n];bones[n].localRotation=rotations[n];}
            transform.position=origin;if(SourceCamera!=null)SourceCamera.transform.position=cameraOrigin;
        }
        private void OnDisable(){if(bones!=null)RestoreBindPose();}
    }
}
