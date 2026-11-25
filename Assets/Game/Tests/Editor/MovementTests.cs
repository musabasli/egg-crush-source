using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    public class MovementTests
    {
        private const float Tolerance = 1e-4f;

        [Test]
        public void Steering_AcceleratesAlongSteer()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            egg.Control.Steer = new Vector2(1f, 0f);

            sim.Step();

            Assert.AreEqual(30f * SimTestUtil.Dt, egg.Velocity.x, Tolerance);
            Assert.AreEqual(0f, egg.Velocity.y, Tolerance);
            Assert.AreEqual(30f * SimTestUtil.Dt * SimTestUtil.Dt, egg.Position.x, Tolerance);
        }

        [Test]
        public void Steering_LongerThanOne_IsClampedToFullThrottle()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            egg.Control.Steer = new Vector2(10f, 0f);

            sim.Step();

            Assert.AreEqual(30f * SimTestUtil.Dt, egg.Velocity.x, Tolerance);
        }

        [Test]
        public void Steering_SettlesAtMaxSpeed()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.Drag = 0.6f;
            config.OverspeedDrag = 3.5f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            egg.Control.Steer = new Vector2(1f, 0f);

            SimTestUtil.Steps(sim, 120);

            Assert.LessOrEqual(egg.Speed, 7.5f + Tolerance);
            Assert.Greater(egg.Speed, 7.5f * 0.95f);
        }

        [Test]
        public void Steering_CannotPushPastMaxSpeed_AndOverspeedDecays()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.OverspeedDrag = 3.5f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, new Vector2(20f, 0f), SimTestUtil.Stats());
            egg.Control.Steer = new Vector2(1f, 0f);

            sim.Step();

            float expected = 7.5f + 12.5f * (1f - 3.5f * SimTestUtil.Dt);
            Assert.AreEqual(expected, egg.Speed, 1e-3f);

            SimTestUtil.Steps(sim, 120);

            Assert.AreEqual(7.5f, egg.Speed, 0.05f);
            Assert.GreaterOrEqual(egg.Speed, 7.5f - Tolerance);
        }

        [Test]
        public void Stun_WeakensSteering()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg normal = SimTestUtil.SpawnPlayer(sim, new Vector2(-10f, 0f), Vector2.zero, SimTestUtil.Stats());
            Egg stunned = SimTestUtil.SpawnEnemy(sim, new Vector2(10f, 0f), Vector2.zero, SimTestUtil.Stats());
            normal.Control.Steer = new Vector2(1f, 0f);
            stunned.Control.Steer = new Vector2(1f, 0f);
            stunned.StunLeft = 1f;

            sim.Step();

            Assert.AreEqual(0.5f, normal.Velocity.x, Tolerance);
            Assert.AreEqual(0.5f * sim.Config.StunSteerMult, stunned.Velocity.x, Tolerance);
            Assert.IsTrue(stunned.IsStunned);
        }

        [Test]
        public void Windup_BrakesHard()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg windingUp = SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 10f), new Vector2(5f, 0f), SimTestUtil.Stats());
            Egg coasting = SimTestUtil.SpawnEnemy(sim, new Vector2(0f, -10f), new Vector2(5f, 0f), SimTestUtil.Stats());
            windingUp.Control.Windup = 1f;

            SimTestUtil.Steps(sim, SimTestUtil.StepsFor(0.3f));

            Assert.Less(windingUp.Speed, 0.25f);
            Assert.AreEqual(5f, coasting.Speed, Tolerance);
        }

        [Test]
        public void Drag_SlowsACoastingEgg()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.Drag = 0.6f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, new Vector2(5f, 0f), SimTestUtil.Stats());

            SimTestUtil.Steps(sim, 60);

            float expected = 5f * Mathf.Pow(1f - 0.6f * SimTestUtil.Dt, 60f);
            Assert.AreEqual(expected, egg.Speed, 1e-3f);
        }

        [Test]
        public void BowlPull_PullsTowardTheCenter()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.BowlPull = 0.8f;
            ArenaSim sim = new ArenaSim(config);
            Egg outer = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, SimTestUtil.Stats());
            Egg middle = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(-5f * 0.8f * SimTestUtil.Dt, outer.Velocity.x, Tolerance);
            Assert.AreEqual(0f, outer.Velocity.y, Tolerance);
            Assert.AreEqual(0f, middle.Speed, Tolerance);

            SimTestUtil.Steps(sim, 59);

            Assert.Less(outer.Position.x, 5f);
            Assert.Less(outer.Velocity.x, 0f);
        }

        [Test]
        public void Rim_KeepsEveryCenterInside()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), new Vector2(6.5f, 0f), new Vector2(30f, 4f), null);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(-6.5f, 1f), new Vector2(-25f, 0f), null);
            sim.Spawn(EggKind.Tank, Team.Enemy, EggPresets.Tank(), new Vector2(0f, 6.9f), new Vector2(3f, 20f), null);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(0f, -6f), new Vector2(0f, -40f), null);

            for (int step = 0; step < 300; step++)
            {
                sim.Step();
                for (int i = 0; i < sim.Eggs.Count; i++)
                {
                    Egg egg = sim.Eggs[i];
                    float limit = sim.Config.ArenaRadius - egg.Stats.Radius;
                    Assert.LessOrEqual(egg.Position.magnitude, limit + Tolerance, "Egg " + egg.Id + " left the arena at step " + step);
                }
            }
        }

        [Test]
        public void Rim_BouncesWithRestitution()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnEnemy(sim, new Vector2(7.45f, 0f), new Vector2(6f, 0f), SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(7.5f, egg.Position.x, Tolerance);
            Assert.AreEqual(-6f * config.RimRestitution, egg.Velocity.x, Tolerance);
            Assert.AreEqual(0f, egg.Velocity.y, Tolerance);
            Assert.AreEqual(100f, egg.Shell, Tolerance, "6 m/s is not above WallSlamMinSpeed");
        }

        [Test]
        public void RimSpinKick_PushesAlongTheRim_AgainstTheSpin()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            config.RimSpinKick = 0.2f;
            ArenaSim sim = new ArenaSim(config);
            Egg clockwise = SimTestUtil.SpawnEnemy(sim, new Vector2(7.45f, 0f), new Vector2(6f, 0f), SimTestUtil.Stats(), 1);
            Egg counterclockwise = SimTestUtil.SpawnEnemy(sim, new Vector2(-7.45f, 0f), new Vector2(-6f, 0f), SimTestUtil.Stats(), -1);

            sim.Step();

            // Rim on the right: a clockwise egg's right side slides toward -y, so the rim pushes it toward +y.
            Assert.AreEqual(0.2f * 6f, clockwise.Velocity.y, Tolerance);
            // Rim on the left: a counterclockwise egg's left side slides toward -y, so it is pushed toward +y too.
            Assert.AreEqual(0.2f * 6f, counterclockwise.Velocity.y, Tolerance);
        }

        [Test]
        public void RimSpinKick_OppositeSpins_KickOppositeWays()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            config.RimSpinKick = 0.2f;
            ArenaSim first = new ArenaSim(config);
            ArenaSim second = new ArenaSim(config);
            Egg plus = SimTestUtil.SpawnEnemy(first, new Vector2(7.45f, 0f), new Vector2(6f, 0f), SimTestUtil.Stats(), 1);
            Egg minus = SimTestUtil.SpawnEnemy(second, new Vector2(7.45f, 0f), new Vector2(6f, 0f), SimTestUtil.Stats(), -1);

            first.Step();
            second.Step();

            Assert.AreEqual(-plus.Velocity.y, minus.Velocity.y, Tolerance);
            Assert.AreNotEqual(0f, plus.Velocity.y);
        }

        [Test]
        public void Brains_ThinkOncePerStep_InSpawnOrder()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            List<int> calls = new List<int>();
            RecordingBrain brainA = new RecordingBrain(calls, new Vector2(1f, 0f));
            RecordingBrain brainB = new RecordingBrain(calls, new Vector2(0f, 1f));
            Egg a = sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.Stats(), new Vector2(-10f, 0f), Vector2.zero, brainA);
            Egg b = sim.Spawn(EggKind.Chaser, Team.Enemy, SimTestUtil.Stats(), new Vector2(10f, 0f), Vector2.zero, brainB);

            SimTestUtil.Steps(sim, 3);

            CollectionAssert.AreEqual(new[] { a.Id, b.Id, a.Id, b.Id, a.Id, b.Id }, calls);
            Assert.Greater(a.Velocity.x, 0f);
            Assert.Greater(b.Velocity.y, 0f);
            Assert.AreEqual(new Vector2(0f, 1f), b.Control.Steer);
        }

        [Test]
        public void Facing_FollowsTravel_ThenSteer()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg moving = SimTestUtil.SpawnPlayer(sim, new Vector2(-10f, 0f), new Vector2(0f, 3f), SimTestUtil.Stats());
            Egg resting = SimTestUtil.SpawnEnemy(sim, new Vector2(10f, 0f), Vector2.zero, SimTestUtil.Stats());
            resting.Control.Steer = new Vector2(-0.5f, 0f);

            sim.Step();

            Assert.AreEqual(0f, moving.Facing.x, Tolerance);
            Assert.AreEqual(1f, moving.Facing.y, Tolerance);
            Assert.AreEqual(-1f, resting.Facing.x, Tolerance);
            Assert.AreEqual(1f, resting.Facing.magnitude, Tolerance);
        }

        [Test]
        public void Spawn_StartsFullAndInsideTheRim_WithCountingIds()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            Egg first = SimTestUtil.SpawnEnemy(sim, new Vector2(20f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 42f));
            Egg second = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            Assert.AreEqual(1, first.Id);
            Assert.AreEqual(2, second.Id);
            Assert.AreEqual(42f, first.Shell);
            Assert.IsTrue(first.Alive);
            Assert.AreEqual(7.5f, first.Position.x, Tolerance);
            Assert.AreEqual(first.Position, first.PrevPosition);
            Assert.AreEqual(-1f, first.Facing.x, Tolerance, "A resting egg looks toward the middle");
        }

        [Test]
        public void Queries_FindNearestClearSpotsAndCounts()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg right = SimTestUtil.SpawnEnemy(sim, new Vector2(3f, 0f), Vector2.zero, SimTestUtil.Stats());
            Egg left = SimTestUtil.SpawnEnemy(sim, new Vector2(-2f, 0f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 5f), Vector2.zero, SimTestUtil.Stats());

            Assert.AreSame(left, sim.Nearest(Vector2.zero, Team.Enemy));
            Assert.AreSame(right, sim.Nearest(Vector2.zero, Team.Enemy, left));
            Assert.AreSame(player, sim.Nearest(new Vector2(5f, 5f), Team.Player));
            Assert.AreSame(player, sim.Player);
            Assert.AreEqual(3, sim.AliveCount(Team.Enemy));
            Assert.AreEqual(1, sim.AliveCount(Team.Player));
            Assert.AreEqual(4, sim.Eggs.Count);

            Assert.IsFalse(sim.IsClear(new Vector2(0.2f, 0f), 0.1f), "Inside the player");
            Assert.IsTrue(sim.IsClear(new Vector2(1.5f, 0f), 0.4f), "Between the player and the right egg");
            Assert.IsFalse(sim.IsClear(new Vector2(7.8f, 0f), 0.5f), "Over the rim");

            sim.Despawn(player);

            Assert.IsNull(sim.Player);
            Assert.IsNull(sim.Nearest(Vector2.zero, Team.Player));
            Assert.AreEqual(0, sim.AliveCount(Team.Player));
        }

        [Test]
        public void AbsurdStatsAndControls_NeverLeaveNonFiniteState()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());

            EggStats broken = SimTestUtil.AbilityStats();
            broken.Mass = float.NaN;
            broken.Radius = -1f;
            broken.MaxSpeed = float.PositiveInfinity;
            broken.Acceleration = float.NaN;
            broken.DashSpeed = float.PositiveInfinity;
            broken.DashDuration = float.NaN;
            broken.DashCooldown = -5f;
            broken.ImpactDamage = float.NaN;
            broken.MaxShell = float.NaN;
            broken.AbilityRadius = float.PositiveInfinity;
            broken.AbilityDamage = float.NaN;
            broken.WallSlamTaken = float.NaN;
            broken.HealOnCrush = float.PositiveInfinity;
            broken.CrushShockwaveRadius = float.NaN;

            EggStats extreme = SimTestUtil.AbilityStats();
            extreme.Mass = 0f;
            extreme.Radius = 0f;
            extreme.MaxShell = float.PositiveInfinity;
            extreme.DashSpeed = 1e30f;
            extreme.DashCooldown = float.NegativeInfinity;
            extreme.AbilityCooldown = float.PositiveInfinity;
            extreme.ImpactDamage = 1e30f;
            extreme.AbilityDamage = 1e30f;

            EggStats giant = SimTestUtil.Stats();
            giant.Mass = float.PositiveInfinity;
            giant.Radius = float.PositiveInfinity;
            giant.MaxSpeed = -3f;

            sim.Spawn(EggKind.Player, Team.Player, broken, new Vector2(1f, 1f), new Vector2(float.NaN, 3f), new AbsurdBrain(0), 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, extreme, new Vector2(-1f, 0f), new Vector2(1e30f, -1e30f), new AbsurdBrain(1), -1);
            sim.Spawn(EggKind.Tank, Team.Enemy, giant, new Vector2(float.PositiveInfinity, 0f), Vector2.zero, new AbsurdBrain(2), 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(0f, -2f), Vector2.zero, new ChaseBrain(Team.Player), 1);
            sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), new Vector2(2f, -2f), Vector2.zero, new AbsurdBrain(3), 1);

            for (int step = 1; step <= 300; step++)
            {
                sim.Step();
                for (int i = 0; i < sim.Eggs.Count; i++)
                {
                    Egg egg = sim.Eggs[i];
                    if (!Finite(egg.Position.x) || !Finite(egg.Position.y) || !Finite(egg.Velocity.x) || !Finite(egg.Velocity.y)
                        || !Finite(egg.Shell) || !Finite(egg.Facing.x) || !Finite(egg.Facing.y) || !(egg.Facing.sqrMagnitude > 0.5f)
                        || !Finite(egg.Look.x) || !Finite(egg.Look.y) || !(Mathf.Abs(egg.Look.sqrMagnitude - 1f) < 1e-3f)
                        || !Finite(egg.AbilityAngle))
                    {
                        Assert.Fail("Egg " + egg.Id + " has a broken number after step " + step + ": p " + egg.Position + " v " + egg.Velocity
                            + " shell " + egg.Shell + " facing " + egg.Facing + " look " + egg.Look + " angle " + egg.AbilityAngle);
                    }
                }
            }
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>Feeds the sim every kind of broken control, in a fixed rotation.</summary>
        private sealed class AbsurdBrain : IEggBrain
        {
            private readonly int seed;
            private int calls;

            public AbsurdBrain(int seed)
            {
                this.seed = seed;
            }

            public EggControl Think(IArenaSim sim, Egg self, float dt)
            {
                calls++;
                int turn = calls + seed;
                EggControl control = new EggControl();
                switch (turn % 5)
                {
                    case 0:
                        control.Steer = new Vector2(float.NaN, 1f);
                        control.DashDir = new Vector2(float.PositiveInfinity, 0f);
                        break;
                    case 1:
                        control.Steer = new Vector2(float.PositiveInfinity, float.NegativeInfinity);
                        control.DashDir = new Vector2(1e30f, -1e30f);
                        control.Windup = float.NaN;
                        break;
                    case 2:
                        control.Steer = new Vector2(1e30f, 1e30f);
                        control.DashDir = new Vector2(float.NaN, float.NaN);
                        control.Windup = float.PositiveInfinity;
                        break;
                    case 3:
                        control.Steer = new Vector2(-1e-30f, 1e-30f);
                        control.Windup = -1f;
                        break;
                    default:
                        control.Steer = new Vector2(0.3f, -0.7f);
                        break;
                }

                control.Dash = turn % 7 == 0;
                control.Ability = turn % 11 == 0;
                return control;
            }
        }

        private sealed class RecordingBrain : IEggBrain
        {
            private readonly List<int> calls;
            private readonly Vector2 steer;

            public RecordingBrain(List<int> calls, Vector2 steer)
            {
                this.calls = calls;
                this.steer = steer;
            }

            public EggControl Think(IArenaSim sim, Egg self, float dt)
            {
                calls.Add(self.Id);
                EggControl control = new EggControl();
                control.Steer = steer;
                return control;
            }
        }
    }
}
