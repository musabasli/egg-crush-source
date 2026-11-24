using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    public class DashCrushTests
    {
        private const float Tolerance = 1e-4f;

        // ---- Dash ----

        [Test]
        public void Dash_StartsAtDashSpeed_AlongDashDir_AndRaisesDashed()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.DasherStats());
            egg.Control.Dash = true;
            egg.Control.DashDir = new Vector2(0f, 2f);

            sim.Step();

            Assert.AreEqual(0f, egg.Velocity.x, Tolerance);
            Assert.AreEqual(17f, egg.Velocity.y, Tolerance);
            Assert.IsTrue(egg.IsDashing);
            Assert.AreEqual(0.2f, egg.DashTimeLeft, Tolerance);
            Assert.AreEqual(1f, egg.DashCooldownLeft, Tolerance);
            Assert.AreEqual(1f, egg.DashCooldown01, Tolerance);
            Assert.IsFalse(egg.Control.Dash, "The request is consumed");
            Assert.AreEqual(1f, egg.Facing.y, Tolerance);

            Assert.AreEqual(1, log.Dashes.Count);
            Assert.AreSame(egg, log.Dashes[0].Egg);
            Assert.AreEqual(1f, log.Dashes[0].Direction.y, Tolerance);
            Assert.AreEqual(Vector2.zero, log.Dashes[0].Position);
        }

        [Test]
        public void Dash_DirectionFallsBack_ToSteer_ThenToFacing()
        {
            ArenaSim bySteer = new ArenaSim(SimTestUtil.QuietConfig());
            Egg steered = SimTestUtil.SpawnPlayer(bySteer, Vector2.zero, Vector2.zero, SimTestUtil.DasherStats());
            steered.Control.Dash = true;
            steered.Control.Steer = new Vector2(1f, 0f);
            bySteer.Step();
            Assert.AreEqual(17f, steered.Velocity.x, Tolerance);
            Assert.AreEqual(0f, steered.Velocity.y, Tolerance);

            ArenaSim byFacing = new ArenaSim(SimTestUtil.QuietConfig());
            Egg idle = SimTestUtil.SpawnPlayer(byFacing, new Vector2(3f, 0f), Vector2.zero, SimTestUtil.DasherStats());
            Assert.AreEqual(-1f, idle.Facing.x, Tolerance, "Spawned at rest facing the middle");
            idle.Control.Dash = true;
            byFacing.Step();
            Assert.AreEqual(-17f, idle.Velocity.x, Tolerance);
        }

        [Test]
        public void Dash_HoldsDashSpeedForItsDuration_ThenSlows()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.Drag = 0.6f;
            config.OverspeedDrag = 3.5f;
            config.BowlPull = 0.8f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.DasherStats());
            egg.Control.Dash = true;
            egg.Control.DashDir = new Vector2(1f, 0f);

            int dashSteps = SimTestUtil.StepsFor(0.2f);
            SimTestUtil.Steps(sim, dashSteps);

            Assert.IsTrue(egg.IsDashing);
            Assert.AreEqual(17f, egg.Speed, Tolerance);

            sim.Step();

            Assert.IsFalse(egg.IsDashing);
            Assert.Less(egg.Speed, 17f);
        }

        [Test]
        public void Dash_CooldownBlocksEarlyRequests_ThenAllowsTheNextDash()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            FixedBrain brain = new FixedBrain();
            sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.DasherStats(), Vector2.zero, Vector2.zero, brain);

            brain.DashNext = true;
            sim.Step();                    // tick 1: dash, 1 s cooldown
            SimTestUtil.Steps(sim, 28);    // ticks 2..29
            brain.DashNext = true;
            sim.Step();                    // tick 30: too early, the 0.15 s buffer runs out first
            SimTestUtil.Steps(sim, 30);    // ticks 31..60
            Assert.AreEqual(1, log.Dashes.Count);

            brain.DashNext = true;
            sim.Step();                    // tick 61: exactly one second after the first dash
            Assert.AreEqual(2, log.Dashes.Count);
        }

        [Test]
        public void Dash_RequestJustBeforeReady_IsBuffered_AndFiresWhenReady()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            FixedBrain brain = new FixedBrain();
            sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.DasherStats(), Vector2.zero, Vector2.zero, brain);

            brain.DashNext = true;
            sim.Step();                    // tick 1: dash
            SimTestUtil.Steps(sim, 53);    // ticks 2..54
            brain.DashNext = true;
            sim.Step();                    // tick 55: 0.1 s of cooldown left, request buffered
            SimTestUtil.Steps(sim, 5);     // ticks 56..60
            Assert.AreEqual(1, log.Dashes.Count);

            sim.Step();                    // tick 61: cooldown over, the buffered request fires on its own
            Assert.AreEqual(2, log.Dashes.Count);
        }

        [Test]
        public void Dash_EggWithZeroDashSpeed_NeverDashes()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Assert.IsFalse(egg.CanDash);
            egg.Control.Dash = true;
            egg.Control.DashDir = new Vector2(1f, 0f);

            SimTestUtil.Steps(sim, 3);

            Assert.AreEqual(0, log.Dashes.Count);
            Assert.AreEqual(0f, egg.Speed, Tolerance);
            Assert.AreEqual(0f, egg.DashCooldownLeft);
        }

        // ---- Crush ----

        [Test]
        public void Crush_RaisesCrushedOnce_ThenRemoved_WithKillerAndCredit()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));

            sim.Step();

            CollectionAssert.AreEqual(new[] { "Spawned:1", "Spawned:2", "Hit:1-2", "Crushed:2", "Removed:2" }, log.Order);
            CrushEvent crush = log.Crushes[0];
            Assert.AreSame(enemy, crush.Victim);
            Assert.AreSame(player, crush.Killer);
            Assert.AreSame(player, crush.Credit);
            Assert.AreEqual(CrushCause.Impact, crush.Cause);
            Assert.AreEqual(0, crush.ChainDepth);
            Assert.AreEqual(enemy.Position, crush.Position);
            Assert.Greater(crush.Velocity.x, 0f, "Fragments fly away from the hit");

            Assert.IsFalse(enemy.Alive);
            Assert.AreEqual(0f, enemy.Shell);
            Assert.AreEqual(0f, enemy.ShellFraction);
            Assert.AreEqual(1, sim.Eggs.Count);
            CollectionAssert.DoesNotContain(sim.Eggs, enemy);
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy));

            SimTestUtil.Steps(sim, 5);
            Assert.AreEqual(1, log.Crushes.Count);
            Assert.AreEqual(1, log.Removals.Count);
        }

        [Test]
        public void Crush_HealOnCrush_HealsTheCreditEgg()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            EggStats stats = SimTestUtil.Stats();
            stats.HealOnCrush = 10f;
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), stats);
            player.Shell = 50f;
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));

            sim.Step();

            // 1.5 lost in the hit, 10 back for the crush.
            Assert.AreEqual(58.5f, player.Shell, 1e-3f);
            Assert.AreEqual(1, log.Heals.Count);
            Assert.AreSame(player, log.Heals[0].Egg);
            Assert.AreEqual(10f, log.Heals[0].Amount, Tolerance);
            CollectionAssert.AreEqual(new[] { "Spawned:1", "Spawned:2", "Hit:1-2", "Crushed:2", "Healed:1", "Removed:2" }, log.Order);
        }

        [Test]
        public void Crush_Shockwave_PushesHurtsAndChains()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            EggStats stats = SimTestUtil.Stats();
            stats.CrushShockwaveRadius = 3f;
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), stats);
            Egg first = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));
            Egg second = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 2f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 10f));
            Egg third = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 4.5f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 10f));
            Egg survivor = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, -2f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 100f));

            sim.Step();

            Assert.AreEqual(3, log.Crushes.Count);
            Assert.AreSame(first, log.Crushes[0].Victim);
            Assert.AreEqual(CrushCause.Impact, log.Crushes[0].Cause);
            Assert.AreEqual(0, log.Crushes[0].ChainDepth);

            Assert.AreSame(second, log.Crushes[1].Victim);
            Assert.AreEqual(CrushCause.Shockwave, log.Crushes[1].Cause);
            Assert.AreEqual(1, log.Crushes[1].ChainDepth);
            Assert.AreSame(player, log.Crushes[1].Killer);
            Assert.AreSame(player, log.Crushes[1].Credit);

            Assert.AreSame(third, log.Crushes[2].Victim);
            Assert.AreEqual(2, log.Crushes[2].ChainDepth, "Reached only by the second shockwave");

            Assert.AreEqual(3, log.Shockwaves.Count);
            Assert.AreSame(player, log.Shockwaves[0].Source);
            Assert.AreEqual(3f, log.Shockwaves[0].Radius);
            Assert.AreEqual(log.Crushes[0].Position, log.Shockwaves[0].Center);

            Assert.IsTrue(survivor.Alive);
            Assert.AreEqual(100f - sim.Config.ShockwaveDamage, survivor.Shell, 1e-3f);
            Assert.Less(survivor.Velocity.y, 0f, "Pushed away from the blast");
            Assert.AreEqual(100f - 1.5f, player.Shell, 1e-3f, "The source is never hit by its own shockwave");

            CollectionAssert.AreEqual(new[]
            {
                "Spawned:1", "Spawned:2", "Spawned:3", "Spawned:4", "Spawned:5",
                "Hit:1-2",
                "Crushed:2", "Shockwave:1",
                "Crushed:3", "Shockwave:1",
                "Crushed:4", "Shockwave:1",
                "Removed:2", "Removed:3", "Removed:4"
            }, log.Order);
        }

        // ---- Calls from outside a step ----

        [Test]
        public void Damage_FromOutside_CrushesAtZero_AndRaisesItsEventsAtOnce()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-5f, 0f), Vector2.zero, SimTestUtil.Stats());
            Egg anonymous = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));
            Egg sourced = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));
            Egg scratched = SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 5f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));

            sim.Damage(anonymous, 1000f, null, CrushCause.Impact);
            sim.Damage(sourced, 1000f, player, CrushCause.Impact);
            sim.Damage(scratched, 10f, null, CrushCause.Impact);

            Assert.IsFalse(anonymous.Alive);
            Assert.IsFalse(sourced.Alive);
            Assert.AreEqual(20f, scratched.Shell);
            Assert.AreEqual(2, sim.Eggs.Count, "Gone from the list at once");
            Assert.AreEqual(0, sim.Tick, "No step was needed");

            Assert.AreEqual(2, log.Crushes.Count);
            Assert.AreSame(anonymous, log.Crushes[0].Victim);
            Assert.IsNull(log.Crushes[0].Killer);
            Assert.IsNull(log.Crushes[0].Credit);
            Assert.AreSame(sourced, log.Crushes[1].Victim);
            Assert.AreSame(player, log.Crushes[1].Killer);
            Assert.AreSame(player, log.Crushes[1].Credit);
            Assert.AreEqual(2, log.Removals.Count);
            Assert.Less(log.Order.IndexOf("Crushed:2"), log.Order.IndexOf("Removed:2"));
        }

        [Test]
        public void Heal_CapsAtMaxShell_AndReportsWhatWasGained()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));
            egg.Shell = 25f;

            sim.Heal(egg, 10f);
            Assert.AreEqual(30f, egg.Shell);
            Assert.AreEqual(1, log.Heals.Count);
            Assert.AreSame(egg, log.Heals[0].Egg);
            Assert.AreEqual(5f, log.Heals[0].Amount, Tolerance);

            sim.Heal(egg, 10f);
            sim.Heal(egg, -5f);
            sim.Step();
            Assert.AreEqual(1, log.Heals.Count, "Nothing gained, nothing raised");
            Assert.AreEqual(30f, egg.Shell);
        }

        [Test]
        public void Despawn_RemovesWithoutACrush()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            sim.Despawn(egg);
            sim.Despawn(egg);

            Assert.IsFalse(egg.Alive);
            Assert.AreEqual(0, sim.Eggs.Count);
            CollectionAssert.AreEqual(new[] { "Spawned:1", "Removed:1" }, log.Order);

            sim.Step();

            CollectionAssert.AreEqual(new[] { "Spawned:1", "Removed:1" }, log.Order, "Removed only once");
        }

        [Test]
        public void Clear_RemovesEveryEgg_AndResetsTickAndFreeze()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            SimTestUtil.SpawnPlayer(sim, new Vector2(-3f, 0f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(3f, 0f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 3f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.Steps(sim, 10);
            sim.FreezeFor(1f);

            sim.Clear();

            Assert.AreEqual(0, sim.Tick);
            Assert.AreEqual(0, sim.Eggs.Count);
            Assert.IsFalse(sim.IsFrozen);
            Assert.AreEqual(0f, sim.Alpha);
            Assert.IsNull(sim.Player);
            Assert.AreEqual(3, log.Removals.Count);
            Assert.AreEqual(0, log.Crushes.Count, "Clearing is not crushing");

            Egg next = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Assert.AreEqual(4, next.Id, "Ids are never reused");
        }

        [Test]
        public void Clear_FromABrain_WaitsForTheEndOfTheStep()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.Stats(), new Vector2(-3f, 0f), Vector2.zero, new ClearingBrain());
            SimTestUtil.SpawnEnemy(sim, new Vector2(3f, 0f), new Vector2(1f, 0f), SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(0, sim.Eggs.Count);
            Assert.AreEqual(0, sim.Tick);
            Assert.AreEqual(2, log.Removals.Count);
        }

        [Test]
        public void Handlers_MayCallBackIntoTheSim()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg victim = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));
            Egg bystander = SimTestUtil.SpawnEnemy(sim, new Vector2(10f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));
            Egg spawnedInHandler = null;
            sim.Crushed += crush =>
            {
                if (crush.Victim == victim)
                {
                    spawnedInHandler = sim.Spawn(EggKind.Chaser, Team.Enemy, SimTestUtil.Stats(), new Vector2(0f, -10f), Vector2.zero, null);
                    sim.Damage(bystander, 1000f, player, CrushCause.Impact);
                    sim.Heal(player, 1f);
                    sim.FreezeFor(0.1f);
                }
            };

            sim.Step();

            Assert.IsNotNull(spawnedInHandler);
            Assert.IsTrue(spawnedInHandler.Alive);
            Assert.IsFalse(bystander.Alive);
            Assert.IsTrue(sim.IsFrozen);
            Assert.AreEqual(2, sim.Eggs.Count);
            CollectionAssert.AreEqual(new[]
            {
                "Spawned:1", "Spawned:2", "Spawned:3",
                "Hit:1-2", "Crushed:2", "Removed:2",
                "Spawned:4", "Crushed:3", "Removed:3", "Healed:1"
            }, log.Order);
        }

        [Test]
        public void Spawn_FromOutsideAStep_RaisesSpawnedBeforeReturning()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg seen = null;
            sim.Spawned += egg => seen = egg;

            Egg spawned = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            Assert.AreSame(spawned, seen);
            Assert.AreEqual(0, sim.Tick);
        }

        [Test]
        public void Spawn_InsideAHandler_IsDeliveredAfterTheHandlerReturns_SoItsTintIsSet()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));
            Color seen = Color.clear;
            sim.Spawned += egg => seen = egg.Tint;
            sim.Crushed += crush =>
            {
                Egg replacement = sim.Spawn(EggKind.Chaser, Team.Enemy, SimTestUtil.Stats(), new Vector2(0f, 5f), Vector2.zero, null);
                replacement.Tint = Color.red;
            };

            sim.Step();

            Assert.AreEqual(Color.red, seen);
        }

        private sealed class ClearingBrain : IEggBrain
        {
            public EggControl Think(IArenaSim sim, Egg self, float dt)
            {
                sim.Clear();
                return new EggControl();
            }
        }
    }
}
