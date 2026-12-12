using System;
using System.Linq;
using DevGame.S2.Content;
using DevGame.V01.Presentation;
using UnityEngine;

namespace DevGame.S1
{
    [DefaultExecutionOrder(750)]
    public sealed class S5RemoteHeldWeapon : MonoBehaviour
    {
        S1Player actor;
        GameObject model, poseBasis;
        Transform visualHand;
        S1ItemTemplate template;
        S5MeleePoseDriver pose;
        Vector3 rightGrip, leftGrip;
        bool posed, failed;
        public S1ItemTemplate ShownTemplate => model != null && model.activeInHierarchy ? template : default;
        public bool Visible => model != null && model.activeInHierarchy;
        public GameObject Model => model;
        public void Configure(S1Player value) { actor = value; }

        void LateUpdate()
        {
            var visual = actor != null ? actor.GetComponent<RemoteCharacterPresentation>() : null;
            var desired = actor != null ? S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value) : default;
            bool show = actor != null && actor.IsSpawned && actor.IsClient && !actor.IsOwner &&
                actor.Life.Value == (int)S2LifeState.Conscious && visual != null && visual.VisualCreated &&
                !visual.SuppressVisuals && visual.Mode != PresentationMode.Hidden && desired != default && desired != S1ItemTemplate.P9 && desired != S1ItemTemplate.S9;
            if (!show || failed) { Hide(); return; }
            var game = actor.Game ?? actor.NetworkManager?.GetComponent<S1Game>();
            var source = desired == S1ItemTemplate.M700 ? game?.m700Prefab : game?.gunPrefab;
            if (source == null) { Hide(); return; }
            try
            {
                var hand = S2RenderClone.FindBone(actor.transform, "jnt_r_hand");
                if (hand == null || !hand.gameObject.activeInHierarchy) { Hide(); return; }
                if (model == null || template != desired || visualHand != hand)
                {
                    Clear(); template = desired; visualHand = hand;
                    poseBasis = new GameObject("Remote weapon pose basis"); poseBasis.transform.SetParent(actor.transform, false);
                    var animator = hand.GetComponentInParent<Animator>();
                    if (animator == null) throw new InvalidOperationException("S5_REMOTE_WEAPON_BODY_RIG_REQUIRED");
                    pose = new S5MeleePoseDriver(poseBasis.transform, animator.transform, false);
                    model = S5WeaponRenderClone.Create(source, actor.transform, actor.gameObject.layer);
                    model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var r = S2RenderClone.FindBone(model.transform, "RightHandGrip");
                    var l = S2RenderClone.FindBone(model.transform, "LeftHandGrip");
                    if (r != null && l != null)
                    { rightGrip = model.transform.InverseTransformPoint(r.position); leftGrip = model.transform.InverseTransformPoint(l.position); }
                    else
                    {
                        // The K1 first-person rig already contains the fitted wrist locations.
                        // Renderer.bounds can still be stale on a newly created render clone.
                        var sourceRight = S2RenderClone.FindBone(source.transform, "jnt_r_hand");
                        var sourceLeft = S2RenderClone.FindBone(source.transform, "jnt_l_hand");
                        if (sourceRight == null || sourceLeft == null) throw new InvalidOperationException("S5_REMOTE_WEAPON_AUTHORED_GRIPS_REQUIRED");
                        rightGrip = source.transform.InverseTransformPoint(sourceRight.position);
                        leftGrip = source.transform.InverseTransformPoint(sourceLeft.position);
                    }
                    if (!Finite(rightGrip) || !Finite(leftGrip) || Vector3.Distance(rightGrip, leftGrip) is < .1f or > .7f)
                        throw new InvalidOperationException("S5_REMOTE_WEAPON_GRIPS_INVALID");
                }
                model.SetActive(true);
                var basis = poseBasis.transform;
                basis.SetPositionAndRotation(actor.Avatar.ServerEyePosition, Quaternion.Euler(0, actor.Avatar.Yaw.Value, 0));
                Quaternion rotation = basis.rotation * Quaternion.Euler(18, -25, 0);
                Vector3 rightTarget = basis.TransformPoint(new Vector3(.16f, -.28f, .10f));
                model.transform.SetPositionAndRotation(rightTarget - rotation * Vector3.Scale(rightGrip, model.transform.lossyScale), rotation);
                pose.SampleLongWeapon(model.transform.TransformPoint(rightGrip), model.transform.TransformPoint(leftGrip), model.transform.forward, model.transform.up);
                posed = true;
            }
            catch (Exception error) { failed = true; Clear(); Debug.LogWarning("S5_REMOTE_WEAPON_VISUAL_FAILED " + error.GetType().Name); }
        }
        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        void Hide() { if (model != null) model.SetActive(false); if (posed) pose?.RestoreCarryPose(); posed = false; }
        void Clear()
        {
            Hide(); if (model != null) Destroy(model); if (poseBasis != null) Destroy(poseBasis);
            model = null; poseBasis = null; pose = null; visualHand = null; template = default;
        }
        void OnDisable() { Hide(); }
        void OnDestroy() { Clear(); }
    }
}
