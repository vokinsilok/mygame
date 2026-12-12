using NUnit.Framework;

namespace DevGame.VisualSlice.Tests
{
    public sealed class PresentationPolicyTests
    {
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void HeadlessProcessNeverCreatesInterfaceBeforeBootstrap(bool batch, bool nullGraphics)
        {
            Assert.That(PresentationPolicy.ShouldCreateInterface(batch, nullGraphics, new[] { "game", "--prototype-role", "client" }), Is.False);
        }
        [Test]
        public void NativeServerRoleDoesNotCreateInterfaceEvenBeforeNetworkStarts()
        {
            Assert.That(PresentationPolicy.ShouldCreateInterface(false, false, new[] { "game", "--prototype-role", "server" }), Is.False);
            Assert.That(PresentationPolicy.ShouldCreateInterface(false, false, new[] { "game", "--prototype-role", "client" }), Is.True);
            Assert.That(PresentationPolicy.ShouldCreateInterface(false, false, new[] { "game" }), Is.True);
        }
    }
}
