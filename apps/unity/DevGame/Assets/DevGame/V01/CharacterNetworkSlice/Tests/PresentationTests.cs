using DevGame.V01.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
namespace DevGame.V01.PresentationTests
{
 public sealed class CoverageTests
 {
  [TestCase(0,1,PresentationMode.Idle)] [TestCase(.645f,1,PresentationMode.Unsupported)] [TestCase(3.5f,1,PresentationMode.ForwardJog)] [TestCase(3.15f,1,PresentationMode.ForwardJog)] [TestCase(3.85f,1,PresentationMode.ForwardJog)] [TestCase(3.14f,1,PresentationMode.Unsupported)] [TestCase(3.86f,1,PresentationMode.Unsupported)] [TestCase(3.5f,0,PresentationMode.Unsupported)] [TestCase(4.5f,1,PresentationMode.Unsupported)] [TestCase(6,1,PresentationMode.ForwardRun)] [TestCase(5.4f,1,PresentationMode.ForwardRun)] [TestCase(6.6f,1,PresentationMode.ForwardRun)] [TestCase(6.7f,1,PresentationMode.Unsupported)] [TestCase(6,-1,PresentationMode.Unsupported)] [TestCase(6,0,PresentationMode.Unsupported)]
  public void DeclaredCoverage(float speed,float dot,PresentationMode expected)=>Assert.That(PresentationCoverage.Classify(speed,dot,true),Is.EqualTo(expected));
  [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(-1f)]
  public void InvalidSpeedIsUnsupported(float speed)=>Assert.That(PresentationCoverage.Classify(speed,1,true),Is.EqualTo(PresentationMode.Unsupported));
  [Test] public void ProfileCoverageCanBeNarrowed()=>Assert.That(PresentationCoverage.Classify(3.5f,1,true,3.6f,3.8f),Is.EqualTo(PresentationMode.Unsupported));
  [Test] public void PersistentModeDoesNotRestartTransition()
  {
   var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/DevGame/V01/CharacterNetworkSlice/Locomotion.controller");
   Assert.That(controller,Is.Not.Null);
   foreach(var child in controller.layers[0].stateMachine.states)foreach(var transition in child.state.transitions)
    Assert.That(transition.interruptionSource,Is.EqualTo(TransitionInterruptionSource.None),"Стабильный Mode не должен заново запускать свой переход из source state каждый кадр");
  }
  [Test] public void RoleGates(){Assert.That(PresentationCoverage.Classify(0,1,false),Is.EqualTo(PresentationMode.Hidden));Assert.That(PresentationCoverage.CanRender(true,true,true,false,false),Is.False);Assert.That(PresentationCoverage.CanRender(true,true,false,true,false),Is.False);Assert.That(PresentationCoverage.CanRender(true,false,false,false,true),Is.False);Assert.That(PresentationCoverage.CanRender(false,true,false,false,false),Is.False);Assert.That(PresentationCoverage.CanRender(true,true,false,false,false),Is.True);}
 }
}
