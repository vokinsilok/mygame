using DevGame.Prototype.Gameplay;
using NUnit.Framework;

namespace DevGame.Prototype.Tests
{
    public sealed class SessionSafetyRegressionTests
    {
        [Test]
        public void SlowCheckpointThenHeartbeatCannotExtendExpiredAuthority()
        {
            var safety = new SessionSafety(0);
            // Checkpoint занимает t2..17, следующий heartbeat — t17..32; coroutine ещё не вернулась.
            Assert.That(safety.Check(2), Is.True);
            Assert.That(safety.Check(17), Is.True);
            Assert.That(safety.Authority.IsActive(19.999), Is.True);
            Assert.That(safety.Authority.IsActive(20), Is.False);
            Assert.That(safety.Check(20), Is.False);
            Assert.That(safety.FailureCode, Is.EqualTo("PROTO_LEASE_UNCERTAIN"));
            Assert.That(safety.Renew(32, 17), Is.False);
            Assert.That(safety.Authority.IsActive(32), Is.False);
        }

        [Test]
        public void FirstEffectAfterLongFrameRejectsExpiredAuthorityWithoutWatchdogTick()
        {
            var safety = new SessionSafety(0);
            Assert.That(safety.Check(2), Is.True);
            // Между t2 и t32 не было Update/coroutine; прямой pre-effect gate всё равно запрещает эффект.
            Assert.That(safety.Authority.IsActive(32), Is.False);
            Assert.That(safety.Renew(32, 17), Is.False);
            Assert.That(safety.Authority.IsActive(33), Is.False);
        }

        [Test]
        public void AmbiguousMutationResponsesRevokeFurtherActions()
        {
            long[] statuses = { 500, 200, 200, 418, 409 };
            string[] codes = { "ITEM_NOT_GROUND", "PROTO_API_RESPONSE_TOO_LARGE", "PROTO_API_INVALID_RESPONSE", "ITEM_NOT_GROUND", "UNRECOGNIZED" };
            for (int index = 0; index < statuses.Length; index++)
            {
                var safety = new SessionSafety(0);
                Assert.That(ApiResponsePolicy.IsUnknownMutation("POST", statuses[index], codes[index], false), Is.True);
                Assert.That(safety.ObserveItemFailure(statuses[index], codes[index]), Is.False);
                Assert.That(safety.Check(5), Is.False);
                Assert.That(safety.Authority.IsActive(5), Is.False);
                Assert.That(safety.ObserveItemFailure(409, "ITEM_NOT_GROUND"), Is.False);
                Assert.That(safety.Renew(6, 5), Is.False);
            }
        }

        [Test]
        public void OnlyVerifiedRecoverableItemRejectionPreservesAuthority()
        {
            var safety = new SessionSafety(0);
            Assert.That(ApiResponsePolicy.IsUnknownMutation("POST", 409, "ITEM_NOT_GROUND", false), Is.False);
            Assert.That(safety.ObserveItemFailure(409, "ITEM_NOT_GROUND"), Is.True);
            Assert.That(safety.Check(5), Is.True);
            Assert.That(safety.ObserveItemFailure(409, "LEASE_STALE"), Is.False);
            Assert.That(safety.Authority.IsActive(5), Is.False);
            Assert.That(ApiResponsePolicy.IsUnknownMutation("POST", 409, "ITEM_NOT_GROUND", false, true), Is.True);
            Assert.That(ApiResponsePolicy.IsUnknownMutation("POST", 409, "ITEM_NOT_GROUND", false, false, false), Is.True);
        }
    }
}
