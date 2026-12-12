using DevGame.Prototype.Core;
using UnityEngine;

namespace DevGame.V01.Presentation
{
    /// <summary>Только локальная проекция разрешённых Position/Yaw/Ready, без записи в серверный root.</summary>
    [RequireComponent(typeof(PrototypeAvatar))]
    public sealed class RemoteCharacterPresentation : MonoBehaviour
    {
        public CharacterPresentationProfile profile;
        public Renderer[] fallbackRenderers=System.Array.Empty<Renderer>();
        public PresentationMode Mode {get;private set;}
        public float EstimatedSpeed {get;private set;}
        public bool VisualCreated=>mount!=null;
        public int VisibleClothingFlags {get;set;}
        public bool SuppressVisuals {get;set;}
        // S1 saved bodies remain physical and vulnerable while their owner has no input lease.
        public bool KeepPhysicalBodyVisible {get;set;}
        bool ProjectionReady=>avatar.Ready.Value||KeepPhysicalBodyVisible;
        public bool HoldingUnsupportedPose=>Mode==PresentationMode.Unsupported&&mount!=null&&actor!=null&&!actor.enabled;
        public float AnimatorRate=>actor==null?0:profile.continuousForwardBlend?BlendFrame.Rate:actor.speed;
        public ForwardBlendFrame BlendFrame {get;private set;}
        private readonly ForwardBlendPolicy blendPolicy=new ForwardBlendPolicy();
        public ForwardPoseDriver PoseDriver {get;private set;}
        private readonly ForwardPoseInput poseInput = new ForwardPoseInput();
        private PrototypeAvatar avatar;
        private GameObject mount;
        private Animator actor;
        private Renderer[] renderers;
        private Vector3 previous,velocity;
        private bool sampled, poseSuspended;
        private void Awake(){avatar=GetComponent<PrototypeAvatar>();}
        private void LateUpdate()
        {
            bool dedicated=false;
#if UNITY_SERVER
            dedicated=true;
#endif
            bool render=!SuppressVisuals && PresentationCoverage.CanRender(avatar.IsSpawned,avatar.IsClient,avatar.IsOwner,Application.isBatchMode,dedicated);
            if(profile!=null && profile.forwardPose!=null){UpdateForwardPose(render,Time.deltaTime);return;}
            if(!render){Mode=PresentationMode.Hidden;Hide(true);sampled=false;blendPolicy.Reset();return;}
            Vector3 position=avatar.transform.position;
            if(!sampled){previous=position;velocity=Vector3.zero;sampled=true;}
            float dt=Time.deltaTime;
            Vector3 delta=position-previous;delta.y=0;previous=position;
            if(dt>0)velocity=Vector3.Lerp(velocity,delta/dt,1-Mathf.Exp(-dt/.10f));
            EstimatedSpeed=velocity.magnitude;
            float rawSpeed=dt>0?delta.magnitude/dt:0;
            float dot=EstimatedSpeed>.001f?Vector3.Dot(velocity.normalized,avatar.transform.forward):1;
            Mode=profile==null?PresentationMode.Unsupported:PresentationCoverage.Classify(EstimatedSpeed,dot,ProjectionReady,profile.minimumJogSpeed,profile.maximumJogSpeed,profile.minimumRunSpeed,profile.maximumRunSpeed);
            if(profile!=null && profile.continuousForwardBlend)
            {
                BlendFrame=blendPolicy.Step(rawSpeed,EstimatedSpeed,dot,dt,ProjectionReady,delta.sqrMagnitude>4,profile.BlendConfiguration);
                Mode=BlendFrame.Mode;
            }
            bool usableProfile=profile!=null && profile.modelPrefab!=null && profile.controller!=null && !string.IsNullOrWhiteSpace(profile.catalogId) && profile.referenceRunSpeed>0 && profile.referenceJogSpeed>0;
            if(avatar.Health.Value<=0){Mode=PresentationMode.Hidden;Hide(true);return;}
            if(!usableProfile){Mode=ProjectionReady?PresentationMode.Unsupported:PresentationMode.Hidden;Hide(false);return;}
            if(Mode==PresentationMode.Hidden){HidePendingReady();return;}
            if(mount==null)
            {
                mount=new GameObject("Injected character visual");mount.transform.SetParent(avatar.transform,false);mount.transform.localPosition=profile.mountOffset;
                // Локальные calibration S/R/T принятого prefab сохраняются, bind/weights/materials не меняются.
                var model=Instantiate(profile.modelPrefab,mount.transform,false);actor=model.GetComponentInChildren<Animator>();renderers=model.GetComponentsInChildren<Renderer>();
                if(actor==null){Destroy(mount);mount=null;Mode=PresentationMode.Unsupported;Hide(false);return;}
                actor.runtimeAnimatorController=profile.controller;actor.applyRootMotion=false;
                // A first unsupported sample still gets the authored idle pose, not an absent body.
                if(Mode==PresentationMode.Unsupported)actor.Update(0);
            }
            if(!mount.activeSelf)mount.SetActive(true);
            foreach(var fallback in fallbackRenderers)if(fallback!=null)fallback.enabled=false;
            foreach(var renderer in renderers)renderer.enabled=true;
            EquippedClothingVisibility.Apply(renderers,VisibleClothingFlags);
            // Unsupported describes animation coverage. Keep the last valid pose visible while
            // awaiting a usable movement sample; role, Ready, health and suppression gates above remain.
            if(Mode==PresentationMode.Unsupported){actor.enabled=false;actor.applyRootMotion=false;return;}
            actor.enabled=true;actor.applyRootMotion=false;
            if(profile.continuousForwardBlend)
            {
                actor.speed=1;actor.SetFloat(profile.speedParameter,BlendFrame.Speed);actor.SetFloat(profile.phaseParameter,BlendFrame.Phase);
                return;
            }
            bool run=Mode==PresentationMode.ForwardRun,jog=Mode==PresentationMode.ForwardJog;
            actor.SetInteger(profile.modeParameter,run?2:jog?1:0);
            actor.speed=run||jog?Mathf.Clamp(EstimatedSpeed/(run?profile.referenceRunSpeed:profile.referenceJogSpeed),.9f,1.1f):1;
        }
        private void UpdateForwardPose(bool render, float dt)
        {
            bool ready=render && ProjectionReady && avatar.Health.Value>0;
            if(!ready){Mode=PresentationMode.Hidden;Hide(true);poseInput.Reset();EstimatedSpeed=0;return;}
            bool supported=poseInput.Step(avatar.transform.position,avatar.transform.forward,dt,true);
            EstimatedSpeed=poseInput.Speed;
            if(!supported || profile.modelPrefab==null || !profile.forwardPose.Valid)
            {Mode=PresentationMode.Unsupported;if(!poseSuspended)PoseDriver?.Reset();poseSuspended=true;Hide(false);return;}
            if(mount==null)
            {
                mount=new GameObject("Injected forward r6 visual");mount.transform.SetParent(avatar.transform,false);mount.transform.localPosition=profile.mountOffset;
                var model=Instantiate(profile.modelPrefab,mount.transform,false);actor=model.GetComponentInChildren<Animator>();renderers=model.GetComponentsInChildren<Renderer>();
                if(actor==null){Mode=PresentationMode.Unsupported;Hide(true);return;}
                PoseDriver=new ForwardPoseDriver(actor,profile.forwardPose);
            }
            if(poseInput.ResetThisFrame || poseSuspended)PoseDriver.Reset();
            poseSuspended=false;
            actor.enabled=true;actor.applyRootMotion=false;
            PoseDriver.Evaluate(poseInput.RawSpeed,EstimatedSpeed,poseInput.Displacement,dt>0 && dt<=.25f?dt:0);
            BlendFrame=PoseDriver.Frame;Mode=BlendFrame.Mode;
            foreach(var fallback in fallbackRenderers)if(fallback!=null)fallback.enabled=false;
            foreach(var renderer in renderers)if(renderer!=null)renderer.enabled=true;
            EquippedClothingVisibility.Apply(renderers,VisibleClothingFlags);
        }
        private void HidePendingReady()
        {
            // A temporary streaming/restore gate hides the whole hierarchy, including late cosmetics.
            // Retaining the model preserves S1Player's already-applied appearance binding on resume.
            if(actor!=null)actor.enabled=false;
            if(mount!=null)mount.SetActive(false);
            if(fallbackRenderers!=null)foreach(var renderer in fallbackRenderers)if(renderer!=null)renderer.enabled=false;
            sampled=false;velocity=Vector3.zero;blendPolicy.Reset();
        }
        private void Hide(bool roleHidden)
        {
            if(actor!=null)actor.enabled=false;
            if(renderers!=null)foreach(var renderer in renderers)if(renderer!=null)renderer.enabled=false;
            if(fallbackRenderers!=null)foreach(var renderer in fallbackRenderers)if(renderer!=null)renderer.enabled=!roleHidden && Mode==PresentationMode.Unsupported;
            // Ownership может измениться после spawn: дорогая модель владельцу/серверу не остаётся.
            if(roleHidden && mount!=null){PoseDriver?.Dispose();PoseDriver=null;Destroy(mount);mount=null;actor=null;renderers=null;}
        }
        private void OnDisable(){Hide(true);sampled=false;blendPolicy.Reset();poseInput.Reset();}
        private void OnDestroy(){PoseDriver?.Dispose();PoseDriver=null;if(mount!=null)Destroy(mount);}
    }
}
