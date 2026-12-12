using UnityEngine;

namespace DevGame.V01.Presentation
{
    [CreateAssetMenu(menuName="DevGame/Character presentation profile")]
    public sealed class CharacterPresentationProfile : ScriptableObject
    {
        public string catalogId;
        public ForwardPoseDefinition forwardPose;
        public GameObject modelPrefab;
        public Vector3 mountOffset;
        public RuntimeAnimatorController controller;
        public string modeParameter="Mode";
        public bool continuousForwardBlend;
        public string speedParameter="Speed",phaseParameter="Phase";
        public float jogCycleSeconds=.7f,runCycleSeconds=.6f,idleCycleSeconds=4;
        public ForwardBlendConfiguration BlendConfiguration=>new ForwardBlendConfiguration(referenceJogSpeed,referenceRunSpeed,jogCycleSeconds,runCycleSeconds,idleCycleSeconds);
        public float referenceJogSpeed=3.5f,minimumJogSpeed=3.15f,maximumJogSpeed=3.85f;
        public float referenceRunSpeed=6,minimumRunSpeed=5.4f,maximumRunSpeed=6.6f;
    }
    public enum PresentationMode {Hidden,Idle,ForwardJog,ForwardRun,Unsupported,ForwardBlend}
    public static class PresentationCoverage
    {
        public static bool CanRender(bool spawned,bool client,bool owner,bool batch,bool dedicated)=>spawned&&client&&!owner&&!batch&&!dedicated;
        public static PresentationMode Classify(float speed,float forwardDot,bool ready,float minimumJog=3.15f,float maximumJog=3.85f,float minimumRun=5.4f,float maximumRun=6.6f)
        {
            if(!ready)return PresentationMode.Hidden;
            if(float.IsNaN(speed)||float.IsInfinity(speed)||speed<0)return PresentationMode.Unsupported;
            if(speed<=.08f)return PresentationMode.Idle;
            if(forwardDot<.94f || float.IsNaN(forwardDot))return PresentationMode.Unsupported;
            if(speed>=minimumJog && speed<=maximumJog)return PresentationMode.ForwardJog;
            return speed>=minimumRun && speed<=maximumRun?PresentationMode.ForwardRun:PresentationMode.Unsupported;
        }
    }
}
