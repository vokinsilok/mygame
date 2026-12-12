using UnityEngine;

namespace DevGame.S2.Content
{
    /// <summary>Только нормализованная визуальная фаза. Gameplay владеет временем, отменой и результатом.</summary>
    [DisallowMultipleComponent]
    public sealed class S2UsePresentation : MonoBehaviour
    {
        public enum UsePose { Eat, Drink, Wrap, Treat, Repair }
        public Transform ItemRoot;
        public Transform LeftArm;
        public Transform RightArm;
        public UsePose Pose;
        public bool LeftArmFollowsItem, RightArmFollowsItem;
        Vector3 itemPosition, leftPosition, rightPosition;
        Quaternion itemRotation, leftRotation, rightRotation;
        Vector3 leftItemPosition, rightItemPosition;
        Quaternion leftItemRotation, rightItemRotation;
        bool captured;

        void Awake() { Capture(); }
        void Capture()
        {
            if (captured) return;
            if (ItemRoot != null) { itemPosition = ItemRoot.localPosition; itemRotation = ItemRoot.localRotation; }
            if (LeftArm != null) { leftPosition = LeftArm.localPosition; leftRotation = LeftArm.localRotation; }
            if (RightArm != null) { rightPosition = RightArm.localPosition; rightRotation = RightArm.localRotation; }
            if (ItemRoot != null)
            {
                if (LeftArm != null) { leftItemPosition = ItemRoot.InverseTransformPoint(LeftArm.position); leftItemRotation = Quaternion.Inverse(ItemRoot.rotation) * LeftArm.rotation; }
                if (RightArm != null) { rightItemPosition = ItemRoot.InverseTransformPoint(RightArm.position); rightItemRotation = Quaternion.Inverse(ItemRoot.rotation) * RightArm.rotation; }
            }
            captured = true;
        }
        public void SetProgress(float normalized)
        {
            Capture();
            float t = Mathf.Clamp01(normalized);
            float lift = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .22f)) * (1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - .78f) / .22f)));
            float work = Mathf.Sin(Mathf.Clamp01((t - .22f) / .56f) * Mathf.PI * 6) * lift;
            bool wrap = Pose == UsePose.Wrap || Pose == UsePose.Treat || Pose == UsePose.Repair;
            if (ItemRoot != null)
            {
                ItemRoot.localPosition = itemPosition + new Vector3(wrap ? work * .018f : 0, lift * (wrap ? .035f : .115f), -lift * .075f);
                ItemRoot.localRotation = itemRotation * Quaternion.Euler(Pose == UsePose.Drink ? -lift * 55 : wrap ? work * 12 : -lift * 18, 0, wrap ? work * 8 : 0);
            }
            if (LeftArm != null)
            {
                if (LeftArmFollowsItem && ItemRoot != null) { LeftArm.position = ItemRoot.TransformPoint(leftItemPosition); LeftArm.rotation = ItemRoot.rotation * leftItemRotation; }
                else { LeftArm.localPosition = leftPosition + new Vector3(lift * .035f, lift * .025f, 0); LeftArm.localRotation = leftRotation * Quaternion.Euler(work * 4, 0, lift * -12); }
            }
            if (RightArm != null)
            {
                if (RightArmFollowsItem && ItemRoot != null) { RightArm.position = ItemRoot.TransformPoint(rightItemPosition); RightArm.rotation = ItemRoot.rotation * rightItemRotation; }
                else { RightArm.localPosition = rightPosition + new Vector3(-lift * .025f, lift * .055f, -lift * .025f); RightArm.localRotation = rightRotation * Quaternion.Euler(-lift * 12, work * 3, lift * 12); }
            }
        }
        public void ResetPose() { SetProgress(0); }
        void OnDisable() { if (captured) ResetPose(); }
    }
}
