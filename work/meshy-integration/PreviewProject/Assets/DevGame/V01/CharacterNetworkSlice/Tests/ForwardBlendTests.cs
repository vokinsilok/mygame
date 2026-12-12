using DevGame.V01.Presentation;
using NUnit.Framework;

namespace DevGame.V01.PresentationTests
{
    public sealed class ForwardBlendTests
    {
        private static ForwardBlendConfiguration Config=>new ForwardBlendConfiguration(3.5f,6,.7f,.6f,4);
        [Test]
        public void ForwardSweepHasNoCapsuleGapAndKeepsGaitWeight()
        {
            var policy=new ForwardBlendPolicy();
            for(int i=1;i<=660;i++)
            {
                float speed=i*.01f;var frame=policy.Step(speed,speed,1,.016f,true,false,Config);
                Assert.That(frame.Mode,Is.EqualTo(PresentationMode.ForwardBlend),"speed="+speed);
                Assert.That(frame.IdleWeight+frame.JogWeight+frame.RunWeight,Is.EqualTo(1).Within(.00001));
                Assert.That(frame.JogWeight+frame.RunWeight,Is.GreaterThan(0),"Не показывать чистый Idle при движении");
                if(frame.JogWeight>0)Assert.That(frame.JogRate,Is.InRange(.89999f,1.10001f));
                if(frame.RunWeight>0)Assert.That(frame.RunRate,Is.InRange(.89999f,1.10001f));
            }
        }
        [Test]
        public void StopRequiresStableStillnessAndLowRealMovementKeepsGait()
        {
            var policy=new ForwardBlendPolicy();policy.Step(3.5f,3.5f,1,.016f,true,false,Config);
            Assert.That(policy.Step(0,2,1,.016f,true,false,Config).Mode,Is.EqualTo(PresentationMode.ForwardBlend));
            ForwardBlendFrame frame=default;
            for(int i=0;i<6;i++)frame=policy.Step(0,1,1,.016f,true,false,Config);
            Assert.That(frame.Mode,Is.EqualTo(PresentationMode.Idle));
            Assert.That(policy.Step(.01f,.01f,1,.016f,true,false,Config).JogWeight,Is.GreaterThan(0));
        }
        [Test]
        public void SpeedChangeKeepsPhaseAndReadyResetClearsIt()
        {
            var policy=new ForwardBlendPolicy();var jog=policy.Step(3.5f,3.5f,1,.016f,true,false,Config);
            var run=policy.Step(6,6,1,.016f,true,false,Config);
            Assert.That(run.Phase,Is.GreaterThan(jog.Phase));Assert.That(run.Phase-jog.Phase,Is.LessThan(.03f));
            Assert.That(policy.Step(0,0,1,.016f,false,false,Config).Mode,Is.EqualTo(PresentationMode.Hidden));
            Assert.That(policy.Step(0,0,1,.016f,true,false,Config).Phase,Is.LessThan(.01f));
        }
        [TestCase(float.NaN,1,false)] [TestCase(6.7f,1,false)] [TestCase(3.5f,-1,false)] [TestCase(3.5f,1,true)]
        public void InvalidOrUnsupportedSignalKeepsExplicitFallback(float speed,float dot,bool teleport)
        { Assert.That(new ForwardBlendPolicy().Step(speed,speed,dot,.016f,true,teleport,Config).Mode,Is.EqualTo(PresentationMode.Unsupported)); }
    }
}
