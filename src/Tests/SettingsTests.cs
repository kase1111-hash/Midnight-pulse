// Nightflow - Settings Tests
// What the settings screen promises: shake, vibration, sensitivity, quality
// levels and the driving hints

using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Input;
using Nightflow.Rendering;
using Nightflow.Save;
using Nightflow.Systems;
using Nightflow.UI;
using JsonUtility = UnityEngine.JsonUtility;

namespace Nightflow.Tests
{
    [TestFixture]
    public class SettingsTests
    {
        private const float Dt = 1f / 60f;

        #region Camera Shake

        [Test]
        public void Shake_EveryHitIsFelt_HarderOnesMore()
        {
            float touch = ImpactShake.Strength(1f, 0.1f);
            float cone = ImpactShake.Strength(30f, 0.2f);
            float barrier = ImpactShake.Strength(35f, 0.9f);

            Assert.Greater(touch, 0.2f);
            Assert.Greater(cone, touch);
            Assert.Greater(barrier, cone);
            Assert.AreEqual(1f, ImpactShake.Strength(100f, 1f), 1e-5f);
        }

        [Test]
        public void Shake_BadNumbers_StillATouch()
        {
            Assert.AreEqual(ImpactShake.Strength(0f, 0f), ImpactShake.Strength(-10f, -1f), 1e-6f);
        }

        [Test]
        public void Shake_FadesToNothing()
        {
            Assert.AreEqual(1f, ImpactShake.Envelope(ImpactShake.Duration, ImpactShake.Duration), 1e-5f);
            Assert.AreEqual(0f, ImpactShake.Envelope(0f, ImpactShake.Duration), 1e-5f);
            Assert.AreEqual(0f, ImpactShake.Envelope(0f, 0f), 1e-5f);
        }

        [Test]
        public void Shake_StaysWithinItsReach()
        {
            for (float t = 0f; t < 10f; t += 0.01f)
                Assert.LessOrEqual(math.cmax(math.abs(ImpactShake.Wave(t))), 1f);
        }

        #endregion

        #region Vibration

        [Test]
        public void Rumble_HitIsStrongThenFades()
        {
            var rumble = new Rumble();
            rumble.Hit(0.8f);
            rumble.Step(0f, false, 1f, Dt);
            Assert.AreEqual(0.8f, rumble.Strong, 0.01f);
            Assert.Greater(rumble.Weak, 0.4f);

            for (float t = 0f; t < 0.3f; t += Dt)
                rumble.Step(0f, false, 1f, Dt);
            Assert.AreEqual(0f, rumble.Strong);
            Assert.AreEqual(0f, rumble.Weak);
        }

        [Test]
        public void Rumble_WeakHitDoesNotCutTheCrashShort()
        {
            var rumble = new Rumble();
            rumble.Crash();
            rumble.Step(0f, false, 1f, Dt);
            rumble.Hit(0.3f);
            rumble.Step(0f, false, 1f, Dt);
            Assert.Greater(rumble.Strong, 0.9f);
        }

        [Test]
        public void Rumble_TyresBuzzOnlyNearTheirLimit()
        {
            var rumble = new Rumble();
            rumble.Step(0.7f, false, 1f, Dt);
            Assert.AreEqual(0f, rumble.Weak);

            rumble.Step(1f, false, 1f, Dt);
            float atTheLimit = rumble.Weak;
            Assert.Greater(atTheLimit, 0f);

            rumble.Step(2f, false, 1f, Dt);
            Assert.Greater(rumble.Weak, atTheLimit);
        }

        [Test]
        public void Rumble_IntensityScalesBothMotors()
        {
            var rumble = new Rumble();
            rumble.Hit(1f);
            rumble.Step(2f, true, 0f, Dt);
            Assert.AreEqual(0f, rumble.Strong);
            Assert.AreEqual(0f, rumble.Weak);

            rumble.Hit(1f);
            rumble.Step(0f, false, 0.5f, Dt);
            Assert.AreEqual(0.5f, rumble.Strong, 0.01f);
        }

        [Test]
        public void Rumble_StopIsImmediate()
        {
            var rumble = new Rumble();
            rumble.Crash();
            rumble.Stop();
            rumble.Step(0f, false, 1f, Dt);
            Assert.AreEqual(0f, rumble.Strong);
        }

        #endregion

        #region Steering Sensitivity

