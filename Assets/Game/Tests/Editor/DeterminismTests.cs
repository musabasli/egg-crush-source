using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace EasterGame.Tests
{
    public class DeterminismTests
    {
        private const float Dt = ArenaConfig.FixedDt;

        [Test]
        public void TwoIdenticalRuns_ProduceIdenticalState()
        {
            // Every rule on, the Carrot Smash included (2 s cooldown so it swings several times).
            ArenaSim first = SimTestUtil.BuildBattle(true, 2f);
            EventLog firstLog = new EventLog(first);
            ArenaSim second = SimTestUtil.BuildBattle(true, 2f);
            EventLog secondLog = new EventLog(second);
            float[] frames = { 0.016f, 0.017f, 0.033f, 0.007f, 0.1f };

            for (int i = 0; i < 1200; i++)
            {
                float frame = frames[i % frames.Length];
                first.Advance(frame);
                second.Advance(frame);
                if (i == 600)
                {
                    first.FreezeFor(0.05f);
                    second.FreezeFor(0.05f);
                }
            }

            Assert.Greater(firstLog.Hits.Count, 0, "The battle actually fought");
            Assert.Greater(firstLog.AbilityStarts.Count, 0, "The hammer swung");
            Assert.Greater(first.Tick, 1000);
            Assert.AreEqual(SimTestUtil.Snapshot(first, firstLog), SimTestUtil.Snapshot(second, secondLog));

            // The integrity seal only reads: a whole honest battle with every rule on never trips it.
            Assert.IsTrue(first.StateIntact, "An honest battle is never marked");
            Assert.IsTrue(second.StateIntact);
        }

        [Test]
        public void Advance_RunsWholeSteps_AndKeepsTheRemainderForAlpha()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());

            Assert.AreEqual(2, sim.Advance(2.5f * Dt));
            Assert.AreEqual(2, sim.Tick);
            Assert.AreEqual(0.5f, sim.Alpha, 1e-3f);

            Assert.AreEqual(1, sim.Advance(0.6f * Dt));
            Assert.AreEqual(3, sim.Tick);
            Assert.AreEqual(0.1f, sim.Alpha, 1e-3f);
        }

        [Test]
        public void Advance_CapsStepsPerCall_AndDropsTheRest()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());

            Assert.AreEqual(sim.Config.MaxStepsPerAdvance, sim.Advance(1f));
            Assert.AreEqual(sim.Config.MaxStepsPerAdvance, sim.Tick);
            Assert.Less(sim.Alpha, 1f);
            Assert.LessOrEqual(sim.Advance(Dt), 2, "The dropped time does not come back later");

            ArenaConfig tight = SimTestUtil.QuietConfig();
            tight.MaxStepsPerAdvance = 2;
            ArenaSim capped = new ArenaSim(tight);
            Assert.AreEqual(2, capped.Advance(1f));
        }

        [Test]
        public void Advance_IgnoresZeroNegativeAndBrokenTime()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());

            Assert.AreEqual(0, sim.Advance(0f));
            Assert.AreEqual(0, sim.Advance(-1f));
            Assert.AreEqual(0, sim.Advance(float.NaN));
            Assert.AreEqual(0, sim.Advance(float.PositiveInfinity));
            Assert.AreEqual(0, sim.Tick);
        }

        [Test]
        public void FreezeFor_RunsNoStepsUntilTheTimeHasPassed()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            sim.FreezeFor(0.1f);
            Assert.IsTrue(sim.IsFrozen);

            Assert.AreEqual(0, sim.Advance(0.06f));
            Assert.IsTrue(sim.IsFrozen);
            Assert.AreEqual(0, sim.Tick);

            // 0.04 s of freeze left, so 0.02 s of this frame is simulated.
            Assert.AreEqual(1, sim.Advance(0.06f));
            Assert.IsFalse(sim.IsFrozen);
            Assert.AreEqual(1, sim.Tick);
        }

        [Test]
        public void FreezeFor_LongerRequestWins_TheyDoNotAddUp()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            sim.FreezeFor(0.1f);
            sim.FreezeFor(0.05f);

            Assert.AreEqual(0, sim.Advance(0.07f));
            Assert.IsTrue(sim.IsFrozen);
            Assert.AreEqual(2, sim.Advance(0.07f), "0.03 s frozen, 0.04 s simulated");

            ArenaSim longer = new ArenaSim(SimTestUtil.QuietConfig());
            longer.FreezeFor(0.1f);
            longer.FreezeFor(0.3f);
            Assert.AreEqual(0, longer.Advance(0.2f));
            Assert.IsTrue(longer.IsFrozen);
        }

        [Test]
        public void Step_IgnoresFreeze()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            sim.FreezeFor(1f);

            sim.Step();

            Assert.AreEqual(1, sim.Tick);
            Assert.IsTrue(sim.IsFrozen);
        }

        [Test]
        public void FreezeFromAHitHandler_StopsTheRestOfThatAdvance()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());
            sim.Hit += hit => sim.FreezeFor(0.5f);

            int steps = sim.Advance(5.5f * Dt);

            Assert.AreEqual(1, steps);
            Assert.AreEqual(1, sim.Tick);
            Assert.IsTrue(sim.IsFrozen);
        }

        [Test]
        [Category("UnityOnly")]
        public void Step_DoesNotAllocate_AfterWarmUp()
        {
            ArenaSim sim = SimTestUtil.BuildBattle(true, 0.6f);
            EventCounter counter = new EventCounter(sim);
            for (int i = 0; i < 120; i++)
            {
                sim.Step();
            }

            Assert.That(() =>
            {
                for (int i = 0; i < 120; i++)
                {
                    sim.Step();
                }
            }, Is.Not.AllocatingGCMemory());

            Assert.Greater(counter.Total, 0);
        }
    }
}
