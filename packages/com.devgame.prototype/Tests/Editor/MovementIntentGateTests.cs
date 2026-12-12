using DevGame.Prototype.Core;
using NUnit.Framework;

namespace DevGame.Prototype.Tests
{
    public sealed class MovementIntentGateTests
    {
        [Test]
        public void DuplicateAndOldCommandsDoNotReplaceAcceptedIntent()
        {
            var gate = new MovementIntentGate();
            Assert.That(gate.TryAccept(new MovementIntent(10, 1, 0, 90, false), 1), Is.True);
            Assert.That(gate.TryAccept(new MovementIntent(10, -1, 0, 0, true), 1.05), Is.False);
            Assert.That(gate.TryAccept(new MovementIntent(9, -1, 0, 0, true), 1.1), Is.False);
            Assert.That(gate.TryRead(1.2, out MovementIntent current), Is.True);
            Assert.That(current.X, Is.EqualTo(1));
            Assert.That(current.Yaw, Is.EqualTo(90));
        }

        [Test]
        public void InvalidNumbersAndUnnormalisedVectorDoNotRefreshInputLifetime()
        {
            var gate = new MovementIntentGate();
            Assert.That(gate.TryAccept(new MovementIntent(1, 0, 1, 0, false), 1), Is.True);
            Assert.That(gate.TryAccept(new MovementIntent(2, float.NaN, 0, 0, false), 1.1), Is.False);
            Assert.That(gate.TryAccept(new MovementIntent(3, 1, 1, 0, false), 1.2), Is.False);
            Assert.That(gate.TryAccept(new MovementIntent(4, 0, 0, float.PositiveInfinity, false), 1.21), Is.False);
            Assert.That(gate.TryAccept(new MovementIntent(5, 0, 0, 360, false), 1.22), Is.False);
            Assert.That(gate.TryRead(1.251, out _), Is.False);
        }

        [Test]
        public void FloodIsBoundedAndTokensRecover()
        {
            var gate = new MovementIntentGate();
            for (uint sequence = 1; sequence <= 10; sequence++)
                Assert.That(gate.TryAccept(new MovementIntent(sequence, 0, 1, 0, false), 1), Is.True);
            Assert.That(gate.TryAccept(new MovementIntent(11, 0, 1, 0, false), 1), Is.False);
            Assert.That(gate.TryAccept(new MovementIntent(12, 0, 1, 0, false), 1.1), Is.True);
        }

        [Test]
        public void SequenceWrapAcceptsNextCommandAndRejectsReplay()
        {
            var gate = new MovementIntentGate();
            Assert.That(gate.TryAccept(new MovementIntent(uint.MaxValue, 0, 0, 0, false), 1), Is.True);
            Assert.That(gate.TryAccept(new MovementIntent(0, 0, 1, 0, false), 1.05), Is.True);
            Assert.That(gate.TryAccept(new MovementIntent(uint.MaxValue, 0, 0, 0, false), 1.1), Is.False);
        }
    }
}
