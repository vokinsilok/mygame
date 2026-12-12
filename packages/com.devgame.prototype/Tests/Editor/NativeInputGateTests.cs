using DevGame.Prototype.Core;
using NUnit.Framework;

namespace DevGame.Prototype.Tests
{
    public sealed class NativeInputGateTests
    {
        [Test]
        public void SpawnWithHeldKeyRequiresReleaseBeforeMovement()
        {
            var gate = new NativeInputGate();
            Assert.That(gate.CanRead(true, true, true), Is.False);
            Assert.That(gate.Armed, Is.False);
            Assert.That(gate.CanRead(true, true, false), Is.False);
            Assert.That(gate.CanRead(true, true, true), Is.True);
        }

        [Test]
        public void FocusLossImmediatelyDisarmsAndHeldRegainDoesNotRearm()
        {
            var gate = new NativeInputGate();
            gate.CanRead(true, true, false);
            Assert.That(gate.CanRead(true, true, true), Is.True);
            Assert.That(gate.CanRead(false, true, true), Is.False);
            for (int frame = 0; frame < 100; frame++) Assert.That(gate.CanRead(true, true, true), Is.False);
            Assert.That(gate.CanRead(true, true, false), Is.False);
            Assert.That(gate.Armed, Is.True);
            Assert.That(gate.CanRead(true, true, true), Is.True);
        }

        [Test]
        public void UnlockedCursorAndExplicitLifecycleDisarmRequireRelease()
        {
            var gate = new NativeInputGate();
            gate.CanRead(true, true, false);
            Assert.That(gate.CanRead(true, false, false), Is.False);
            Assert.That(gate.Armed, Is.False);
            gate.CanRead(true, true, false);
            gate.Disarm();
            Assert.That(gate.CanRead(true, true, true), Is.False);
            Assert.That(gate.CanRead(false, true, false), Is.False);
            Assert.That(gate.Armed, Is.False);
        }
    }
}
