using System.Reflection;
using System.Text.RegularExpressions;
using DevGame.Prototype.Core;
using DevGame.V01.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace DevGame.V01.PresentationTests
{
    public sealed class ForwardR6Tests
    {
        [Test] public void SustainedUnsupportedKeepsMeasurementsAndRecoversWithoutIdleAtSpeed()
        {
            var input = new ForwardPoseInput(); Vector3 p = new Vector3(30, 3, 60); input.Step(p, Vector3.forward, 1 / 60f, true);
            for (int n = 0; n < 600; n++)
            {
                p += Vector3.back * .05f; Assert.That(input.Step(p, Vector3.forward, 1 / 60f, true), Is.False);
                Assert.That(input.ResetThisFrame, Is.False); Assert.That(input.RawSpeed, Is.EqualTo(3).Within(.001)); Assert.That(input.Displacement.z, Is.LessThan(0));
            }
            bool supported = false;
            for (int n = 0; n < 120; n++)
            {
                p += Vector3.forward * .05f; supported = input.Step(p, Vector3.forward, 1 / 60f, true);
                Assert.That(input.ResetThisFrame, Is.False); if (supported) Assert.That(input.Speed, Is.GreaterThan(.001f));
            }
            Assert.That(supported, Is.True); Assert.That(input.Speed, Is.EqualTo(3).Within(.001));
        }
        [Test] public void UnsupportedSequenceKeepsOneGraphAndModelUntilRoleHide()
        {
            var profile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var root = new GameObject("R6 lifecycle test");
            try
            {
                var avatar = root.AddComponent<PrototypeAvatar>(); avatar.Ready.Value = true; avatar.Health.Value = 100;
                var remote = root.AddComponent<RemoteCharacterPresentation>(); remote.profile = profile;
                typeof(RemoteCharacterPresentation).GetField("avatar", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(remote, avatar);
                var step = typeof(RemoteCharacterPresentation).GetMethod("UpdateForwardPose", BindingFlags.NonPublic | BindingFlags.Instance);
                step.Invoke(remote, new object[] { true, 1 / 60f }); var driver = remote.PoseDriver; Assert.That(driver, Is.Not.Null);
                int children = root.transform.childCount;
                for (int n = 0; n < 600; n++)
                {
                    root.transform.position += Vector3.back * .05f; step.Invoke(remote, new object[] { true, 1 / 60f });
                    Assert.That(remote.Mode, Is.EqualTo(PresentationMode.Unsupported)); Assert.That(remote.PoseDriver, Is.SameAs(driver)); Assert.That(root.transform.childCount, Is.EqualTo(children));
                }
                for (int n = 0; n < 120; n++) { root.transform.position += Vector3.forward * .05f; step.Invoke(remote, new object[] { true, 1 / 60f }); }
                Assert.That(remote.PoseDriver, Is.SameAs(driver)); Assert.That(remote.Mode, Is.EqualTo(PresentationMode.ForwardBlend));
                Assert.That(root.GetComponentInChildren<Animator>().enabled, Is.True);
                foreach (var renderer in root.GetComponentsInChildren<Renderer>()) Assert.That(renderer.enabled, Is.True);
                // В EditMode проверяем runtime disposal без игрового кадра Destroy.
                LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode!"));
                step.Invoke(remote, new object[] { false, 1 / 60f }); Assert.That(remote.PoseDriver, Is.Null); Assert.That(remote.Mode, Is.EqualTo(PresentationMode.Hidden));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
