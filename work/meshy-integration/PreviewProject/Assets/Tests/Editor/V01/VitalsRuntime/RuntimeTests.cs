using System;
using DevGame.V01.Runtime.Vitals;
using DevGame.V01.Vitals;
using NUnit.Framework;

namespace DevGame.V01.Runtime.Tests
{
    public sealed class RuntimeTests
    {
        private static VitalsConfiguration Config()=>new VitalsConfiguration("runtime-tests",100,10,100,100,1,2,5,10,2,2);
        private static CharacterVitalsRuntime Create()=>new CharacterVitalsRuntime(Config(),new VitalsRuntimeCapture {Snapshot=new VitalsEngine(Config()).Create().Capture()});
        [Test] public void FractionalFixedStepsCarryAcrossCaptureInsteadOfLosingMilliseconds()
        {
            var runtime=Create();for(int i=0;i<60;i++)runtime.Step(1m/60m,false,false);
            Assert.That(runtime.State.TimeMs,Is.EqualTo(1000));
            var half=Create();half.Step(.0165m,false,false);Assert.That(half.Capture().FractionalMilliseconds,Is.EqualTo(.5m));
            var restored=new CharacterVitalsRuntime(Config(),half.Capture());restored.Step(.0165m,false,false);
            Assert.That(restored.State.TimeMs,Is.EqualTo(33));Assert.That(restored.State.Hunger,Is.EqualTo(.033m));
        }
        [Test] public void ExhaustionForcesWalkAndRestRestoresSprint()
        {
            var runtime=Create();Assert.That(runtime.Step(1,true,true),Is.True);Assert.That(runtime.State.Stamina,Is.Zero);
            Assert.That(runtime.Step(.02m,true,true),Is.False);Assert.That(runtime.State.Stamina,Is.EqualTo(.1m));
            runtime.Step(1,false,false);Assert.That(runtime.Step(.02m,true,true),Is.True);
        }
        [Test] public void SuspendStopsTimeRecoveryAndCommandsWithoutCatchup()
        {
            var runtime=Create();runtime.Step(.1m,true,true);runtime.Suspend();var before=runtime.Capture();
            Assert.That(runtime.Step(1,false,false),Is.False);Assert.That(runtime.State.TimeMs,Is.EqualTo(before.Snapshot.TimeMs));
            Assert.That(runtime.State.Stamina,Is.EqualTo(before.Snapshot.Stamina));Assert.Throws<InvalidOperationException>(()=>runtime.Damage(1));
            runtime.Resume();runtime.Step(.02m,false,false);Assert.That(runtime.State.TimeMs,Is.EqualTo(120));
        }
        [Test] public void CaptureRestoresBleedingPendingTreatmentCountersAndNoFreeHeal()
        {
            var runtime=Create();runtime.Damage(20,1,10000);runtime.BeginTreatment(1,500,10,true,false,true);runtime.Step(.5m,false,false);
            var capture=runtime.Capture();var restored=new CharacterVitalsRuntime(Config(),capture);
            Assert.That(restored.State.Health,Is.EqualTo(79.5m));Assert.That(restored.State.TreatmentPhase,Is.EqualTo(TreatmentPhase.AwaitingCommit));
            Assert.That(restored.State.LastSequence,Is.EqualTo(2));restored.Step(.5m,false,false);Assert.That(restored.State.Health,Is.EqualTo(79));
            restored.CancelTreatment(1);Assert.That(restored.State.TreatmentPhase,Is.EqualTo(TreatmentPhase.Cancelled));
            capture.Snapshot.Health=100;Assert.That(restored.State.Health,Is.EqualTo(79));
        }
        [Test] public void SprintCancelsConfiguredActionAndDeathOccursOnce()
        {
            var runtime=Create();runtime.Damage(10);runtime.BeginTreatment(1,1000,10,true,false,true);runtime.Step(.02m,true,true);
            Assert.That(runtime.State.TreatmentPhase,Is.EqualTo(TreatmentPhase.Cancelled));runtime.Damage(100);runtime.Damage(0);runtime.Step(1,false,false);
            Assert.That(runtime.DeathTransitions,Is.EqualTo(1));Assert.That(runtime.State.Stamina,Is.Zero);
            var restored=new CharacterVitalsRuntime(Config(),runtime.Capture());restored.Damage(0);Assert.That(restored.DeathTransitions,Is.Zero);
        }
        [Test] public void InvalidCaptureOrStepIsRejectedBeforeProgress()
        {
            var runtime=Create();Assert.Throws<ArgumentOutOfRangeException>(()=>runtime.Step(2,true,true));Assert.That(runtime.State.TimeMs,Is.Zero);
            var capture=runtime.Capture();capture.FractionalMilliseconds=1;Assert.Throws<ArgumentOutOfRangeException>(()=>new CharacterVitalsRuntime(Config(),capture));
            Assert.Throws<ArgumentException>(()=>new CharacterVitalsRuntime(Config(),null));
        }
    }
}
