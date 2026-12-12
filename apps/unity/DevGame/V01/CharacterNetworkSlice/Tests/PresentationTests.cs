using DevGame.V01.Presentation;
using NUnit.Framework;

namespace DevGame.V01.PresentationTests
{
    public sealed class CoverageTests
    {
        [TestCase(0,1,PresentationMode.Idle)] [TestCase(.645f,1,PresentationMode.Unsupported)]
        [TestCase(3.5f,1,PresentationMode.Unsupported)] [TestCase(6,1,PresentationMode.ForwardRun)]
        [TestCase(5.4f,1,PresentationMode.ForwardRun)] [TestCase(6.6f,1,PresentationMode.ForwardRun)]
        [TestCase(6.7f,1,PresentationMode.Unsupported)] [TestCase(6,-1,PresentationMode.Unsupported)] [TestCase(6,0,PresentationMode.Unsupported)]
        public void OnlyDeclaredSpeedAndDirectionCoverage(float speed,float dot,PresentationMode expected)=>Assert.That(PresentationCoverage.Classify(speed,dot,true),Is.EqualTo(expected));
        [Test] public void ReadyOwnerAndHeadlessNeverAuthorizeVisualHierarchy()
        {
            Assert.That(PresentationCoverage.Classify(0,1,false),Is.EqualTo(PresentationMode.Hidden));
            Assert.That(PresentationCoverage.CanRender(true,true,true,false,false),Is.False);
            Assert.That(PresentationCoverage.CanRender(true,true,false,true,false),Is.False);
            Assert.That(PresentationCoverage.CanRender(true,false,false,false,true),Is.False);
            Assert.That(PresentationCoverage.CanRender(false,true,false,false,false),Is.False);
            Assert.That(PresentationCoverage.CanRender(true,true,false,false,false),Is.True);
        }
    }
}
