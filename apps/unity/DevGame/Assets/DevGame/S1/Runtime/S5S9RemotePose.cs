using System;
using System.Linq;
using DevGame.S2.Content;
using DevGame.S1.Content;
using DevGame.V01.Presentation;
using UnityEngine;

namespace DevGame.S1
{
    [DefaultExecutionOrder(850)]
    public sealed class S5S9RemotePose : MonoBehaviour
    {
        S1Player actor;GameObject model,basis;Transform hand;S5MeleePoseDriver pose;
        Vector3 rightPalm,leftPalm,magazinePalm,muzzle;bool failed,posed;
        Transform[] bolts,magazines;Vector3[] boltRest,magazineRest;
        GameObject effectNode;Transform effectMuzzle;GunFeedback feedback;uint shotSequence;
        public bool Visible=>model!=null&&model.activeInHierarchy;
        public GameObject Model=>model;
        public void Configure(S1Player value){actor=value;}
        void LateUpdate()
        {
            var visual=actor!=null?actor.GetComponent<RemoteCharacterPresentation>():null;
            if(actor==null||!actor.IsSpawned||!actor.IsClient||actor.IsOwner||actor.Life.Value!=(int)S2LifeState.Conscious||
                S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value)!=S1ItemTemplate.S9||visual==null||!visual.VisualCreated||visual.SuppressVisuals||visual.Mode==PresentationMode.Hidden||failed){Hide();return;}
            try
            {
                // Hidden owner rigs may remain attached after an ownership change. Bind the live body.
                var current=hand!=null&&hand.gameObject.activeInHierarchy?hand:FindActiveHand(actor.transform);
                if(current==null||!current.gameObject.activeInHierarchy){Hide();return;}
                if(hand!=current||model==null)
                {
                    Clear();hand=current;var rig=hand.GetComponentInParent<Animator>();if(rig==null)throw new InvalidOperationException("S5_S9_BODY_RIG_REQUIRED");
                    basis=new GameObject("S9 public carry basis");basis.transform.SetParent(actor.transform,false);
                    pose=new S5MeleePoseDriver(basis.transform,rig.transform,false);
                    var source=Resources.Load<GameObject>("DevGameWeapons/S9/S9Visual");if(source==null)throw new InvalidOperationException("S5_S9_PUBLIC_MODEL_REQUIRED");
                    model=S5WeaponRenderClone.Create(source,actor.transform,actor.gameObject.layer);model.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                    Vector3 Anchor(string name){var t=S2RenderClone.FindBone(model.transform,name);if(t==null)throw new InvalidOperationException("S5_S9_PUBLIC_ANCHOR_REQUIRED");return model.transform.InverseTransformPoint(t.position);}
                    rightPalm=Anchor("RightHandGrip");leftPalm=Anchor("LeftHandGrip");muzzle=Anchor("Muzzle");magazinePalm=Anchor("MagazineSocket")+Vector3.down*.07f;
                    bolts=model.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("S9_Bolt_LOD",StringComparison.Ordinal)).ToArray();
                    magazines=model.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("S9_Magazine_LOD",StringComparison.Ordinal)).ToArray();
                    boltRest=bolts.Select(t=>t.localPosition).ToArray();magazineRest=magazines.Select(t=>t.localPosition).ToArray();
                    // Effects are separate from the render-only clone and never create projectiles.
                    effectNode=new GameObject("S9 confirmed public effects");effectNode.SetActive(false);effectNode.transform.SetParent(actor.transform,false);
                    effectMuzzle=new GameObject("Public muzzle effects anchor").transform;effectMuzzle.SetParent(effectNode.transform,false);
                    feedback=effectNode.AddComponent<GunFeedback>();feedback.Muzzle=effectMuzzle;
                    feedback.ShotClip=Resources.Load<GameObject>("DevGameWeapons/S9/S9View")?.GetComponentInChildren<GunFeedback>(true)?.ShotClip;
                    shotSequence=actor.FirearmMotion.Value.ShotSequence;
                }
                var motion=actor.FirearmMotion.Value;bool bound=motion.Template==(byte)S1ItemTemplate.S9;
                double now=actor.NetworkManager.ServerTime.Time;
                model.SetActive(true);effectNode.SetActive(true);
                basis.transform.SetPositionAndRotation(actor.Avatar.ServerEyePosition,Quaternion.Euler(bound?motion.Pitch*.01f:0,actor.Avatar.Yaw.Value,0));
                var profile=S3WeaponCatalog.S9;bool ads=bound&&motion.Aiming;
                var offset=new Vector3(ads?profile.AdsX:profile.HipX,ads?profile.AdsY:profile.HipY,ads?profile.AdsZ:profile.HipZ);
                float phase=bound?motion.ReloadPhase(now):-1;
                float reach=phase<0?0:phase<.15f?Mathf.SmoothStep(0,1,phase/.15f):phase>.85f?1-Mathf.SmoothStep(0,1,(phase-.85f)/.15f):1;
                float drop=phase<0?0:Mathf.Sin(Mathf.PI*Mathf.Clamp01((phase-.15f)/.70f));
                // Bring the magazine inside the body's authored arm reach while changing it.
                // Firing cancels this timeline and restores the canonical firing muzzle.
                offset+=new Vector3(-.18f,.04f,-.12f)*reach;
                pose.SamplePistol(model.transform,rightPalm,Vector3.Lerp(leftPalm,magazinePalm,reach)+Vector3.down*(.18f*drop),muzzle,offset);posed=true;
                float age=(float)(now-motion.ShotStarted);
                float back=bound&&motion.ShotStarted>0&&age>=0&&age<.14f?(age<.035f?age/.035f:1-(age-.035f)/.105f):0;
                if(bound&&motion.BoltOpen)back=1;
                for(int i=0;i<bolts.Length;i++)bolts[i].localPosition=boltRest[i]+Vector3.back*(.035f*back);
                for(int i=0;i<magazines.Length;i++)magazines[i].localPosition=magazineRest[i]+Vector3.down*(.18f*drop);
                effectMuzzle.SetPositionAndRotation(model.transform.TransformPoint(muzzle),basis.transform.rotation);
                if(bound&&motion.ShotSequence!=shotSequence)
                {
                    shotSequence=motion.ShotSequence;
                    if(motion.ShotStarted>0&&age>=0&&age<.35f)feedback.PlayShot();
                }
            }
            catch(Exception e){failed=true;Clear();Debug.LogWarning("S5_S9_PUBLIC_POSE_FAILED "+e.GetType().Name);}
        }
        static Transform FindActiveHand(Transform root)
        {
            if(!root.gameObject.activeInHierarchy)return null;
            if(root.name=="jnt_r_hand")return root;
            for(int i=0;i<root.childCount;i++){var found=FindActiveHand(root.GetChild(i));if(found!=null)return found;}
            return null;
        }
        void Hide()
        {
            if(model!=null)model.SetActive(false);
            if(effectNode!=null)effectNode.SetActive(false);
            if(posed&&actor!=null&&!actor.IsOwner&&S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value)==default&&!S5PublicEquipmentRules.HoldsKnife(actor.EquipmentFlags.Value))pose?.RestoreCarryPose();
            posed=false;
        }
        void Clear(){Hide();if(model!=null)Destroy(model);if(basis!=null)Destroy(basis);if(effectNode!=null)Destroy(effectNode);model=basis=effectNode=null;feedback=null;hand=null;pose=null;}
        void OnDisable(){Hide();}
        void OnDestroy(){Clear();}
    }
}
