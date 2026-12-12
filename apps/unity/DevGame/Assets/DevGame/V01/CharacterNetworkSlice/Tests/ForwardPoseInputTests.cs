using DevGame.V01.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace DevGame.V01.PresentationTests
{
    public sealed class ForwardPoseInputTests
    {
        [Test] public void MeasuredSpeedIgnoresWorldOriginAndHeightAndSmoothsInstantStop()
        {
            var input = new ForwardPoseInput(); var p = new Vector3(30, 7, 80); var forward = Quaternion.Euler(0, 65, 0) * Vector3.forward;
            Assert.That(input.Step(p, forward, .02f, true), Is.True);
            for (int i = 0; i < 100; i++) { p += forward * .12f + Vector3.up * .01f; Assert.That(input.Step(p, forward, .02f, true), Is.True); }
            Assert.That(input.Speed, Is.EqualTo(6).Within(.001));
            Assert.That(input.Step(p, forward, .02f, true), Is.True); Assert.That(input.Speed, Is.InRange(4.9f, 5f));
            for (int i = 0; i < 60; i++) input.Step(p, forward, .02f, true);
            Assert.That(input.Speed, Is.Zero);
        }
        [Test] public void DiscontinuitiesAndNotReadyDiscardVelocity()
        {
            var input = new ForwardPoseInput(); input.Step(Vector3.zero, Vector3.forward, .02f, true);
            input.Step(Vector3.forward * .12f, Vector3.forward, .02f, true); Assert.That(input.Speed, Is.GreaterThan(0));
            Assert.That(input.Step(new Vector3(50, 4, 90), Vector3.forward, .02f, true), Is.True);
            Assert.That(input.ResetThisFrame, Is.True); Assert.That(input.Speed, Is.Zero);
            Assert.That(input.Step(Vector3.zero, Vector3.forward, float.NaN, true), Is.False); Assert.That(input.Speed, Is.Zero);
            Assert.That(input.Step(Vector3.zero, Vector3.forward, .02f, false), Is.False);
            Assert.That(input.Step(Vector3.zero, Vector3.forward, .02f, true), Is.True); Assert.That(input.ResetThisFrame, Is.True);
        }
        [Test] public void UnsupportedBackwardDisplacementIsDetected()
        {
            var input = new ForwardPoseInput(); input.Step(Vector3.zero, Vector3.forward, .02f, true);
            Assert.That(input.Step(Vector3.back * .1f, Vector3.forward, .02f, true), Is.False);
        }
    }
}
