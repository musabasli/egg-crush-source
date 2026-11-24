using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace EasterGame.Tests
{
    public class DeterminismTests
    {
        private const float Dt = ArenaConfig.FixedDt;

        /// <summary>A small battle with every rule switched on: bowl, drag, spin kicks, dashes, launches, heal and shockwave.</summary>
        private static ArenaSim BuildBattle()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            EggStats player = EggPresets.Player();
            player.MaxShell = 400f;
            player.HealOnCrush = 4f;
            player.CrushShockwaveRadius = 2f;
            sim.Spawn(EggKind.Player, Team.Player, player, Vector2.zero, Vector2.zero, new ChaseBrain(Team.Enemy), 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(6f, 0f), Vector2.zero, new ChaseBrain(Team.Player), 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(-6f, 1f), Vector2.zero, new ChaseBrain(Team.Player), -1);
            sim.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(0f, 6f), Vector2.zero, new ChaseBrain(Team.Player), 1);
            sim.Spawn(EggKind.Tank, Team.Enemy, EggPresets.Tank(), new Vector2(0f, -6f), Vector2.zero, new ChaseBrain(Team.Player), -1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(4f, 4f), new Vector2(-3f, 2f), new ChaseBrain(Team.Player), 1);
            return sim;
        }

        private static string Snapshot(ArenaSim sim, EventLog log)
        {
            StringBuilder text = new StringBuilder();
            text.Append("tick ").Append(sim.Tick).Append(" alpha ").Append(F(sim.Alpha)).Append('\n');
            for (int i = 0; i < sim.Eggs.Count; i++)
            {
                Egg egg = sim.Eggs[i];
                text.Append(egg.Id)
                    .Append(" p ").Append(F(egg.Position.x)).Append(' ').Append(F(egg.Position.y))
                    .Append(" v ").Append(F(egg.Velocity.x)).Append(' ').Append(F(egg.Velocity.y))
                    .Append(" f ").Append(F(egg.Facing.x)).Append(' ').Append(F(egg.Facing.y))
                    .Append(" shell ").Append(F(egg.Shell))
                    .Append(" dash ").Append(F(egg.DashCooldownLeft)).Append(' ').Append(F(egg.DashTimeLeft))
                    .Append(" stun ").Append(F(egg.StunLeft))
                    .Append(" launch ").Append(F(egg.LaunchedTimeLeft))
                    .Append('\n');
            }

            text.Append(string.Join(",", log.Order.ToArray())).Append('\n');
            for (int i = 0; i < log.Hits.Count; i++)
            {
                HitEvent hit = log.Hits[i];
                text.Append(hit.Tick).Append(':').Append(F(hit.ClosingSpeed)).Append('/').Append(F(hit.DamageToA)).Append('/').Append(F(hit.DamageToB)).Append(';');
            }

            return text.ToString();
        }

        private static string F(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        [Test]
        public void TwoIdenticalRuns_ProduceIdenticalState()
        {
            ArenaSim first = BuildBattle();
            EventLog firstLog = new EventLog(first);
            ArenaSim second = BuildBattle();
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
            Assert.Greater(first.Tick, 1000);
            Assert.AreEqual(Snapshot(first, firstLog), Snapshot(second, secondLog));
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
            ArenaSim sim = BuildBattle();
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

        /// <summary>Counts events without allocating.</summary>
        private sealed class EventCounter
        {
            public int Total;

            public EventCounter(IArenaSim sim)
            {
                sim.Spawned += OnEgg;
                sim.Removed += OnEgg;
                sim.Launched += OnEgg;
                sim.Hit += OnHit;
                sim.WallSlam += OnWallSlam;
                sim.Crushed += OnCrush;
                sim.Dashed += OnDash;
                sim.Shockwave += OnShockwave;
                sim.Healed += OnHeal;
            }

            private void OnEgg(Egg egg) { Total++; }
            private void OnHit(HitEvent e) { Total++; }
            private void OnWallSlam(WallSlamEvent e) { Total++; }
            private void OnCrush(CrushEvent e) { Total++; }
            private void OnDash(DashEvent e) { Total++; }
            private void OnShockwave(ShockwaveEvent e) { Total++; }
            private void OnHeal(HealEvent e) { Total++; }
        }
    }
}
