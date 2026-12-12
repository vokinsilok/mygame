using System;
using System.Linq;
using UnityEngine;

namespace DevGame.S1
{
    // Render-only arm poses. No root movement, colliders, damage or item state.
    public sealed class S5MeleePoseDriver
    {
        sealed class Arm
        {
            public Transform Upper, Forearm, Hand;
            public Transform ForearmRoll;
            public Quaternion RollInForearm, BindHandInForearm;
            public Vector3 AxisInForearm;
            public float UpperLength, ForearmLength;
            public Vector3 LongInHand, DorsalInHand;
            public Finger[] Fingers;
            public Arm Thumb;
            public Vector3 ThumbTipAlongLocal;
            public Transform IndexKnuckle, MiddleKnuckle, PinkyKnuckle;
        }
        sealed class Finger
        {
            public Transform[] Joints;
            public Vector3[] AlongLocal;
        }
        readonly Transform space;
        readonly Arm left, right;
        readonly Transform[] bones;
        readonly Quaternion[] rest;
        readonly bool firstPerson;
        public const float Duration = .55f;
        public const float KnifeDuration = .65f;
        static readonly float[] CurlAngles = { 55f, 120f, 165f };
        public bool Ready => left != null && right != null;

        public S5MeleePoseDriver(Transform aimSpace, Transform rig, bool ownerView)
        {
            if (aimSpace == null || rig == null) throw new ArgumentNullException();
            space = aimSpace; firstPerson = ownerView;
            bones = rig.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("jnt_", StringComparison.Ordinal)).ToArray();
            rest = bones.Select(t => t.localRotation).ToArray();
            left = Bind("l"); right = Bind("r");
            if (!Ready) throw new InvalidOperationException("S5_MELEE_ARM_RIG_REQUIRED");
        }

        Arm Bind(string side)
        {
            Transform Find(string name) => bones.FirstOrDefault(t => t.name == "jnt_" + side + "_" + name);
            var upper = Find("arm"); var fore = Find("fore_arm"); var hand = Find("hand");
            if (upper == null || fore == null || hand == null) return null;
            float a = Vector3.Distance(upper.position, fore.position), b = Vector3.Distance(fore.position, hand.position);
            if (!float.IsFinite(a) || !float.IsFinite(b) || a < .05f || b < .05f || a + b > 1.5f) return null;
            var middle = Find("hand_middle_01"); var index = Find("hand_index_01"); var pinky = Find("hand_pinky_01");
            if (middle == null || index == null || pinky == null) return null;
            Vector3 longitudinal = hand.InverseTransformDirection(middle.position - hand.position).normalized;
            Vector3 across = hand.InverseTransformDirection(pinky.position - index.position).normalized;
            Vector3 dorsal = Vector3.Cross(longitudinal, across).normalized * (side == "r" ? 1 : -1);
            if (dorsal.sqrMagnitude < .9f) return null;
            var fingers = new[] { "index", "middle", "ring", "pinky" }.Select(name =>
            {
                var joints = new[] { Find("hand_" + name + "_01"), Find("hand_" + name + "_02"), Find("hand_" + name + "_03") };
                if (joints.Any(j => j == null)) throw new InvalidOperationException("S5_MELEE_FINGER_RIG_REQUIRED");
                return new Finger { Joints = joints, AlongLocal = joints.Select((joint, i) => joint.InverseTransformDirection(i < 2 ? joints[i + 1].position - joint.position : joint.position - joints[i - 1].position).normalized).ToArray() };
            }).ToArray();
            var roll = Find("fore_arm_roll");
            var thumb0 = Find("hand_thumb_01"); var thumb1 = Find("hand_thumb_02"); var thumb2 = Find("hand_thumb_03");
            if (thumb0 == null || thumb1 == null || thumb2 == null) return null;
            var thumb = new Arm { Upper = thumb0, Forearm = thumb1, Hand = thumb2,
                UpperLength = Vector3.Distance(thumb0.position, thumb1.position), ForearmLength = Vector3.Distance(thumb1.position, thumb2.position) };
            return new Arm { Upper = upper, Forearm = fore, Hand = hand, UpperLength = a, ForearmLength = b,
                ForearmRoll = roll != null && roll.IsChildOf(fore) ? roll : null,
                RollInForearm = roll != null ? Quaternion.Inverse(fore.rotation) * roll.rotation : Quaternion.identity,
                BindHandInForearm = Quaternion.Inverse(fore.rotation) * hand.rotation,
                AxisInForearm = fore.InverseTransformDirection(hand.position - fore.position).normalized,
                LongInHand = longitudinal, DorsalInHand = dorsal, Fingers = fingers, Thumb = thumb,
                ThumbTipAlongLocal = thumb2.InverseTransformDirection(thumb2.position - thumb1.position).normalized,
                IndexKnuckle = index, MiddleKnuckle = middle, PinkyKnuckle = pinky };
        }

