using UnityEngine;
namespace DevGame.VisualSlice.JogPreviewV2
{
    // Визуальный стенд; перемещение не участвует в gameplay/authority.
    public sealed class JogSamplePreviewV2:MonoBehaviour
    {
        public Animator Actor;public Camera SourceCamera;
        private Transform[] bones;private Vector3[] positions;private Quaternion[] rotations;
        private Vector3 origin,cameraOrigin;private float start;
        public float Elapsed=>Time.time-start;
        public int Mode=>Elapsed<.8f||Elapsed>=8.2f?0:Elapsed<3.6f||Elapsed>=5.4f?1:2;
        private void Awake(){bones=Actor.GetComponentsInChildren<Transform>();positions=new Vector3[bones.Length];rotations=new Quaternion[bones.Length];for(int i=0;i<bones.Length;i++){positions[i]=bones[i].localPosition;rotations[i]=bones[i].localRotation;}origin=transform.position;cameraOrigin=SourceCamera.transform.position;start=Time.time;Actor.applyRootMotion=false;}
        public void RestartForCapture(float elapsed){start=Time.time-elapsed;Actor.enabled=true;Actor.Play("Idle",0,0);Actor.Update(0);}
        private static float Ramp(float t){return t<=0?0:t<.22f?t*t/.44f:t-.11f;}
        private void Update(){Actor.SetInteger("Mode",Mode);float t=Elapsed;float distance=3.5f*Ramp(t-.8f)+2.5f*Ramp(t-3.6f)-2.5f*Ramp(t-5.4f)-3.5f*Ramp(t-8.2f);transform.position=origin+Vector3.forward*distance;SourceCamera.transform.position=cameraOrigin+Vector3.forward*distance;}
        public void RestoreBindPose(){if(bones==null||Actor==null)return;Actor.enabled=false;for(int i=0;i<bones.Length;i++){bones[i].localPosition=positions[i];bones[i].localRotation=rotations[i];}transform.position=origin;if(SourceCamera!=null)SourceCamera.transform.position=cameraOrigin;}
        private void OnDisable(){RestoreBindPose();}
    }
}
