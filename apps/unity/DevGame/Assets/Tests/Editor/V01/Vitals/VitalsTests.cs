using System;
using System.Linq;
using DevGame.V01.Vitals;
using Newtonsoft.Json;
using NUnit.Framework;

namespace DevGame.V01.Tests
{
    public sealed class VitalsTests
    {
        private static VitalsConfiguration Config(decimal hunger=0,decimal thirst=0,decimal hungerDamage=0,decimal thirstDamage=0,int bleeds=16)
            => new VitalsConfiguration("test-only-candidate3",100,100,100,100,hunger,thirst,5,20,hungerDamage,thirstDamage,bleeds);
        private static VitalsState Injured(VitalsEngine e)=>e.Damage(e.Create(),1,50);
        private static VitalsState Begin(VitalsEngine e,VitalsState s,long sequence=2,long operation=1,bool cancelDamage=false,bool cancelMove=false)
            =>e.BeginTreatment(s,sequence,operation,2000,30,true,cancelDamage,cancelMove);
        [TestCase(true,0)] [TestCase(true,2)] [TestCase(false,0)] [TestCase(false,2)]
        public void UnsupportedTinyRateIsRejectedExplicitly(bool hunger,int damageRate)
        {
            const decimal tiny=1e-28m;
            Assert.Throws<ArgumentOutOfRangeException>(()=>Config(hunger?tiny:0,hunger?0:tiny,hunger?damageRate:0,hunger?0:damageRate));
        }
        [TestCase(true)] [TestCase(false)]
        public void MinimumUnreachableRateIsRetainedWithoutOverflow(bool hunger)
        {
            var e=new VitalsEngine(Config(hunger?0.000001m:0,hunger?0:0.000001m,2,2));
            var s=e.AdvanceTo(e.Create(),1000,0);
            Assert.That(s.Health,Is.EqualTo(100));Assert.That(hunger?s.Hunger:s.Thirst,Is.EqualTo(0.000001m));
        }
        [TestCase(true)] [TestCase(false)]
        public void MinimumRateReachedThresholdAppliesOnlyTimeBeyondThreshold(bool hunger)
        {
            var e=SmallThreshold(hunger,0.000001m);
            var whole=e.AdvanceTo(e.Create(),1400,0);
            var split=e.AdvanceTo(e.AdvanceTo(e.Create(),1000,0),1400,0);
            Assert.That(whole.Health,Is.EqualTo(99.2m));Assert.That(split.Health,Is.EqualTo(99.2m));
        }
        [TestCase(true)] [TestCase(false)]
        public void ZeroRateDoesNotDisableDamageWhenAlreadyAtThreshold(bool hunger)
        {
            var e=new VitalsEngine(Config(hungerDamage:hunger?2:0,thirstDamage:hunger?0:2));
            Assert.That(e.AdvanceTo(e.Create(),1000,0).Health,Is.EqualTo(100));
            var snapshot=e.Create().Capture();if(hunger)snapshot.Hunger=100;else snapshot.Thirst=100;
            Assert.That(e.AdvanceTo(e.Restore(snapshot),1000,0).Health,Is.EqualTo(98));
        }
        [Test] public void ConfigurationRejectsNegativeAndOverflowMagnitude()
        {
            Assert.Throws<ArgumentOutOfRangeException>(()=>Config(-1));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new VitalsConfiguration("bad",decimal.MaxValue,100,100,100,0,0,0,0,0,0));
        }
        [Test] public void DamageAndExertionRejectInvalidInputWithoutMutation()
        {
            var e=new VitalsEngine(Config());var s=e.Create();
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.Damage(s,1,-1));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.Damage(s,1,decimal.MaxValue));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.AdvanceTo(s,1000,1.1m));
            Assert.That(s.Health,Is.EqualTo(100));Assert.That(s.LastSequence,Is.Zero);
        }
        [Test] public void TimeIsExplicitPauseAndRepeatedTargetDoNotProgress()
        {
            var e=new VitalsEngine(Config(1,2));var s=e.AdvanceTo(e.Create(),1000,1);
            Assert.That(s.Stamina,Is.EqualTo(80));Assert.That(s.Hunger,Is.EqualTo(1));Assert.That(s.Thirst,Is.EqualTo(2));
            Assert.That(e.AdvanceTo(s,1000,0),Is.SameAs(s));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.AdvanceTo(s,999,0));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.AdvanceTo(s,long.MaxValue,0));
        }
        [Test] public void RestAndExertionClampStaminaAtBothBounds()
        {
            var e=new VitalsEngine(Config());var s=e.AdvanceTo(e.Create(),10000,1);
            Assert.That(s.Stamina,Is.Zero);s=e.AdvanceTo(s,40000,0);Assert.That(s.Stamina,Is.EqualTo(100));
        }
        [Test] public void HungerAndThirstDamageStartAtExactThreshold()
        {
            var e=new VitalsEngine(Config(10,20,2,4));var s=e.AdvanceTo(e.Create(),10000,0);
            Assert.That(s.Hunger,Is.EqualTo(100));Assert.That(s.Thirst,Is.EqualTo(100));
            Assert.That(s.Health,Is.EqualTo(80));s=e.AdvanceTo(s,11000,0);Assert.That(s.Health,Is.EqualTo(74));
        }
        [Test] public void BleedingSourcesStackExpireAndReplayDoesNotMultiply()
        {
            var e=new VitalsEngine(Config());var s=e.Damage(e.Create(),1,0,2,1000);s=e.Damage(s,2,0,3,2000);
            Assert.That(e.Damage(s,1,0,2,1000),Is.SameAs(s));
            s=e.AdvanceTo(s,3000,0);Assert.That(s.Health,Is.EqualTo(92));Assert.That(s.Capture().Bleeding,Is.Empty);
        }
        [Test] public void BleedLimitFailureIsAtomic()
        {
            var e=new VitalsEngine(Config(bleeds:1));var s=e.Damage(e.Create(),1,10,1,1000);
            Assert.Throws<InvalidOperationException>(()=>e.Damage(s,2,30,1,1000));
            Assert.That(s.Health,Is.EqualTo(90));Assert.That(s.LastSequence,Is.EqualTo(1));
        }
        [Test] public void SequenceGapIsRejectedRatherThanLosingReorderedDamage()
        {
            var e=new VitalsEngine(Config());var s=e.Create();
            Assert.Throws<InvalidOperationException>(()=>e.Damage(s,2,10));s=e.Damage(s,1,10);
            s=e.Damage(s,2,20);Assert.That(s.Health,Is.EqualTo(70));
        }
        [Test] public void TreatmentWaitsForExternalCommitAndEffectIsOnce()
        {
            var e=new VitalsEngine(Config());var s=Begin(e,Injured(e));
            Assert.Throws<InvalidOperationException>(()=>e.ApplyCommittedTreatment(s,3,1));
            s=e.AdvanceTo(s,2000,0);Assert.That(s.Health,Is.EqualTo(50));Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.AwaitingCommit));
            s=e.ApplyCommittedTreatment(s,3,1);Assert.That(s.Health,Is.EqualTo(80));
            Assert.That(e.ApplyCommittedTreatment(s,3,1),Is.SameAs(s));
            s=e.ApplyCommittedTreatment(s,4,1);Assert.That(s.Health,Is.EqualTo(80));
        }
        [Test] public void TreatmentClampsHealthAndBandageStopsRemainingBleeds()
        {
            var e=new VitalsEngine(Config());var s=e.Damage(e.Create(),1,5,1,10000);s=Begin(e,s);
            s=e.AdvanceTo(s,2000,0);s=e.ApplyCommittedTreatment(s,3,1);
            Assert.That(s.Health,Is.EqualTo(100));Assert.That(s.Capture().Bleeding,Is.Empty);
            Assert.That(e.AdvanceTo(s,8000,0).Health,Is.EqualTo(100));
        }
        [Test] public void CancellationAndOldOperationCannotHealOrRestart()
        {
            var e=new VitalsEngine(Config());var s=Begin(e,Injured(e));s=e.CancelTreatment(s,3,1);s=e.AdvanceTo(s,3000,0);
            Assert.Throws<InvalidOperationException>(()=>e.ApplyCommittedTreatment(s,4,1));
            s=e.BeginTreatment(s,4,1,2000,30,true,false,false);
            Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.Cancelled));Assert.That(s.Health,Is.EqualTo(50));
        }
        [TestCase(true,false)] [TestCase(false,true)] public void ConfiguredInterruptionCancels(bool damage,bool move)
        {
            var e=new VitalsEngine(Config());var s=Begin(e,Injured(e),cancelDamage:damage,cancelMove:move);
            s=damage?e.Damage(s,3,1):e.AdvanceTo(s,1000,.2m);
            Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.Cancelled));
        }
        [Test] public void NonInterruptingTreatmentKeepsProgress()
        {
            var e=new VitalsEngine(Config());var s=Begin(e,Injured(e));s=e.Damage(s,3,1);s=e.AdvanceTo(s,2000,1);
            Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.AwaitingCommit));
        }
        [Test] public void DeathInterruptsAndCommitCannotResurrect()
        {
            var e=new VitalsEngine(Config());var s=Begin(e,Injured(e));s=e.Damage(s,3,100);
            Assert.That(s.IsDead,Is.True);Assert.That(s.Stamina,Is.Zero);Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.CancelledByDeath));
            Assert.Throws<InvalidOperationException>(()=>e.ApplyCommittedTreatment(e.AdvanceTo(s,3000,0),4,1));
        }
        [Test] public void DeathWhileBleedingIsStepIndependent()
        {
            var e=new VitalsEngine(Config(1,1));var s=e.Damage(e.Create(),1,80,20,10000);
            var once=e.AdvanceTo(s,10000,0);var split=s;for(int i=1;i<=100;i++)split=e.AdvanceTo(split,i*100,0);
            Assert.That(JsonConvert.SerializeObject(split.Capture()),Is.EqualTo(JsonConvert.SerializeObject(once.Capture())));
        }
        [Test] public void SnapshotRoundtripKeepsHarmProgressAndReplayWatermarks()
        {
            var e=new VitalsEngine(Config());var s=e.Damage(e.Create(),1,20,2,10000);s=Begin(e,s);s=e.AdvanceTo(s,750,0);
            var restored=e.Restore(JsonConvert.DeserializeObject<VitalsSnapshot>(JsonConvert.SerializeObject(s.Capture())));
            Assert.That(restored.Health,Is.EqualTo(78.5m));Assert.That(e.Damage(restored,1,20,2,10000),Is.SameAs(restored));
            restored=e.AdvanceTo(restored,2000,0);Assert.That(restored.TreatmentPhase,Is.EqualTo(TreatmentPhase.AwaitingCommit));Assert.That(restored.Health,Is.EqualTo(76));
        }
        [Test] public void PendingCommitAndCompletedTombstoneSurviveRestore()
        {
            var e=new VitalsEngine(Config());var s=e.AdvanceTo(Begin(e,Injured(e)),2000,0);s=e.Restore(s.Capture());
            s=e.ApplyCommittedTreatment(s,3,1);s=e.Restore(s.Capture());s=e.ApplyCommittedTreatment(s,4,1);Assert.That(s.Health,Is.EqualTo(80));
        }
        [Test] public void SnapshotAndRestoreDoNotShareMutableArraysOrTreatment()
        {
            var e=new VitalsEngine(Config());var s=Begin(e,e.Damage(e.Create(),1,10,1,10000));var snapshot=s.Capture();var restored=e.Restore(snapshot);
            snapshot.Bleeding[0].DamagePerSecond=100;snapshot.Treatment.HealAmount=100;
            Assert.That(restored.Capture().Bleeding[0].DamagePerSecond,Is.EqualTo(1));Assert.That(s.Capture().Treatment.HealAmount,Is.EqualTo(30));
        }
        [Test] public void SnapshotRejectsVersionConfigCountersAndMalformedEffects()
        {
            var e=new VitalsEngine(Config());var s=e.Create().Capture();s.Version=1;Assert.Throws<ArgumentException>(()=>e.Restore(s));
            s=e.Create().Capture();s.ConfigurationId="other";Assert.Throws<ArgumentException>(()=>e.Restore(s));
            s=e.Create().Capture();s.Health=101;Assert.Throws<ArgumentOutOfRangeException>(()=>e.Restore(s));
            s=e.Create().Capture();s.LastSequence=-1;Assert.Throws<ArgumentException>(()=>e.Restore(s));
            s=e.Damage(e.Create(),1,0,1,1000).Capture();s.Bleeding[0].ExpiresAtMs=0;Assert.Throws<ArgumentException>(()=>e.Restore(s));
        }
        [Test] public void SupportedFractionalRatesDifferentTickSizesAgreeExactly()
        {
            var e=new VitalsEngine(Config(7,11,1.3m,.8m));var s=e.Damage(e.Create(),1,0,.4m,8000);
            var once=e.AdvanceTo(s,18000,.3m);var split=s;for(int i=1;i<=180;i++)split=e.AdvanceTo(split,i*100,.3m);
            Assert.That(split.Health,Is.EqualTo(once.Health));
            Assert.That(split.Hunger,Is.EqualTo(once.Hunger));Assert.That(split.Thirst,Is.EqualTo(once.Thirst));Assert.That(split.Stamina,Is.EqualTo(once.Stamina));
        }
        [Test] public void HugeTimeAtStartOfTreatmentCannotOverflowOrChangeState()
        {
            var e=new VitalsEngine(Config());var snapshot=e.Create().Capture();snapshot.TimeMs=long.MaxValue-1;var s=e.Restore(snapshot);
            Assert.Throws<OverflowException>(()=>e.BeginTreatment(s,1,1,2000,20,true,false,false));Assert.That(s.LastSequence,Is.Zero);
        }
        [Test] public void CommittedNutritionCannotUnderflowOrRepeat()
        {
            var e=new VitalsEngine(Config(10,10));var s=e.AdvanceTo(e.Create(),5000,0);s=e.ApplyCommittedNutrition(s,1,100,20);
            Assert.That(s.Hunger,Is.Zero);Assert.That(s.Thirst,Is.EqualTo(30));Assert.That(e.ApplyCommittedNutrition(s,1,100,20),Is.SameAs(s));
        }
        [Test] public void SupersededOperationCommitDoesNotTouchNewTreatment()
        {
            var e=new VitalsEngine(Config());var s=e.CancelTreatment(Begin(e,Injured(e)),3,1);s=Begin(e,s,4,2);s=e.ApplyCommittedTreatment(s,5,1);
            Assert.That(s.Health,Is.EqualTo(50));Assert.That(s.Capture().Treatment.OperationId,Is.EqualTo(2));Assert.That(s.TreatmentPhase,Is.EqualTo(TreatmentPhase.Running));
        }
        private static VitalsEngine SmallThreshold(bool hunger,decimal rate)
            =>new VitalsEngine(new VitalsConfiguration("minimum-threshold",100,100,hunger?0.000001m:100,hunger?100:0.000001m,
                hunger?rate:0,hunger?0:rate,0,0,hunger?2:0,hunger?0:2));
        private static string Json(VitalsState state)=>JsonConvert.SerializeObject(state.Capture());
        private static void Equivalent(VitalsState actual,VitalsState expected)
        {
            // Сравниваем decimal как числа: JSON может сохранить разные завершающие нули.
            Assert.That(actual.Health,Is.EqualTo(expected.Health));Assert.That(actual.Stamina,Is.EqualTo(expected.Stamina));
            Assert.That(actual.Hunger,Is.EqualTo(expected.Hunger));Assert.That(actual.Thirst,Is.EqualTo(expected.Thirst));
            var a=actual.Capture();var b=expected.Capture();
            a.Health=b.Health;a.Stamina=b.Stamina;a.Hunger=b.Hunger;a.Thirst=b.Thirst;
            Assert.That(JsonConvert.SerializeObject(a),Is.EqualTo(JsonConvert.SerializeObject(b)));
        }

        [TestCase(true)] [TestCase(false)]
        public void MinimumAccumulationAndThresholdAreIndependentOfStepSize(bool hunger)
        {
            foreach(var e in new[]{new VitalsEngine(Config(0.000001m,0.000001m)),SmallThreshold(hunger,0.000001m)})
            {
                var whole=e.AdvanceTo(e.Create(),2000,0);var quarters=e.Create();var millis=e.Create();
                for(int i=1;i<=4;i++)quarters=e.AdvanceTo(quarters,i*500,0);
                for(int i=1;i<=2000;i++)millis=e.AdvanceTo(millis,i,0);
                Equivalent(quarters,whole);Equivalent(millis,whole);
            }
        }
        [TestCase(true)] [TestCase(false)]
        public void FractionalCrossingUsesFirstSufficientMillisecond(bool hunger)
        {
            var e=SmallThreshold(hunger,0.000003m);
            Assert.That(e.AdvanceTo(e.Create(),333,0).Health,Is.EqualTo(100));
            Assert.That(e.AdvanceTo(e.Create(),334,0).Health,Is.EqualTo(100));
            Assert.That(e.AdvanceTo(e.Create(),335,0).Health,Is.EqualTo(99.998m));
            var whole=e.AdvanceTo(e.Create(),400,0);
            var split=e.AdvanceTo(e.AdvanceTo(e.Create(),100,0),400,0);
            Assert.That(whole.Health,Is.EqualTo(99.868m));Equivalent(split,whole);
        }
        [Test] public void ConfigurationIdentityBindsNumericContractAndParameters()
        {
            var c=Config();Assert.That(c.Id,Does.StartWith("vitals-v2/"));
            Assert.That(Config().Id,Is.EqualTo(c.Id));Assert.That(Config(0.000001m).Id,Is.Not.EqualTo(c.Id));
            Assert.That(new VitalsConfiguration("same",1.0000000m,1,1,1,0,0,0,0,0,0).Id,
                Is.EqualTo(new VitalsConfiguration("same",1,1,1,1,0,0,0,0,0,0).Id));
            Assert.Throws<ArgumentOutOfRangeException>(()=>Config(0.0000001m));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new VitalsConfiguration("bad",0.0000001m,1,1,1,0,0,0,0,0,0));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new VitalsConfiguration("bad",0,1,1,1,0,0,0,0,0,0));
        }
        [Test] public void UnsupportedEventAndRestorePrecisionNeverMutatesState()
        {
            var e=new VitalsEngine(Config());var state=e.Create();string before=Json(state);
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.Damage(state,1,0.0000001m));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.Damage(state,1,0,0.0000001m,1000));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.BeginTreatment(state,1,1,1000,0.0000001m,false,false,false));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.ApplyCommittedNutrition(state,1,0.0000001m,0));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.ApplyCommittedNutrition(state,1,0,0.0000001m));
            Assert.Throws<ArgumentOutOfRangeException>(()=>e.AdvanceTo(state,1000,0.0000001m));
            var replay=e.Damage(state,1,0);Assert.Throws<ArgumentOutOfRangeException>(()=>e.Damage(replay,1,0.0000001m));
            foreach(string field in new[]{"Health","Hunger","Thirst","Stamina"})
            {
                var snapshot=state.Capture();typeof(VitalsSnapshot).GetField(field).SetValue(snapshot,field=="Stamina"?1e-16m:1e-10m);
                string original=JsonConvert.SerializeObject(snapshot);
                Assert.Throws<ArgumentOutOfRangeException>(()=>e.Restore(snapshot));
                Assert.That(JsonConvert.SerializeObject(snapshot),Is.EqualTo(original));
            }
            Assert.That(Json(state),Is.EqualTo(before));
        }
        [Test] public void MinimumStaminaDrainSurvivesRestorePartitionAndChangingLoad()
        {
            var e=new VitalsEngine(new VitalsConfiguration("stamina-min",1,1,1,1,0,0,0.000001m,0.000001m,0,0));
            var first=e.AdvanceTo(e.Create(),1,0.000001m);
            Assert.That(first.Stamina,Is.EqualTo(0.999999999999999m));
            var whole=e.AdvanceTo(e.Create(),2000,0.000001m);var split=e.Create();
            for(int i=1;i<=2000;i++)split=e.Restore(e.AdvanceTo(split,i,0.000001m).Capture());
            Assert.That(whole.Stamina,Is.EqualTo(0.999999999998m));Equivalent(split,whole);
            split=e.AdvanceTo(split,2001,0.000002m);Assert.That(split.Stamina,Is.EqualTo(0.999999999997998m));
            split=e.AdvanceTo(split,2002,0);Assert.That(split.Stamina,Is.EqualTo(1));
            var fractional=e.Restore(JsonConvert.DeserializeObject<VitalsSnapshot>(Json(first)));
            Assert.That(Json(fractional),Is.EqualTo(Json(first)));Assert.That(fractional.Capture().Version,Is.EqualTo(2));
        }
        [Test] public void NutritionRetainsNanounitsAndOnlyRestartsThresholdAfterRelief()
        {
            var e=new VitalsEngine(Config(0.000001m,0.000001m));var s=e.AdvanceTo(e.Create(),1500,0);
            s=e.ApplyCommittedNutrition(s,1,0.000001m,0.000001m);
            Assert.That(s.Hunger,Is.EqualTo(0.0000005m));Assert.That(s.Thirst,Is.EqualTo(0.0000005m));
            Assert.That(e.ApplyCommittedNutrition(s,1,0.000001m,0.000001m),Is.SameAs(s));
            var threshold=SmallThreshold(true,0.000003m);var before=threshold.AdvanceTo(threshold.Create(),333,0);
            before=threshold.ApplyCommittedNutrition(before,1,0.000001m,0);
            Assert.That(threshold.AdvanceTo(before,667,0).Health,Is.EqualTo(100));
            var after=threshold.AdvanceTo(threshold.Create(),335,0);after=threshold.ApplyCommittedNutrition(after,1,0.000001m,0);
            Assert.That(threshold.AdvanceTo(after,669,0).Health,Is.EqualTo(99.998m));
        }
        [Test] public void JsonV2PreservesAllResourceFractions()
        {
            var e=new VitalsEngine(Config());var snapshot=e.Create().Capture();
            snapshot.Health=99.000000001m;snapshot.Hunger=0.000000001m;snapshot.Thirst=0.000000009m;snapshot.Stamina=99.000000000000001m;
            var state=e.Restore(snapshot);Assert.That(Json(e.Restore(JsonConvert.DeserializeObject<VitalsSnapshot>(Json(state)))),Is.EqualTo(Json(state)));
        }
        [TestCase(false)] [TestCase(true)]
        public void ExplicitV1MigrationKeepsEffectsTreatmentAndWatermarksWithoutAliasing(bool completed)
        {
            var e=new VitalsEngine(Config());var state=e.AdvanceTo(Begin(e,e.Damage(e.Create(),1,20,1,10000)),2000,0);
            if(completed)state=e.ApplyCommittedTreatment(state,3,1);
            var legacy=state.Capture();legacy.Version=1;legacy.ConfigurationId="approved-legacy-v1";
            string original=JsonConvert.SerializeObject(legacy);
            Assert.Throws<ArgumentException>(()=>e.Restore(legacy));
            var migrated=e.MigrateV1(legacy,"approved-legacy-v1");
            Assert.That(Json(migrated),Is.EqualTo(Json(state)));Assert.That(JsonConvert.SerializeObject(legacy),Is.EqualTo(original));
            legacy.Treatment.HealAmount=0;
            Assert.That(migrated.Capture().Treatment.HealAmount,Is.EqualTo(30));
            Assert.That(e.Damage(migrated,1,20,1,10000),Is.SameAs(migrated));
        }
        [Test] public void V1MigrationRejectsUnmappedUnrepresentableOrMalformedWithoutDataLoss()
        {
            var e=new VitalsEngine(Config());var legacy=Begin(e,e.Damage(e.Create(),1,20,1,10000)).Capture();
            legacy.Version=1;legacy.ConfigurationId="old";
            Assert.Throws<ArgumentException>(()=>e.MigrateV1(legacy,"other"));
            Assert.Throws<ArgumentException>(()=>e.MigrateV1(legacy,null));
            foreach(string field in new[]{"Health","Stamina","Hunger","Thirst","Bleeding","Treatment","LastSequence"})
            {
                var bad=JsonConvert.DeserializeObject<VitalsSnapshot>(JsonConvert.SerializeObject(legacy));
                if(field=="Bleeding")bad.Bleeding[0].DamagePerSecond=0.0000001m;
                else if(field=="Treatment")bad.Treatment.HealAmount=0.0000001m;
                else if(field=="LastSequence")bad.LastSequence=0;
                else typeof(VitalsSnapshot).GetField(field).SetValue(bad,field=="Stamina"?1e-16m:1e-10m);
                string original=JsonConvert.SerializeObject(bad);
                var error=Assert.Throws<ArgumentException>(()=>e.MigrateV1(bad,"old"));
                Assert.That(error.Message,Does.Contain("VITALS_MIGRATION_REQUIRED"));
                Assert.That(JsonConvert.SerializeObject(bad),Is.EqualTo(original));
            }
        }
        [Test] public void MaximumRatesIntervalAnd64BleedsAreBoundedWithoutOverflow()
        {
            var e=new VitalsEngine(new VitalsConfiguration("upper",1000000,1000000,1000000,1000000,1000000,1000000,1000000,1000000,1000000,1000000,64));
            var s=e.Create();for(int i=1;i<=64;i++)s=e.Damage(s,i,0,1000000,86400000);
            var whole=e.AdvanceTo(s,86400000,0.999999m);var split=e.AdvanceTo(e.AdvanceTo(s,1,0.999999m),86400000,0.999999m);
            Assert.That(whole.Health,Is.Zero);Assert.That(whole.Stamina,Is.Zero);Assert.That(whole.Hunger,Is.EqualTo(1000000));
            Assert.That(whole.Thirst,Is.EqualTo(1000000));Assert.That(whole.Capture().Bleeding,Is.Empty);
            Equivalent(split,whole);
            var low=new VitalsEngine(new VitalsConfiguration("sum",1000000,1000000,1000000,1000000,0,0,0,0,0,0,64));
            s=low.Create();for(int i=1;i<=64;i++)s=low.Damage(s,i,0,0.000001m,86400000);
            Assert.That(low.AdvanceTo(s,86400000,0).Health,Is.EqualTo(999994.4704m));
        }

        [Test] public void ActualFrozenV1JsonMigratesWithoutLosingPendingCommitOrBleeding()
        {
            // Фикстура получена old domain candidate2; происхождение: candidate3/legacy-fixture/.
            const string legacyJson="{\"Version\":1,\"ConfigurationId\":\"approved-legacy-v1\",\"TimeMs\":2000,\"LastSequence\":2,\"LastTreatmentId\":1,\"Health\":78,\"Stamina\":100,\"Hunger\":0,\"Thirst\":0,\"Bleeding\":[{\"SourceSequence\":1,\"ExpiresAtMs\":10000,\"DamagePerSecond\":1}],\"Treatment\":{\"OperationId\":1,\"ReadyAtMs\":2000,\"Phase\":2,\"HealAmount\":30,\"StopBleeding\":true,\"CancelOnDamage\":false,\"CancelOnExertion\":false}}";
            var legacy=JsonConvert.DeserializeObject<VitalsSnapshot>(legacyJson);var e=new VitalsEngine(Config());
            var restored=e.MigrateV1(legacy,"approved-legacy-v1");
            Assert.That(restored.Health,Is.EqualTo(78));Assert.That(restored.TimeMs,Is.EqualTo(2000));
            Assert.That(restored.LastSequence,Is.EqualTo(2));Assert.That(restored.TreatmentPhase,Is.EqualTo(TreatmentPhase.AwaitingCommit));
            Assert.That(restored.Capture().Bleeding.Single().ExpiresAtMs,Is.EqualTo(10000));
            var committed=e.ApplyCommittedTreatment(restored,3,1);
            Assert.That(committed.Health,Is.EqualTo(100));Assert.That(committed.Capture().Bleeding,Is.Empty);
            Assert.That(e.ApplyCommittedTreatment(committed,3,1),Is.SameAs(committed));
            Assert.That(legacy.Version,Is.EqualTo(1));Assert.That(legacy.Health,Is.EqualTo(78));
        }

    }
}