        public void Restore()
        {
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = rest[i];
        }

        public void RestoreCarryPose()
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i].name.Contains("_arm") || bones[i].name.Contains("_hand")))
                    bones[i].localRotation = rest[i];
        }

        public void RestoreFinePose()
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i].name.Contains("_hand_") || bones[i].name.EndsWith("_arm_roll", StringComparison.Ordinal))) bones[i].localRotation = rest[i];
        }

        // A separate render-only two-hand carry pose; the existing fist pose is unchanged.
        public void SampleLongWeapon(Vector3 rightTarget, Vector3 leftTarget, Vector3 forward, Vector3 up)
        {
            Grip(right, rightTarget, space.TransformPoint(new Vector3(.65f, -.55f, .16f)),
                (-up + forward * .12f).normalized, space.right);
            Grip(left, leftTarget, space.TransformPoint(new Vector3(-.65f, -.55f, .20f)),
                space.right, -up);
        }
        static void Grip(Arm arm, Vector3 target, Vector3 pole, Vector3 longitudinal, Vector3 dorsal)
        {
            Solve(arm, target, pole);
            dorsal = Vector3.ProjectOnPlane(dorsal, longitudinal).normalized;
            arm.Hand.rotation = Quaternion.LookRotation(longitudinal, dorsal) *
                Quaternion.Inverse(Quaternion.LookRotation(arm.LongInHand, arm.DorsalInHand));
            DistributeForearmTwist(arm);
            CloseFingers(arm, .55f);
        }

        public void Sample(float elapsed, bool leftStrike)
        {
            if (firstPerson) Restore();
            float phase = Mathf.Clamp01(elapsed / Duration);
            float reach = elapsed < 0 || elapsed > Duration ? 0 : phase < .3f
                ? Mathf.SmoothStep(0, 1, phase / .3f) : 1 - Mathf.SmoothStep(0, 1, (phase - .3f) / .7f);
            Pose(left, -1, leftStrike ? reach : 0);
            Pose(right, 1, leftStrike ? 0 : reach);
        }

        public void SampleKnife(float elapsed)
        {
            if (firstPerson) Restore();
            float phase = Mathf.Clamp01(elapsed / KnifeDuration);
            float reach = elapsed < 0 || elapsed > KnifeDuration ? 0 : phase < .3f
                ? Mathf.SmoothStep(0, 1, phase / .3f) : 1 - Mathf.SmoothStep(0, 1, (phase - .3f) / .7f);
            Pose(left, -1, 0);
            Vector3 target = space.TransformPoint(Vector3.Lerp(new Vector3(.23f, -.26f, .34f), new Vector3(.10f, -.10f, .72f), reach));
            Solve(right, target, space.TransformPoint(new Vector3(.65f, -.5f, .12f)));
            Vector3 along = Vector3.Slerp(space.forward, -space.up, reach).normalized;
            Vector3 dorsal = Vector3.ProjectOnPlane(space.right, along).normalized;
            right.Hand.rotation = Quaternion.LookRotation(along, dorsal) * Quaternion.Inverse(Quaternion.LookRotation(right.LongInHand, right.DorsalInHand));
            DistributeForearmTwist(right); CloseFingers(right, .8f);
        }

        public void PlaceKnife(Transform model, Vector3 localGrip)
        {
            Vector3 along = right.Hand.TransformDirection(right.LongInHand).normalized;
            Vector3 dorsal = right.Hand.TransformDirection(right.DorsalInHand).normalized;
            Quaternion rotation = Quaternion.LookRotation(dorsal, Vector3.Cross(along, dorsal).normalized);
            Vector3 palm = right.Hand.position + along * .065f - dorsal * .012f;
            model.SetPositionAndRotation(palm - rotation * Vector3.Scale(localGrip, model.lossyScale), rotation);
        }

        // P9 anchors describe palm contact, rather than a guessed imported wrist orientation.
        // Deriving the wrist from the canonical muzzle keeps the displayed barrel on the server pose.
        public void SamplePistol(Transform model, Vector3 rightPalmLocal, Vector3 leftPalmLocal, Vector3 muzzleLocal, Vector3 muzzleOffset)
        {
            if (firstPerson) Restore();
            Quaternion rotation = space.rotation;
            Vector3 palmOffset = new Vector3(-.012f, 0, .065f);
            Vector3 wristLocal = muzzleOffset - (muzzleLocal - rightPalmLocal) - palmOffset;
            PistolHand(right, space.TransformPoint(wristLocal), space.TransformPoint(new Vector3(.65f, -.5f, .1f)), space.forward, space.right);
            Vector3 palm = right.Hand.position + space.TransformVector(palmOffset);
            model.SetPositionAndRotation(palm - rotation * Vector3.Scale(rightPalmLocal, model.lossyScale), rotation);
            Vector3 leftPalm = model.TransformPoint(leftPalmLocal);
            Vector3 leftWrist = leftPalm - space.forward * .065f - space.right * .012f;
            PistolHand(left, leftWrist, space.TransformPoint(new Vector3(-.65f, -.5f, .1f)), space.forward, -space.right);
        }
        static void PistolHand(Arm arm, Vector3 target, Vector3 pole, Vector3 along, Vector3 dorsal)
        {
            Solve(arm, target, pole);
            arm.Hand.rotation = Quaternion.LookRotation(along, dorsal) * Quaternion.Inverse(Quaternion.LookRotation(arm.LongInHand, arm.DorsalInHand));
            DistributeForearmTwist(arm); CloseFingers(arm, .8f);
        }

        void Pose(Arm arm, float side, float reach)
        {
            // Targets are in the camera/body forward basis; IK keeps authored limb lengths.
            Vector3 guard = new Vector3(side * .20f, -.17f, .36f);
            Vector3 strike = new Vector3(side * .055f, -.13f, .78f);
            Vector3 target = space.TransformPoint(Vector3.Lerp(guard, strike, reach));
            Vector3 pole = space.TransformPoint(new Vector3(side * .65f, -.50f, .15f));
            Solve(arm, target, pole);
            Vector3 forward = Quaternion.AngleAxis(-6 * reach, space.right) * space.forward;
            Vector3 dorsal = Vector3.ProjectOnPlane(space.right * side, forward).normalized;
            arm.Hand.rotation = Quaternion.LookRotation(forward, dorsal) * Quaternion.Inverse(Quaternion.LookRotation(arm.LongInHand, arm.DorsalInHand));
            DistributeForearmTwist(arm);
            CloseFingers(arm);
        }

        static void DistributeForearmTwist(Arm arm)
        {
            if (arm.ForearmRoll == null) return;
            Quaternion delta = Quaternion.Inverse(arm.Forearm.rotation) * arm.Hand.rotation * Quaternion.Inverse(arm.BindHandInForearm);
            Vector3 projected = Vector3.Project(new Vector3(delta.x, delta.y, delta.z), arm.AxisInForearm);
            float length = Mathf.Sqrt(projected.sqrMagnitude + delta.w * delta.w);
            if (length < .00001f) return;
            Quaternion twist = new Quaternion(projected.x / length, projected.y / length, projected.z / length, delta.w / length);
            arm.ForearmRoll.rotation = arm.Forearm.rotation * Quaternion.Slerp(Quaternion.identity, twist, .5f) * arm.RollInForearm;
        }

        static void CloseFingers(Arm arm, float curl = 1)
        {
            Vector3 longitudinal = arm.Hand.TransformDirection(arm.LongInHand).normalized;
            Vector3 dorsal = arm.Hand.TransformDirection(arm.DorsalInHand).normalized;
            Vector3 curlAxis = Vector3.Cross(longitudinal, -dorsal).normalized;
            foreach (var finger in arm.Fingers) for (int i = 0; i < finger.Joints.Length; i++)
            {
                var joint = finger.Joints[i];
                Vector3 desired = Quaternion.AngleAxis(CurlAngles[i] * curl, curlAxis) * longitudinal;
                joint.rotation = Quaternion.FromToRotation(joint.TransformDirection(finger.AlongLocal[i]), desired) * joint.rotation;
            }
            Vector3 thumbTarget = (arm.IndexKnuckle.position + arm.MiddleKnuckle.position) * .5f + longitudinal * .015f - dorsal * .025f;
            Solve(arm.Thumb, thumbTarget, arm.Hand.position - dorsal * .08f + longitudinal * .01f);
            Vector3 across = (arm.PinkyKnuckle.position - arm.IndexKnuckle.position).normalized;
            arm.Thumb.Hand.rotation = Quaternion.FromToRotation(arm.Thumb.Hand.TransformDirection(arm.ThumbTipAlongLocal), across) * arm.Thumb.Hand.rotation;
        }

        static void Solve(Arm arm, Vector3 target, Vector3 pole)
        {
            Vector3 start = arm.Upper.position, delta = target - start;
            float a = arm.UpperLength, b = arm.ForearmLength;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .002f, a + b - .002f);
            Vector3 direction = delta.sqrMagnitude > .000001f ? delta.normalized : Vector3.forward;
            Vector3 bend = Vector3.ProjectOnPlane(pole - start, direction);
            if (bend.sqrMagnitude < .000001f) bend = Vector3.Cross(direction, Vector3.up);
            if (bend.sqrMagnitude < .000001f) bend = Vector3.Cross(direction, Vector3.right);
            bend.Normalize();
            float along = (a * a + distance * distance - b * b) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Vector3 elbow = start + direction * along + bend * height;
            arm.Upper.rotation = Quaternion.FromToRotation(arm.Forearm.position - start, elbow - start) * arm.Upper.rotation;
            Vector3 end = start + direction * distance;
            arm.Forearm.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Forearm.position, end - arm.Forearm.position) * arm.Forearm.rotation;
        }
    }
}
