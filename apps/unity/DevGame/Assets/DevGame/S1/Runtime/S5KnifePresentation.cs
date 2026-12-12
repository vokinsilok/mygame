using System;
using System.Linq;
using DevGame.S2.Content;
using DevGame.V01.Presentation;
using UnityEngine;

namespace DevGame.S1
{
    // The existing server knife attack owns hit/cost/replay. This component only poses its model.
    [DefaultExecutionOrder(800)]
    public sealed class S5KnifePresentation : MonoBehaviour
    {
        S1Player actor;
        GameObject arms, basis, model;
        Transform boundHand;
        S5MeleePoseDriver pose;
        Vector3 localGrip;
        bool failed, posed;
        public bool Visible => model != null && model.activeInHierarchy;
        public GameObject Model => model;
        public void Configure(S1Player value) { actor = value; }
        void LateUpdate()
        {
            if (actor == null || !actor.IsSpawned || !actor.IsClient || failed) { Hide(); return; }
            var game = actor.Game ?? actor.NetworkManager?.GetComponent<S1Game>();
            if (game?.Network == null || !game.Network.IsListening || actor.Life.Value != (int)S2LifeState.Conscious) { Hide(); return; }
            bool owner = actor.IsOwner;
            if (owner)
            {
                var held = actor.ItemViews.FirstOrDefault(i => i.Id.Equals(actor.Hands.Value));
                if (held.Template != (byte)S1ItemTemplate.Knife || held.Condition <= 0 || !actor.Avatar.Ready.Value ||
                    actor.ArrivalSelectionAllowed.Value || actor.S3ControlBlocked.Value || game.S3Blocking ||
                    actor.Sleeping.Value || actor.DetectorActive.Value) { Hide(); return; }
            }
            else
            {
                var visual = actor.GetComponent<RemoteCharacterPresentation>();
                if (!S5PublicEquipmentRules.HoldsKnife(actor.EquipmentFlags.Value) || visual == null ||
                    !visual.VisualCreated || visual.SuppressVisuals || visual.Mode == PresentationMode.Hidden) { Hide(); return; }
            }
            try
            {
                Transform aimSpace, rig;
                if (owner)
                {
                    var camera = actor.GetComponentInChildren<Camera>();
                    if (camera == null || game.m700Prefab == null) { Hide(); return; }
                    if (arms == null)
                    {
                        Clear();
                        arms = Instantiate(game.m700Prefab, camera.transform, false); arms.name = "Руки с ножом";
                        arms.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                        foreach (var t in arms.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                        foreach (var r in arms.GetComponentsInChildren<Renderer>(true))
                            r.enabled = r.name.StartsWith("FP_L_Sleeve_Glove", StringComparison.Ordinal) || r.name.StartsWith("FP_R_Sleeve_Glove", StringComparison.Ordinal);
                        foreach (var c in arms.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                        if (arms.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(s => s.enabled) != 2)
                            throw new InvalidOperationException("S5_KNIFE_FP_ARMS_REQUIRED");
                    }
                    arms.SetActive(true); aimSpace = camera.transform; rig = arms.transform;
                }
                else
                {
                    var hand = S2RenderClone.FindBone(actor.transform, "jnt_r_hand");
                    if (hand == null || !hand.gameObject.activeInHierarchy) { Hide(); return; }
                    if (boundHand != hand) { Clear(); boundHand = hand; }
                    if (basis == null) { basis = new GameObject("Knife visual eye basis"); basis.transform.SetParent(actor.transform, false); }
                    basis.transform.SetPositionAndRotation(actor.Avatar.ServerEyePosition, Quaternion.Euler(0, actor.Avatar.Yaw.Value, 0));
                    aimSpace = basis.transform; rig = hand.GetComponentInParent<Animator>()?.transform;
                    if (rig == null) throw new InvalidOperationException("S5_KNIFE_REMOTE_BODY_RIG_REQUIRED");
                }
                pose ??= new S5MeleePoseDriver(aimSpace, rig, owner);
                if (model == null)
                {
                    var source = Resources.Load<GameObject>("DevGameWeapons/Knife99/KnifeVisual");
                    if (source == null) throw new InvalidOperationException("S5_KNIFE_AUTHORED_MODEL_REQUIRED");
                    model = S5WeaponRenderClone.Create(source, owner ? arms.transform : actor.transform, owner ? 30 : actor.gameObject.layer);
                    model.name = "Нож"; model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var grip = S2RenderClone.FindBone(model.transform, "RightHandGrip");
                    if (grip == null) throw new InvalidOperationException("S5_KNIFE_AUTHORED_GRIP_REQUIRED");
                    localGrip = model.transform.InverseTransformPoint(grip.position);
                }
                var motion = actor.MeleeMotion.Value;
                double elapsed = game.Network.ServerTime.Time - motion.Started;
                bool active = motion.Style == 2 && motion.Sequence != 0 && double.IsFinite(elapsed) && elapsed >= -.15 && elapsed <= S5MeleePoseDriver.KnifeDuration;
                pose.SampleKnife(active ? (float)Math.Max(0, elapsed) : -1);
                model.SetActive(true); pose.PlaceKnife(model.transform, localGrip); posed = true;
            }
            catch (Exception error) { failed = true; Clear(); Debug.LogWarning("S5_KNIFE_VISUAL_FAILED " + error.GetType().Name); }
        }
        void Hide()
        {
            if (model != null) model.SetActive(false);
            if (arms != null) arms.SetActive(false);
            if (posed && actor != null && !actor.IsOwner && S5PublicEquipmentRules.HeldFirearmTemplate(actor.EquipmentFlags.Value) == default)
                pose?.RestoreCarryPose();
            posed = false;
        }
        void Clear()
        {
            Hide();
            foreach (var o in new[] { model, arms, basis }) if (o != null) Destroy(o);
            model = arms = basis = null; boundHand = null; pose = null;
        }
        void OnDisable() { Hide(); }
        void OnDestroy() { Clear(); }
    }
}
