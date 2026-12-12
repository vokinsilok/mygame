using DevGame.V01.Presentation.R4;
using NUnit.Framework;
using UnityEngine;
namespace DevGame.V01.PresentationTests
{
    public sealed class NaturalForwardTests
    {
        [Test] public void EveryMovingSpeedContainsNaturalMovingClip()
        {for(int i=1;i<=660;i++){var w=NaturalForwardSample.BlendWeights(i*.01f);Assert.That(w[1]+w[2]+w[3],Is.GreaterThan(0));Assert.That(w[0]+w[1]+w[2]+w[3],Is.EqualTo(1).Within(1e-6));}}
        [TestCase(float.NaN)][TestCase(-1f)][TestCase(6.7f)] public void InvalidSpeedRejected(float speed)
        {Assert.Throws<System.ArgumentOutOfRangeException>(()=>NaturalForwardSample.BlendWeights(speed));}
        [Test] public void TwoBoneSolvePreservesLengthsAndReachesTarget()
        {
            var h=new GameObject("hip");var k=new GameObject("knee");var f=new GameObject("foot");
            try{k.transform.SetParent(h.transform);f.transform.SetParent(k.transform);k.transform.localPosition=new Vector3(0,-.45f,.1f);f.transform.localPosition=new Vector3(0,-.45f,-.1f);
                float a=Vector3.Distance(h.transform.position,k.transform.position),b=Vector3.Distance(k.transform.position,f.transform.position);var target=new Vector3(.04f,-.82f,.18f);
                NaturalForwardSample.Solve(h.transform,k.transform,f.transform,target);
                Assert.That(Vector3.Distance(f.transform.position,target),Is.LessThan(1e-5));Assert.That(Vector3.Distance(h.transform.position,k.transform.position),Is.EqualTo(a).Within(1e-6));Assert.That(Vector3.Distance(k.transform.position,f.transform.position),Is.EqualTo(b).Within(1e-6));
            }finally{Object.DestroyImmediate(h);}
        }
    }
}
