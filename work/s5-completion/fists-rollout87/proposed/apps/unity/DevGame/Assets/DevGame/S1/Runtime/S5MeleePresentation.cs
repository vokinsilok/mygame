using System;
using System.Linq;
using DevGame.V01.Presentation;
using UnityEngine;

namespace DevGame.S1
{
    [DefaultExecutionOrder(700)]
    public sealed class S5MeleePresentation : MonoBehaviour
    {
        S1Player actor;
        GameObject ownerView, remoteAim;
        Transform remoteHand;
        S5MeleePoseDriver ownerPose, remotePose;
        bool failed, remoteWasActive;
        public bool OwnerRigReady => ownerView != null && ownerPose != null;
        public bool OwnerVisible => ownerView != null && ownerView.activeInHierarchy;
        public bool RemoteRigReady => remotePose != null && remoteHand != null;
        public void Configure(S1Player value) { actor = value; }
        void LateUpdate()
        {
            if (actor == null || !actor.IsSpawned || !actor.IsClient) { HideOwner(); StopRemote(); return; }
            var game = actor.Game ?? actor.NetworkManager?.GetComponent<S1Game>();
            if (game?.Network == null || !game.Network.IsListening) { HideOwner(); StopRemote(); return; }
            var motion = actor.MeleeMotion.Value;
            double elapsed = game.Network.ServerTime.Time - motion.Started;
            bool alive = actor.Life.Value == (int)S2LifeState.Conscious;
            bool active = alive && motion.Style == 1 && motion.Sequence != 0 && !double.IsNaN(elapsed) && !double.IsInfinity(elapsed) && elapsed >= -.15 && elapsed <= S5MeleePoseDriver.Duration;
            bool left = (motion.Sequence & 1) == 0;
            if (actor.IsOwner)
            {
                string held = actor.Hands.Value.ToString();
                bool free = held.Length == 0 || Guid.TryParse(held, out var item) && item == Guid.Empty;
                bool show = alive && actor.Avatar.Ready.Value && !actor.ArrivalSelectionAllowed.Value && !actor.S3ControlBlocked.Value && !game.S3Blocking && !actor.Sleeping.Value && !actor.DetectorActive.Value && free;
                if (!show || failed) { HideOwner(); return; }
                if (ownerView == null)
                {
                    var camera = actor.GetComponentInChildren<Camera>();
                    if (camera == null || game.m700Prefab == null) return;
                    try
                    {
                        ownerView = Instantiate(game.m700Prefab, camera.transform, false);
                        ownerView.name = "Руки без оружия";
                        ownerView.transform.localPosition = Vector3.zero; ownerView.transform.localRotation = Quaternion.identity;
                        foreach (var node in ownerView.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                        foreach (var renderer in ownerView.GetComponentsInChildren<Renderer>(true))
                            renderer.enabled = renderer.name.StartsWith("FP_L_Sleeve_Glove", StringComparison.Ordinal) || renderer.name.StartsWith("FP_R_Sleeve_Glove", StringComparison.Ordinal);
                        foreach (var collider in ownerView.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                        if (ownerView.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(s => s.enabled) != 2) throw new InvalidOperationException("S5_MELEE_FP_ARM_RENDERERS_REQUIRED");
                        ownerPose = new S5MeleePoseDriver(camera.transform, ownerView.transform, true);
                    }
                    catch (Exception error) { Fail(error); return; }
                }
                ownerView.SetActive(true); ownerPose.Sample(active ? (float)Math.Max(0, elapsed) : -1, left);
                return;
            }
            if (!active || failed) { StopRemote(); return; }
            var visual = actor.GetComponent<RemoteCharacterPresentation>();
            if (visual == null || !visual.VisualCreated) { StopRemote(); return; }
            try
            {
                if (remoteAim == null) { remoteAim = new GameObject("Melee visual eye basis"); remoteAim.transform.SetParent(actor.transform, false); }
                remoteAim.transform.SetPositionAndRotation(actor.Avatar.ServerEyePosition, Quaternion.Euler(0, actor.Avatar.Yaw.Value, 0));
                if (remotePose == null || remoteHand == null)
                {
                    remoteHand = actor.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "jnt_r_hand");
                    if (remoteHand == null) return;
                    remotePose = new S5MeleePoseDriver(remoteAim.transform, actor.transform, false);
                }
                remotePose.Sample((float)Math.Max(0, elapsed), left); remoteWasActive = true;
            }
            catch (Exception error) { Fail(error); }
        }
        void StopRemote()
        {
            if (remoteWasActive) remotePose?.RestoreFinePose();
            remoteWasActive = false;
        }
        void HideOwner() { if (ownerView != null) ownerView.SetActive(false); }
        void Fail(Exception error)
        {
            failed = true; HideOwner(); StopRemote();
            Debug.LogWarning("S5_MELEE_VISUAL_BIND_FAILED " + error.GetType().Name);
        }
        void OnDisable() { HideOwner(); StopRemote(); }
        void OnDestroy() { if (ownerView != null) Destroy(ownerView); if (remoteAim != null) Destroy(remoteAim); }
    }
}
