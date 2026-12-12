using DevGame.Prototype.Gameplay;
using NUnit.Framework;

namespace DevGame.Prototype.Tests
{
    public sealed class GameplayJsonTests
    {
        private const string InventoryJson = "{\"item_id\":\"50000000-0000-0000-0000-000000000001\",\"item_type\":\"scrap\",\"version\":2,\"location\":\"character\",\"character_id\":\"40000000-0000-0000-0000-000000000001\",\"position\":null}";

        [Test]
        public void CommittedPickupPreservesNullPositionAndValidOwnership()
        {
            Assert.That(GameplayJson.TryRead(InventoryJson, out ItemDto item), Is.True);
            Assert.That(item.position, Is.Null);
            Assert.That(PrototypeSession.ValidItem(item), Is.True);
        }

        [Test]
        public void TwoLocationsAreRejectedWithoutNormalizingTheResponse()
        {
            string json = InventoryJson.Replace("\"position\":null", "\"position\":{\"x\":1,\"y\":2,\"z\":3}");
            Assert.That(GameplayJson.TryRead(json, out ItemDto item), Is.True);
            Assert.That(PrototypeSession.ValidItem(item), Is.False);
        }

        [Test]
        public void MalformedOrNullResponseIsNotSuccess()
        {
            Assert.That(GameplayJson.TryRead("null", out ItemDto _), Is.False);
            Assert.That(GameplayJson.TryRead("{", out ItemDto _), Is.False);
        }
    }
}
