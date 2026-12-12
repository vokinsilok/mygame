using System;
using DevGame.Prototype.Gameplay;
using DevGame.Prototype.Zone;
using NUnit.Framework;
using UnityEngine;

namespace DevGame.Prototype.Tests
{
    public sealed class GameplayContractTests
    {
        private const string Character = "40000000-0000-0000-0000-000000000001";

        private static SnapshotDto Snapshot() => new SnapshotDto {
            character_id = Character, world_id = "30000000-0000-0000-0000-000000000001", server_id = "prototype-zone",
            version = 4, checkpoint_sequence = 3, health = 70, position = new PositionDto { x = 780, y = 8.73f, z = -1380 },
            items = Array.Empty<ItemDto>() };

        [Test]
        public void SnapshotRejectsWrongScopeAndInvalidState()
        {
            SnapshotDto snapshot = Snapshot();
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.True);
            snapshot.server_id = "another-server";
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.False);
            snapshot = Snapshot(); snapshot.health = float.NaN;
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.False);
            snapshot = Snapshot(); snapshot.position.z = 100001;
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.False);
            snapshot = Snapshot(); snapshot.checkpoint_sequence = -1;
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.False);
        }

        [Test]
        public void InventoryRejectsDuplicateUidAndTwoLocations()
        {
            SnapshotDto snapshot = Snapshot();
            var item = new ItemDto { item_id = "50000000-0000-0000-0000-000000000001", item_type = "scrap",
                version = 2, location = "character", character_id = Character };
            snapshot.items = new[] { item };
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.True);
            snapshot.items = new[] { item, item };
            Assert.That(PrototypeSession.ValidSnapshot(snapshot, Character), Is.False);
            item.position = new PositionDto();
            Assert.That(PrototypeSession.ValidItem(item), Is.False);
        }

        [Test]
        public void H2ContainsCenterAndBoundaryButNotOutsideAndIgnoresHeight()
        {
            var danger = new PrototypeDanger(new Vector3(754, 8.5352f, -113), new Vector2(150, 150));
            Assert.That(danger.Contains(new Vector3(754, 5000, -113)), Is.True);
            Assert.That(danger.Contains(new Vector3(904, 0, -113)), Is.True);
            Assert.That(danger.Contains(new Vector3(905, 0, -113)), Is.False);
            Assert.That(danger.Contains(new Vector3(754, 0, 38)), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => new PrototypeDanger(Vector3.zero, new Vector2(0, 150)));
        }
    }
}
