using UnityEngine;

namespace DevGame.VisualSlice.GenericPreview
{
    // Управляет только отдельным визуальным sample, не игровым движением.
    public sealed class GenericSamplePreview : MonoBehaviour
    {
        public Animator Actor;
        public Camera SourceCamera;
        public float VisualSpeed = .6451613f;
        public float IdleSeconds = 3;
        public float WalkSeconds = 6;
        private Transform[] bones;
        private Vector3[] positions;
        private Quaternion[] rotations;
        private Vector3 origin;
        private Vector3 cameraOrigin;
        private float start;
        public float Elapsed => Time.time - start;
        public bool Walking => Elapsed >= IdleSeconds && Elapsed < IdleSeconds + WalkSeconds;
        private void Awake()
        {
            bones=Actor.GetComponentsInChildren<Transform>();positions=new Vector3[bones.Length];rotations=new Quaternion[bones.Length];
            for(int n=0;n<bones.Length;n++){positions[n]=bones[n].localPosition;rotations[n]=bones[n].localRotation;}
            origin=transform.position;cameraOrigin=SourceCamera.transform.position;start=Time.time;Actor.applyRootMotion=false;
        }
        private void Update()
        {
            Actor.SetBool("Walk",Walking);
            float t=Elapsed-IdleSeconds;
            float distance=(RampIntegral(t)-RampIntegral(t-WalkSeconds))*VisualSpeed;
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
