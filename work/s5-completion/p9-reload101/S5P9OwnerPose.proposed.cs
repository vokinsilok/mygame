using System;
using System.Linq;
using DevGame.S2.Content;
using UnityEngine;

namespace DevGame.S1
{
    [DefaultExecutionOrder(850)]
    public sealed class S5P9OwnerPose : MonoBehaviour
    {
        S1Game game;S1Player actor;S5MeleePoseDriver pose;Transform model,aimBasis,pivot,rightShoulder,leftShoulder;Camera view;
        Vector3 rightPalm,leftPalm,muzzle;
        Transform[] slides,magazines;Vector3[] slideRest,magazineRest;
        uint shots;double shotAt=double.NegativeInfinity;
        public bool Ready=>pose!=null&&model!=null;
        public void Configure(S1Game value,S1Player player)
        {
            game=value;actor=player;var camera=actor.GetComponentInChildren<Camera>();
            model=GetComponentsInChildren<Transform>(true).SingleOrDefault(t=>t.name=="P9 model");
            if(camera==null||model==null)throw new InvalidOperationException("S5_P9_VIEW_MODEL_REQUIRED");
            Vector3 Anchor(string name)
            {var t=S2RenderClone.FindBone(model,name);if(t==null)throw new InvalidOperationException("S5_P9_ANCHOR_REQUIRED");return model.InverseTransformPoint(t.position);}
            rightPalm=Anchor("RightHandGrip");leftPalm=Anchor("LeftHandGrip");muzzle=Anchor("Muzzle");
            view=camera;pivot=transform.parent!=null&&transform.parent.GetComponent<S5LongWeaponPresentation>()!=null?transform.parent:null;
            aimBasis=new GameObject("P9 visual aiming basis").transform;aimBasis.SetParent(transform,false);
            rightShoulder=GetComponentsInChildren<Transform>(true).Single(t=>t.name=="jnt_r_arm");
            leftShoulder=GetComponentsInChildren<Transform>(true).Single(t=>t.name=="jnt_l_arm");
            UpdateBasis();
            pose=new S5MeleePoseDriver(aimBasis,transform,true);shots=actor.Shots.Value;
            slides=model.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("P9_Slide_LOD",StringComparison.Ordinal)).ToArray();
            magazines=model.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("P9_Magazine_LOD",StringComparison.Ordinal)).ToArray();
            slideRest=slides.Select(t=>t.localPosition).ToArray();magazineRest=magazines.Select(t=>t.localPosition).ToArray();
        }
        void UpdateBasis()
        {
            // Match the server's upright aim frame even when the camera rolls while leaning.
            var canonical=Quaternion.LookRotation(view.transform.forward,Vector3.up);
            aimBasis.SetPositionAndRotation(pivot!=null?pivot.position:view.transform.position,
                pivot!=null?pivot.rotation*Quaternion.Inverse(view.transform.rotation)*canonical:canonical);
            // Calibrate only these cloned first-person arms; the shared M700 rig and body are untouched.
            rightShoulder.position=aimBasis.TransformPoint(new Vector3(.19f,-.23f,-.10f));
            leftShoulder.position=aimBasis.TransformPoint(new Vector3(-.19f,-.23f,-.10f));
        }
        void LateUpdate()
        {
            if(!Ready||actor==null||!actor.IsOwner||!actor.IsSpawned||game?.Network==null)return;
            if(actor.Shots.Value!=shots){if(actor.Shots.Value>shots)shotAt=Time.unscaledTimeAsDouble;shots=actor.Shots.Value;}
            UpdateBasis();
            var profile=S3WeaponCatalog.P9;bool ads=actor.WeaponAiming.Value;
            var offset=new Vector3(ads?profile.AdsX:profile.HipX,ads?profile.AdsY:profile.HipY,ads?profile.AdsZ:profile.HipZ);
            double remaining=actor.ActionEnds.Value-game.Network.ServerTime.Time;
            bool reload=actor.WeaponAction.Value==(int)ExpeditionAction.ReloadMagazine&&remaining>0&&actor.ActionDuration.Value>0;
            float phase=reload?Mathf.Clamp01(1-(float)remaining/actor.ActionDuration.Value):0;
            float drop=reload?Mathf.Sin(Mathf.PI*phase):0;
            pose.SamplePistol(model,rightPalm,leftPalm+Vector3.down*(.13f*drop),muzzle,offset);
            float t=(float)(Time.unscaledTimeAsDouble-shotAt);
            float back=t>=0&&t<.14f?(t<.035f?t/.035f:1-(t-.035f)/.105f):0;
            if(actor.WeaponBolt.Value==(byte)S3BoltState.Open)back=1;
            for(int i=0;i<slides.Length;i++)slides[i].localPosition=slideRest[i]+Vector3.back*(.027f*back);
            for(int i=0;i<magazines.Length;i++)magazines[i].localPosition=magazineRest[i]+Vector3.down*(.13f*drop);
        }
    }
}
