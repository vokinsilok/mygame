using DevGame.Prototype.Core;
using NUnit.Framework;
using UnityEngine;

namespace DevGame.Integration.EditorTools
{
    public sealed class RestorePhysicsTests
    {
        [Test]
        public void LegacyRayReproducesIndependentQaDrift()
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture();
            var result = fixture.Run(PrototypeRestorePhysicsProbe.SavedCreasePose, true);
            PrototypeRestorePhysicsProbe.Save("legacy-red-repro.json", result);
            Assert.That(result.cumulativeXZ, Is.GreaterThan(.1f), "Fixture обязан выявлять исходный контрактный fail");
            Assert.That(result.cycles[0].settled.x, Is.EqualTo(728.3274536132812f));
            Assert.That(result.cycles[0].settled.z, Is.EqualTo(-648.45654296875f));
        }

        [Test]
        public void SavedCreasePoseRemainsIdenticalThroughTenLifecycles()
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture();
            var result = fixture.Run(PrototypeRestorePhysicsProbe.SavedCreasePose);
            PrototypeRestorePhysicsProbe.Save("crease-fixed.json", result);
            Assert.That(result.cumulativeXZ, Is.EqualTo(0));
            foreach (var cycle in result.cycles)
            {
                Assert.That(cycle.preMove, Is.EqualTo(cycle.snapshot));
                Assert.That(cycle.settled, Is.EqualTo(result.initial));
                Assert.That(cycle.grounded, Is.True);
            }
        }

        [TestCase(722, -648, "gentle-face")]
        [TestCase(728, -642, "steep-face")]
        public void SettledFacePoseDoesNotAccumulateRestoreDrift(float x, float z, string label)
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture();
            // Реальный луч задаёт лишь начальную воздушную точку fixture, не политику restore.
            Physics.SyncTransforms();
            Assert.That(fixture.PhysicsWorld.Raycast(new Vector3(x, 1000, z), Vector3.down, out RaycastHit hit, 2000), Is.True);
            Vector3 settled = fixture.Settle(hit.point + Vector3.up);
            var result = fixture.Run(settled);
            PrototypeRestorePhysicsProbe.Save(label + "-fixed.json", result);
            Assert.That(result.cumulativeXZ, Is.EqualTo(0));
            foreach (var cycle in result.cycles) Assert.That(cycle.preMove, Is.EqualTo(cycle.snapshot));
        }

        [Test]
        public void FlatPoseIsNotSnappedToRoof()
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture(true);
            fixture.AddBox("Крыша", new Vector3(0, 3, 0), new Vector3(10, .2f, 10));
            var result = fixture.Run(Vector3.zero);
            PrototypeRestorePhysicsProbe.Save("flat-roof-fixed.json", result);
            foreach (var cycle in result.cycles) Assert.That(cycle.settled, Is.EqualTo(Vector3.zero));
        }

        [TestCase(-2, "PROTO_RESTORE_UNSUPPORTED")]
        [TestCase(4, "PROTO_RESTORE_UNSUPPORTED")]
        public void UnsupportedPoseIsRejectedWithoutMovingOrEnabling(float height, string code)
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture(true);
            Vector3 pose = Vector3.up * height;
            Assert.That(fixture.Enable(pose, out CapsuleRestoreSupport support), Is.False);
            Assert.That(support.Failure, Is.EqualTo(code));
            Assert.That(fixture.Controller.enabled, Is.False);
            Assert.That(fixture.Controller.transform.position, Is.EqualTo(pose));
        }

        [Test]
        public void CapsuleVolumeCollisionIsRejectedEvenWhenCenterRayHasGround()
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture(true);
            fixture.AddBox("Препятствие внутри капсулы", new Vector3(.2f, 1, 0), new Vector3(.2f, .5f, .5f));
            Assert.That(fixture.Enable(Vector3.zero, out CapsuleRestoreSupport support), Is.False);
            Assert.That(support.Failure, Is.EqualTo("PROTO_RESTORE_COLLISION"));
            Assert.That(fixture.Controller.enabled, Is.False);
        }

        [Test]
        public void InitialSeedAirClearanceFallsToFloorWithoutHorizontalTeleport()
        {
            using var fixture = new PrototypeRestorePhysicsProbe.Fixture(true);
            Vector3 settled = fixture.Settle(Vector3.up * 1.95f);
            Assert.That(settled.x, Is.EqualTo(0)); Assert.That(settled.z, Is.EqualTo(0));
            Assert.That(settled.y, Is.InRange(-.001f, .05f));
        }
    }
}
