using System;
using DevGame.S2.Content;
using DevGame.V01.Presentation;
using UnityEngine;

namespace DevGame.S1
{
    [DefaultExecutionOrder(850)]
    public sealed class S5P9RemotePose : MonoBehaviour
    {
        S1Player actor;GameObject model,basis;Transform hand;S5MeleePoseDriver pose;
        Vector3 rightPalm,leftPalm,muzzle;bool failed,posed;
        public bool Visible=>model!=null&&model.activeInHierarchy;
        public GameObject Model=>model;
        public void Configure(S1Player value){actor=value;}
        void LateUpdate()
        {
            var visual=actor!=null?actor.GetComponent<RemoteCharacterPresentation>():null;
            if(actor==null||!actor.IsSpawned||!actor.IsClient||actor.IsOwner||actor.Life.Value!=(int)S2LifeState.Conscious||
                S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value)!=S1ItemTemplate.P9||visual==null||!visual.VisualCreated||visual.SuppressVisuals||visual.Mode==PresentationMode.Hidden||failed){Hide();return;}
            try
            {
                // Hidden owner rigs may remain attached after an ownership change. Bind the live body.
                var current=hand!=null&&hand.gameObject.activeInHierarchy?hand:FindActiveHand(actor.transform);
                if(current==null||!current.gameObject.activeInHierarchy){Hide();return;}
                if(hand!=current||model==null)
                {
                    Clear();hand=current;var rig=hand.GetComponentInParent<Animator>();if(rig==null)throw new InvalidOperationException("S5_P9_BODY_RIG_REQUIRED");
                    basis=new GameObject("P9 public carry basis");basis.transform.SetParent(actor.transform,false);
                    pose=new S5MeleePoseDriver(basis.transform,rig.transform,false);
                    var source=Resources.Load<GameObject>("DevGameWeapons/P9/P9Visual");if(source==null)throw new InvalidOperationException("S5_P9_PUBLIC_MODEL_REQUIRED");
                    model=S5WeaponRenderClone.Create(source,actor.transform,actor.gameObject.layer);model.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                    Vector3 Anchor(string name){var t=S2RenderClone.FindBone(model.transform,name);if(t==null)throw new InvalidOperationException("S5_P9_PUBLIC_ANCHOR_REQUIRED");return model.transform.InverseTransformPoint(t.position);}
                    rightPalm=Anchor("RightHandGrip");leftPalm=Anchor("LeftHandGrip");muzzle=Anchor("Muzzle");
                }
                model.SetActive(true);basis.transform.SetPositionAndRotation(actor.Avatar.ServerEyePosition,Quaternion.Euler(0,actor.Avatar.Yaw.Value,0));
                var profile=S3WeaponCatalog.P9;pose.SamplePistol(model.transform,rightPalm,leftPalm,muzzle,new Vector3(profile.HipX,profile.HipY,profile.HipZ));posed=true;
            }
            catch(Exception e){failed=true;Clear();Debug.LogWarning("S5_P9_PUBLIC_POSE_FAILED "+e.GetType().Name);}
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
            if(posed&&actor!=null&&!actor.IsOwner&&S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value)==default&&!S5PublicEquipmentRules.HoldsKnife(actor.EquipmentFlags.Value))pose?.RestoreCarryPose();
            posed=false;
        }
        void Clear(){Hide();if(model!=null)Destroy(model);if(basis!=null)Destroy(basis);model=basis=null;hand=null;pose=null;}
        void OnDisable(){Hide();}
        void OnDestroy(){Clear();}
    }
}
