using DevGame.Prototype.Core;
using NUnit.Framework;
using UnityEngine;

namespace DevGame.VisualSlice.Tests
{
    public sealed class PresentationTests
    {
        [TestCase(false, 4, null, ItemActionOutcome.Pending)]
        [TestCase(false, 5, null, ItemActionOutcome.Confirmed)]
        [TestCase(false, null, 5, ItemActionOutcome.Pending)]
        [TestCase(true, 4, 5, ItemActionOutcome.Pending)]
        [TestCase(true, null, 4, ItemActionOutcome.Pending)]
        [TestCase(true, null, 5, ItemActionOutcome.Confirmed)]
        public void ReplicatedOwnershipAndNewVersionDetermineConfirmation(bool drop, object inventory, object ground, ItemActionOutcome expected)
        {
            long? inv = inventory == null ? null : (long?)System.Convert.ToInt64(inventory);
            long? floor = ground == null ? null : (long?)System.Convert.ToInt64(ground);
            Assert.That(ItemActionObservation.Evaluate(true, drop, 4, inv, floor, 1, 12), Is.EqualTo(expected));
        }
        [Test]
        public void TimeoutAndDisconnectionDoNotClaimSuccess()
        {
            Assert.That(ItemActionObservation.Evaluate(true, false, 4, null, 4, 12, 12), Is.EqualTo(ItemActionOutcome.Unknown));
            Assert.That(ItemActionObservation.Evaluate(false, false, 4, 5, null, 1, 12), Is.EqualTo(ItemActionOutcome.Unknown));
        }
#if !UNITY_SERVER
        [Test]
        public void InventoryBlocksMovementAndRequiresNeutralAfterClosing()
        {
            var gameObject = new GameObject("presentation-input-test");
            CursorLockMode previousLock = Cursor.lockState;
            bool previousVisible = Cursor.visible;
            try
            {
                var avatar = gameObject.AddComponent<PrototypeAvatar>();
                avatar.SetPresentationBlocked(true);
                Assert.That(avatar.PresentationBlocked, Is.True);
                Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
                avatar.SetPresentationBlocked(false);
                Assert.That(avatar.PresentationBlocked, Is.False);
                var field = typeof(PrototypeAvatar).GetField("nativeGate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var gate = (NativeInputGate)field.GetValue(avatar);
                Assert.That(gate.CanRead(true, true, true), Is.False);
                Assert.That(gate.CanRead(true, true, false), Is.False);
                Assert.That(gate.CanRead(true, true, true), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
                Cursor.lockState = previousLock;
                Cursor.visible = previousVisible;
            }
        }
#endif
    }
}