        [TestCase(1f, 1f)]
        [TestCase(1.5f, 1f)]
        [TestCase(2f, 1f)]
        [TestCase(0.5f, 0.5f)]
        public void Steer_KeyAtFullLock_ReachesFullLockOrLess(float sensitivity, float expected)
        {
            Assert.AreEqual(expected, InputSystem.ShapeSteer(1f, 0.1f, 1.5f, sensitivity), 1e-5f);
            Assert.AreEqual(-expected, InputSystem.ShapeSteer(-1f, 0.1f, 1.5f, sensitivity), 1e-5f);
        }

        [Test]
        public void Steer_InsideTheDeadzone_Nothing()
        {
            Assert.AreEqual(0f, InputSystem.ShapeSteer(0.09f, 0.1f, 1.5f, 2f));
        }

        [TestCase(0f, 0f)]      // never set
        [TestCase(0.5f, 0f)]
        [TestCase(1f, 0f)]
        [TestCase(1.5f, 0.5f)]
        [TestCase(2f, 1f)]
        public void SteerQuickness_BeginsAboveOne(float sensitivity, float expected)
        {
            Assert.AreEqual(expected, VehicleDynamics.SteerQuickness(sensitivity), 1e-5f);
        }

        [TestCase(0.5f)]
        [TestCase(0.7f)]
        [TestCase(1f)]
        [TestCase(2f)]
        public void LaneChange_CanBeTakenBackAtEverySensitivity(float sensitivity)
        {
            float full = InputSystem.ShapeSteer(1f, 0.1f, 1.5f, sensitivity);
            Assert.Greater(full, VehicleDynamics.LaneChangeSteerThreshold);
            Assert.Greater(full, VehicleDynamics.AbortThreshold(sensitivity) + 0.1f);
            Assert.AreEqual(VehicleDynamics.AbortSteerThreshold, VehicleDynamics.AbortThreshold(0f), "0 means never set");
        }

        [Test]
        public void LaneChange_QuickSteeringShortensItWhereTheTyresAllow()
        {
            Assert.AreEqual(HazardPlacement.LaneChangeDuration(60f), HazardPlacement.LaneChangeDuration(60f, 0f), 1e-6f);
            Assert.AreEqual(HazardPlacement.LaneChangeDuration(60f) * 0.85f, HazardPlacement.LaneChangeDuration(60f, 1f), 1e-5f);

            // The shortest one stays, and at top speed there is nothing to gain
            Assert.AreEqual(HazardPlacement.LaneChangeMinDuration, HazardPlacement.LaneChangeDuration(25f, 1f), 1e-6f);
            Assert.AreEqual(HazardPlacement.LaneChangeDuration(95f), HazardPlacement.LaneChangeDuration(95f, 1f), 1e-6f);
        }

        #endregion

        #region Quality Levels

        [Test]
        public void Quality_EveryLevelCostsMoreThanTheOneBelow()
        {
            for (int level = 1; level < GraphicsQuality.LevelCount; level++)
            {
                QualityPreset lower = GraphicsQuality.Of(level - 1), higher = GraphicsQuality.Of(level);
                Assert.Greater(higher.RenderScale, lower.RenderScale);
                Assert.GreaterOrEqual(higher.Msaa, lower.Msaa);
                Assert.Greater(higher.BlurSamples, lower.BlurSamples);
            }
        }

        [Test]
        public void Quality_HighIsTheNativeResolution()
        {
            Assert.AreEqual(1f, GraphicsQuality.Of(GraphicsQuality.DefaultLevel).RenderScale);
        }

        [Test]
        public void Quality_LevelsOutsideTheRange_AreClamped()
        {
            Assert.AreEqual(GraphicsQuality.Of(0).RenderScale, GraphicsQuality.Of(-3).RenderScale);
            Assert.AreEqual(GraphicsQuality.Of(3).RenderScale, GraphicsQuality.Of(9).RenderScale);
        }

        [Test]
        public void Quality_ProjectLevels_AreAlwaysOnesThatExist()
        {
            Assert.AreEqual(0, GraphicsQuality.ProjectLevel(3, 1));
            Assert.AreEqual(0, GraphicsQuality.ProjectLevel(3, 0));
            Assert.AreEqual(5, GraphicsQuality.ProjectLevel(3, 6));
            Assert.AreEqual(0, GraphicsQuality.ProjectLevel(0, 6));
            Assert.AreEqual(2, GraphicsQuality.ProjectLevel(2, 4));
        }

        #endregion

        #region Driving Hints

        private static TutorialInput Driving(float speed = 25f) => new TutorialInput { Driving = true, Speed = speed };

