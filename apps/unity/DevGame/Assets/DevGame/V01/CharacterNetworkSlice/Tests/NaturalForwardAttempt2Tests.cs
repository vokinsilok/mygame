using DevGame.V01.Presentation.R4;
using NUnit.Framework;
namespace DevGame.V01.PresentationTests
{
    public sealed class NaturalForwardAttempt2Tests
    {
        [Test] public void AllActiveMovingClipsKeepExistingRetimeGuard()
        {for(int i=1;i<=660;i++){float speed=i*.01f;var w=NaturalForwardAttempt2Sample.BlendWeights(speed);float f=NaturalForwardAttempt2Sample.MovingFrequency(speed);Assert.That(w[2]+w[3],Is.GreaterThan(0));if(w[2]>0)Assert.That(f*.7f,Is.InRange(.89999f,1.10001f));if(w[3]>0)Assert.That(f*.6f,Is.InRange(.89999f,1.10001f));}}
    }
}