        private static void Run(TutorialGuide guide, TutorialInput input, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt)
                guide.Step(input, Dt);
        }

        [Test]
        public void Hints_StartWithTheLaneChange_AfterAMoment()
        {
            var guide = new TutorialGuide();
            Run(guide, Driving(), 1f);
            Assert.AreEqual(TutorialHint.None, guide.Current);
            Run(guide, Driving(), 1f);
            Assert.AreEqual(TutorialHint.ChangeLane, guide.Current);
        }

        [Test]
        public void Hints_FollowedOne_SaysSoThenMakesWay()
        {
            var guide = new TutorialGuide();
            Run(guide, Driving(), 2f);

            var input = Driving();
            input.ChangingLanes = true;
            Assert.IsTrue(guide.Step(input, Dt));
            Assert.IsTrue(guide.Knows(TutorialHint.ChangeLane));
            Assert.IsTrue(guide.Done);
            Assert.AreEqual(TutorialHint.ChangeLane, guide.Current);

            Run(guide, Driving(), 1.2f);
            Assert.AreEqual(TutorialHint.None, guide.Current);
            Run(guide, Driving(), 3f);
            Assert.AreEqual(TutorialHint.Accelerate, guide.Current);
            Assert.IsFalse(guide.Done);
        }

        [Test]
        public void Hints_WhatThePlayerDoesAnyway_IsNeverShown()
        {
            var guide = new TutorialGuide();
            var input = Driving();
            input.Throttle = 1f;
            input.ChangingLanes = true;
            Run(guide, input, 1.6f);
            Assert.IsTrue(guide.Knows(TutorialHint.Accelerate));
            Run(guide, Driving(), 5f);
            Assert.AreEqual(TutorialHint.ClosePass, guide.Current);
        }

        [Test]
        public void Hints_IgnoredOne_ComesBackAfterTheOthers()
        {
            var guide = new TutorialGuide();
            var seen = new System.Collections.Generic.List<TutorialHint>();
            for (float t = 0f; t < 100f; t += Dt)
            {
                guide.Step(Driving(), Dt);
                if (guide.Current != TutorialHint.None && (seen.Count == 0 || seen[seen.Count - 1] != guide.Current))
                    seen.Add(guide.Current);
            }

            CollectionAssert.AreEqual(new[]
            {
                TutorialHint.ChangeLane, TutorialHint.Accelerate, TutorialHint.ClosePass,
                TutorialHint.Brake, TutorialHint.Drift, TutorialHint.ChangeLane, TutorialHint.Accelerate
            }, seen);
            Assert.AreEqual(0, guide.Learned);
        }

        [Test]
        public void Hints_NobodyIsToldMoreThanThreeTimes()
        {
            var guide = new TutorialGuide();
            Run(guide, Driving(), 5f * 3f * 16f);
            Assert.AreEqual(TutorialGuide.AllLearned & ~(1 << (int)TutorialHint.Siren), guide.Learned);
            Run(guide, Driving(), 30f);
            Assert.AreEqual(TutorialHint.None, guide.Current);
        }

        [Test]
        public void Hints_ShowingsCutShortCount_AcrossVisits()
        {
            // Regression: a player who crashes, pauses or leaves before the
            // hint's time is up got the same ones on every visit
            int learned = 0, showings = 0, shown = 0;
            for (int visit = 0; visit < 10; visit++)
            {
                var guide = new TutorialGuide(learned, showings);
                bool saved = false;
                for (float t = 0f; t < 6f; t += Dt)
                    saved |= guide.Step(Driving(), Dt);
                if (guide.Current == TutorialHint.ChangeLane) shown++;
                if (visit == 0) Assert.IsTrue(saved, "nothing to save after a hint was read");
                learned = guide.Learned;
                showings = guide.Showings;
            }

            Assert.AreEqual(3, shown);
        }

        [Test]
        public void Hints_GoneBeforeTheyCanBeRead_DoNotCount()
        {
            var guide = new TutorialGuide();
            for (int i = 0; i < 5; i++)
            {
                Run(guide, Driving(), 2.5f);
                Assert.AreEqual(TutorialHint.ChangeLane, guide.Current);
                guide.Step(new TutorialInput(), Dt);
                guide.Restart(guide.Learned, guide.Showings);
            }

            Assert.AreEqual(0, guide.Showings);
        }

        [Test]
        public void Hints_ShortSiren_TakesItsHintWithIt()
        {
            var guide = new TutorialGuide();
            var siren = Driving();
            siren.Siren = true;
            Run(guide, siren, 0.5f);
            Assert.AreEqual(TutorialHint.Siren, guide.Current);

            guide.Step(Driving(), Dt);
            Assert.AreEqual(TutorialHint.None, guide.Current);
            Assert.IsFalse(guide.Knows(TutorialHint.Siren));
        }

        [Test]
        public void Hints_SwitchedOffAndOn_StartOver()
        {
            var settings = new GameplaySettings { TutorialProgress = 5, TutorialShowings = 9 };
            settings.SetTutorials(true);    // was on already: APPLY for something else
            Assert.AreEqual(5, settings.TutorialProgress);
            Assert.AreEqual(9, settings.TutorialShowings);

            settings.SetTutorials(false);
            settings.SetTutorials(true);
            Assert.IsTrue(settings.Tutorials);
            Assert.AreEqual(0, settings.TutorialProgress);
            Assert.AreEqual(0, settings.TutorialShowings);
        }

        [Test]
        public void Hints_ProgressIsPartOfTheSave_AndMissingInOldOnes()
        {
            var save = new NightflowSaveData();
            save.Settings.Gameplay.TutorialProgress = 5;
            save.Settings.Gameplay.TutorialShowings = 9;
            var loaded = JsonUtility.FromJson<NightflowSaveData>(JsonUtility.ToJson(save));
            Assert.AreEqual(5, loaded.Settings.Gameplay.TutorialProgress);
            Assert.AreEqual(9, loaded.Settings.Gameplay.TutorialShowings);

            var old = JsonUtility.FromJson<NightflowSaveData>("{\"Settings\":{\"Gameplay\":{\"Tutorials\":true}}}");
            Assert.IsTrue(old.Settings.Gameplay.Tutorials);
            Assert.AreEqual(0, old.Settings.Gameplay.TutorialProgress);
        }

        [Test]
        public void Hints_NeverAdviseTheHandbrakeAtSpeed()
        {
            int allButDrift = TutorialGuide.AllLearned & ~(1 << (int)TutorialHint.Drift);
            var guide = new TutorialGuide(allButDrift);
            Run(guide, Driving(80f), 10f);
            Assert.AreEqual(TutorialHint.None, guide.Current);

            Run(guide, Driving(30f), 0.1f);
            Assert.AreEqual(TutorialHint.Drift, guide.Current);
            Run(guide, Driving(50f), 0.1f);
            Assert.AreEqual(TutorialHint.None, guide.Current);
        }

        [Test]
        public void Hints_SirenComesFirst_AndIsLearnedOnceItHasPassed()
        {
            var guide = new TutorialGuide();
            Run(guide, Driving(), 2f);

            var siren = Driving();
            siren.Siren = true;
            guide.Step(siren, Dt);
            Assert.AreEqual(TutorialHint.Siren, guide.Current);
            Run(guide, siren, 15f);
            Assert.AreEqual(TutorialHint.Siren, guide.Current);
            Assert.IsFalse(guide.Knows(TutorialHint.Siren));

            guide.Step(Driving(), Dt);
            Assert.IsTrue(guide.Knows(TutorialHint.Siren));
            Assert.IsTrue(guide.Done);
        }

        [Test]
        public void Hints_SirenThatEndsTheRun_IsNotLearned()
        {
            var guide = new TutorialGuide();
            var siren = Driving();
            siren.Siren = true;
            Run(guide, siren, 5f);
            Run(guide, new TutorialInput(), 1f);
            Run(guide, Driving(), 1f);
            Assert.IsFalse(guide.Knows(TutorialHint.Siren));
        }

        [Test]
        public void Hints_ClosePassesOfAnEarlierRun_DoNotCount()
        {
            var guide = new TutorialGuide();
            var input = Driving();
            input.ClosePasses = 4;
            Run(guide, input, 1f);
            Assert.IsFalse(guide.Knows(TutorialHint.ClosePass));

            input.ClosePasses = 5;
            guide.Step(input, Dt);
            Assert.IsTrue(guide.Knows(TutorialHint.ClosePass));
        }

        [Test]
        public void Hints_HiddenWhileNotDriving()
        {
            var guide = new TutorialGuide();
            Run(guide, Driving(), 2f);
            guide.Step(new TutorialInput(), Dt);
            Assert.AreEqual(TutorialHint.None, guide.Current);
        }

        #endregion
    }
}
