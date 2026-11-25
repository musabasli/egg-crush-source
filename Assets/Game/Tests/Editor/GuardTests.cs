using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>
    /// The player's front guard (ArenaConfig.PlayerGuardArc and PlayerGuardTaken) and Egg.Look, the direction it is
    /// centered on. Unless a test says otherwise: the quiet config with the guard switched on at its defaults (a 120
    /// degree arc, half the damage on the front) and the standard ram described below.
    /// </summary>
    public class GuardTests
    {
        private const float Tolerance = 1e-3f;

        // A ram at 8 m/s into a resting egg, both mass 1 and radius 0.5: closing 8, pool (8 - 3) * 1.5 = 7.5,
        // weights 1 * (8 + 1) = 9 for the rammer and 1 * (0 + 1) = 1 for the resting egg.
        private const float StandingTakes = 7.5f * 2f * 0.9f;   // 13.5
        private const float RammerTakes = 7.5f * 2f * 0.1f;     // 1.5

        /// <summary>The quiet config with the front guard switched on.</summary>
        private static ArenaConfig GuardConfig(float arc = 120f, float taken = 0.5f)
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.PlayerGuardArc = arc;
            config.PlayerGuardTaken = taken;
            return config;
        }

        /// <summary>The unit direction at this angle in degrees, counterclockwise from +x.</summary>
        private static Vector2 Dir(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }

        private static void AssertLook(float x, float y, Egg egg, string message)
        {
            Assert.AreEqual(x, egg.Look.x, Tolerance, message);
            Assert.AreEqual(y, egg.Look.y, Tolerance, message);
        }

        /// <summary>
        /// The standard ram: an enemy at 8 m/s runs into the resting player from the +x side, so the player takes
        /// StandingTakes before any guard. The player looks at this angle from the enemy (0 is straight at it, 180 is
        /// straight away). The look is written onto the egg before the step, so every variant has exactly the same
        /// physics and only the look differs. (That outside write costs the sim its StateIntact, which these tests
        /// do not look at.)
        /// </summary>
        private static Egg Ram(ArenaConfig config, float lookDegrees, out HitEvent hit)
        {
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.95f, 0f), new Vector2(-8f, 0f), SimTestUtil.Stats());
            player.Look = Dir(lookDegrees);

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count, "One contact");
            hit = log.Hits[0];
            Assert.AreSame(player, hit.A, "The player spawned first, so it is A");
            Assert.AreEqual(1f, hit.Normal.x, Tolerance, "and the enemy lies along the normal, at angle 0");
            return player;
        }

        // ---- How much the guard takes off, and where ----

        [TestCase(0.5f)]
        [TestCase(0.25f)]
        public void Front_HitCostsPlayerGuardTakenTimesTheSameHitWithTheGuardOff(float taken)
        {
            HitEvent open;
            Egg unguarded = Ram(GuardConfig(0f, taken), 0f, out open);
            HitEvent front;
            Egg guarded = Ram(GuardConfig(120f, taken), 0f, out front);

            Assert.AreEqual(StandingTakes, open.DamageToA, Tolerance, "With the guard off, the hit costs what the damage formula says");
            Assert.AreEqual(100f - StandingTakes, unguarded.Shell, Tolerance);
            Assert.AreEqual(taken * open.DamageToA, front.DamageToA, Tolerance);
            Assert.AreEqual(100f - taken * StandingTakes, guarded.Shell, Tolerance);
            Assert.IsTrue(front.Damaging);
            Assert.AreEqual(open.DamageToB, front.DamageToB, Tolerance, "What the enemy takes does not change");
        }

        [TestCase(90f)]
        [TestCase(-90f)]
        [TestCase(135f)]
        [TestCase(180f)]
        public void Front_HitsFromTheSideAndFromBehindCostTheFullAmount(float lookDegrees)
        {
            HitEvent hit;
            Egg player = Ram(GuardConfig(), lookDegrees, out hit);

            Assert.AreEqual(StandingTakes, hit.DamageToA, Tolerance);
            Assert.AreEqual(100f - StandingTakes, player.Shell, Tolerance);
            Assert.IsFalse(hit.GuardedA);
            Assert.IsFalse(hit.GuardedB);
        }

        [TestCase(120f, 59f, true)]
        [TestCase(120f, -59f, true)]
        [TestCase(120f, 61f, false)]
        [TestCase(120f, -61f, false)]
        [TestCase(60f, 29f, true)]
        [TestCase(60f, -31f, false)]
        [TestCase(300f, 149f, true)]
        [TestCase(300f, -151f, false)]
        public void Arc_ReachesHalfOfPlayerGuardArcToEitherSideOfTheLook(float arc, float lookDegrees, bool guarded)
        {
            HitEvent hit;
            Ram(GuardConfig(arc, 0.5f), lookDegrees, out hit);

            Assert.AreEqual(guarded ? 0.5f * StandingTakes : StandingTakes, hit.DamageToA, Tolerance);
            Assert.AreEqual(guarded, hit.GuardedA);
        }

        [TestCase(360f)]
        [TestCase(720f)]
        [TestCase(float.PositiveInfinity)]
        public void Arc_Of360OrMoreGuardsEveryDirection(float arc)
        {
            HitEvent hit;
            Ram(GuardConfig(arc, 0.5f), 180f, out hit);

            Assert.AreEqual(0.5f * StandingTakes, hit.DamageToA, Tolerance, "Even straight from behind");
            Assert.IsTrue(hit.GuardedA);
        }

        [TestCase(0f, 0.5f)]
        [TestCase(-30f, 0.5f)]
        [TestCase(float.NaN, 0.5f)]
        [TestCase(float.NegativeInfinity, 0.5f)]
        [TestCase(120f, 1f)]
        [TestCase(120f, 1.5f)]
        [TestCase(120f, float.NaN)]
        [TestCase(120f, float.PositiveInfinity)]
        public void Off_WithoutAnArc_OrWithoutACut_OrWithBrokenValues(float arc, float taken)
        {
            HitEvent hit;
            Egg player = Ram(GuardConfig(arc, taken), 0f, out hit);

            Assert.AreEqual(StandingTakes, hit.DamageToA, Tolerance, "A front hit costs the full amount, and never more");
            Assert.AreEqual(100f - StandingTakes, player.Shell, Tolerance);
            Assert.IsFalse(hit.GuardedA);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NegativeInfinity)]
        public void Taken_OfZeroOrLess_StopsAFrontHitCompletely_AndNeverHeals(float taken)
        {
            HitEvent hit;
            Egg player = Ram(GuardConfig(120f, taken), 0f, out hit);

            Assert.AreEqual(0f, hit.DamageToA);
            Assert.AreEqual(100f, player.Shell);
            Assert.IsFalse(hit.GuardedA, "No shell was lost, so there is no guarded damage to report");
            Assert.IsTrue(hit.Damaging, "The enemy still cracks");
            Assert.AreEqual(RammerTakes, hit.DamageToB, Tolerance);
        }

        // ---- Who is guarded, and what the Hit event says ----

        [Test]
        public void Enemies_NeverGuard_EvenLookingStraightAtThePlayer()
        {
            // The player at 8 m/s runs into a resting enemy east of the middle, which looks toward the middle: straight
            // at the player. The player spawned moving to the right, so it looks straight at the enemy.
            ArenaSim sim = new ArenaSim(GuardConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());
            AssertLook(-1f, 0f, enemy, "The enemy looks at the player");
            AssertLook(1f, 0f, player, "The player looks at the enemy");

            sim.Step();

            HitEvent hit = log.Hits[0];
            Assert.AreSame(enemy, hit.B);
            Assert.AreEqual(StandingTakes, hit.DamageToB, Tolerance, "The enemy takes the full amount");
            Assert.AreEqual(100f - StandingTakes, enemy.Shell, Tolerance);
            Assert.IsFalse(hit.GuardedB);
            Assert.AreEqual(0.5f * RammerTakes, hit.DamageToA, Tolerance, "while the player's guard halves its own share");
            Assert.IsTrue(hit.GuardedA);
        }

        [TestCase(-1f, true)]
        [TestCase(1f, false)]
        public void PlayerAsB_IsGuardedAgainstTheEggThatLiesAgainstTheNormal(float lookX, bool guarded)
        {
            // The enemy spawns first, so it is A and the player is B. The normal points from the enemy to the player,
            // so from the player the enemy lies along -Normal, to the left.
            ArenaSim sim = new ArenaSim(GuardConfig());
            EventLog log = new EventLog(sim);
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(-0.95f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            player.Look = new Vector2(lookX, 0f);

            sim.Step();

            HitEvent hit = log.Hits[0];
            Assert.AreSame(enemy, hit.A);
            Assert.AreSame(player, hit.B);
            Assert.AreEqual(1f, hit.Normal.x, Tolerance, "From the enemy to the player");
            float expected = guarded ? 0.5f * StandingTakes : StandingTakes;
            Assert.AreEqual(expected, hit.DamageToB, Tolerance);
            Assert.AreEqual(100f - expected, player.Shell, Tolerance);
            Assert.AreEqual(guarded, hit.GuardedB);
            Assert.AreEqual(RammerTakes, hit.DamageToA, Tolerance);
            Assert.IsFalse(hit.GuardedA, "Enemies never guard");
        }

        [Test]
        public void Flags_GuardedStaysFalse_WhenTheHurtGraceKeptTheShellWhole()
        {
            ArenaConfig config = GuardConfig();
            config.PlayerHurtGrace = 0.3f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.95f, 0f), new Vector2(-8f, 0f), SimTestUtil.Stats());
            player.Look = new Vector2(1f, 0f);
            sim.Damage(player, 1f, null, CrushCause.Impact);

            sim.Step();

            HitEvent hit = log.Hits[0];
            Assert.AreSame(player, hit.A);
            Assert.AreEqual(0f, hit.DamageToA, "The hurt grace from the Damage call holds");
            Assert.AreEqual(99f, player.Shell, Tolerance);
            Assert.IsFalse(hit.GuardedA, "A hit on the front, but no shell lost");
            Assert.IsTrue(hit.Damaging, "The enemy still cracks");
        }

        [Test]
        public void Knockback_AndStun_ShrinkWithTheGuardedDamage()
        {
            ArenaConfig config = GuardConfig();
            config.KnockbackPerDamage = 0.12f;
            config.StunPerDamage = 0.02f;
            ArenaConfig noKnockback = GuardConfig();
            noKnockback.StunPerDamage = 0.02f;

            HitEvent frontHit;
            Egg front = Ram(config, 0f, out frontHit);
            HitEvent backHit;
            Egg back = Ram(config, 180f, out backHit);
            HitEvent unused;
            Egg frontBounceOnly = Ram(noKnockback, 0f, out unused);
            Egg backBounceOnly = Ram(noKnockback, 180f, out unused);

            Assert.AreEqual(0.5f * backHit.DamageToA, frontHit.DamageToA, Tolerance, "The front hit is the guarded one");

            // The knockback pushes the player along -Normal, away from the enemy, on top of the same bounce.
            float frontKnock = frontBounceOnly.Velocity.x - front.Velocity.x;
            float backKnock = backBounceOnly.Velocity.x - back.Velocity.x;
            Assert.AreEqual(0.12f * frontHit.DamageToA, frontKnock, Tolerance, "KnockbackPerDamage times the guarded damage");
            Assert.AreEqual(0.12f * backHit.DamageToA, backKnock, Tolerance);
            Assert.AreEqual(0.5f * backKnock, frontKnock, Tolerance);

            Assert.AreEqual(0.02f * frontHit.DamageToA, front.StunLeft, Tolerance, "StunPerDamage times the guarded damage");
            Assert.AreEqual(0.02f * backHit.DamageToA, back.StunLeft, Tolerance);
            Assert.AreEqual(0.5f * back.StunLeft, front.StunLeft, Tolerance);
            Assert.Less(front.StunLeft, back.StunLeft);
        }

        [TestCase(0f, true)]
        [TestCase(30f, true)]
        [TestCase(90f, false)]
        [TestCase(180f, false)]
        public void Steering_TowardTheEnemy_TurnsTheGuardToIt(float steerDegrees, bool guarded)
        {
            // Zero acceleration: the steering turns the look but not the motion, so the ram stays the standard one.
            ArenaSim sim = new ArenaSim(GuardConfig());
            EventLog log = new EventLog(sim);
            EggStats stats = SimTestUtil.Stats();
            stats.Acceleration = 0f;
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, stats);
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.95f, 0f), new Vector2(-8f, 0f), SimTestUtil.Stats());
            player.Control.Steer = Dir(steerDegrees);

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count);
            Assert.AreSame(player, log.Hits[0].A);
            Assert.AreEqual(guarded ? 0.5f * StandingTakes : StandingTakes, log.Hits[0].DamageToA, Tolerance);
            Assert.AreEqual(guarded, log.Hits[0].GuardedA);
            Assert.IsTrue(sim.StateIntact, "Nothing was written from outside: the sim turned the look itself");
        }

        // ---- What the guard never covers ----

        [Test]
        public void Hammer_HitsAreNeverGuarded_NorMarkedGuarded()
        {
            // An enemy with the Carrot Smash swings at the player, which looks straight at it.
            ArenaSim sim = new ArenaSim(GuardConfig());
            EventLog log = new EventLog(sim);
            Egg swinger = sim.Spawn(EggKind.Chaser, Team.Enemy, SimTestUtil.AbilityStats(), Vector2.zero, Vector2.zero, null, 1);
            swinger.Facing = new Vector2(1f, 0f);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats());
            AssertLook(-1f, 0f, player, "At rest east of the middle, the player looks at the swinger");
            swinger.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.HammerHits.Count);
            HitEvent hit = log.HammerHits[0];
            Assert.AreSame(player, hit.B);
            Assert.AreEqual(45f, hit.DamageToB, Tolerance, "AbilityDamage times ImpactDamage, uncut");
            Assert.AreEqual(55f, player.Shell, Tolerance);
            Assert.IsFalse(hit.GuardedA);
            Assert.IsFalse(hit.GuardedB);

            // And the player's own hammer on an enemy right in front of it.
            ArenaSim second = new ArenaSim(GuardConfig());
            EventLog secondLog = new EventLog(second);
            Egg user = second.Spawn(EggKind.Player, Team.Player, SimTestUtil.AbilityStats(), Vector2.zero, Vector2.zero, null, 1);
            user.Facing = new Vector2(1f, 0f);
            user.Look = new Vector2(1f, 0f);
            SimTestUtil.SpawnEnemy(second, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats());
            user.Control.Ability = true;

            second.Step();

            Assert.AreEqual(1, secondLog.HammerHits.Count);
            Assert.AreEqual(45f, secondLog.HammerHits[0].DamageToB, Tolerance);
            Assert.IsFalse(secondLog.HammerHits[0].GuardedA);
            Assert.IsFalse(secondLog.HammerHits[0].GuardedB);
        }

        [TestCase(0f)]
        [TestCase(180f)]
        public void WallSlam_DoesNotCareWhereThePlayerLooks(float lookDegrees)
        {
            // A guard all around (360 degrees) covers every egg that hits the player, but never the rim.
            ArenaConfig config = GuardConfig(360f, 0.5f);
            config.ArenaRadius = 8f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(7.4f, 0f), new Vector2(12f, 0f), SimTestUtil.Stats());
            player.Look = Dir(lookDegrees);

            sim.Step();

            float expected = (12f - config.WallSlamMinSpeed) * config.WallSlamDamagePerSpeed;
            Assert.AreEqual(1, log.WallSlams.Count);
            Assert.AreEqual(expected, log.WallSlams[0].Damage, Tolerance);
            Assert.AreEqual(100f - expected, player.Shell, Tolerance);
        }

        [Test]
        public void Shockwave_DoesNotCareWhereThePlayerLooks()
        {
            // An enemy crushes the player's teammate a few meters away, and its crush shockwave reaches the player,
            // whose guard covers every direction.
            ArenaSim sim = new ArenaSim(GuardConfig(360f, 0.5f));
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg buddy = sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.Stats(1f, 0.5f, 1f), new Vector2(3f, 0f), Vector2.zero, null);
            EggStats bomberStats = SimTestUtil.Stats();
            bomberStats.CrushShockwaveRadius = 4f;
            sim.Spawn(EggKind.Chaser, Team.Enemy, bomberStats, new Vector2(3.95f, 0f), new Vector2(-10f, 0f), null);

            sim.Step();

            Assert.IsFalse(buddy.Alive, "The enemy crushed the teammate");
            Assert.AreEqual(1, log.Shockwaves.Count, "and its shockwave went off");
            Assert.AreEqual(100f - sim.Config.ShockwaveDamage, player.Shell, Tolerance, "The full shockwave damage");
        }

        [Test]
        public void DamageCall_IsNeverGuarded()
        {
            ArenaSim sim = new ArenaSim(GuardConfig(360f, 0.5f));
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 3f), Vector2.zero, SimTestUtil.Stats());
            AssertLook(0f, 1f, player, "The player looks straight at the enemy");

            sim.Damage(player, 10f, enemy, CrushCause.Impact);

            Assert.AreEqual(90f, player.Shell, Tolerance);
        }

        // ---- Egg.Look ----

        [Test]
        public void Look_StartsAsTheSpawnFacing()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg moving = SimTestUtil.SpawnPlayer(sim, new Vector2(-10f, 0f), new Vector2(0f, 3f), SimTestUtil.Stats());
            Egg resting = SimTestUtil.SpawnEnemy(sim, new Vector2(10f, 0f), Vector2.zero, SimTestUtil.Stats());
            Egg centered = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            Assert.AreEqual(moving.Facing, moving.Look);
            AssertLook(0f, 1f, moving, "Along the starting velocity");
            Assert.AreEqual(resting.Facing, resting.Look);
            AssertLook(-1f, 0f, resting, "At rest, toward the middle");
            Assert.AreEqual(centered.Facing, centered.Look);
            AssertLook(0f, 1f, centered, "At rest in the middle");
            Assert.IsTrue(sim.StateIntact);
        }

        [Test]
        public void Look_FollowsTheSteering_AndKeepsItsDirectionWhenTheSteeringStops()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            egg.Control.Steer = new Vector2(1f, 0f);
            sim.Step();
            AssertLook(1f, 0f, egg, "Full throttle to the right");

            egg.Control.Steer = new Vector2(0f, -0.5f);
            sim.Step();
            AssertLook(0f, -1f, egg, "Half throttle down: still a unit vector");

            egg.Control.Steer = new Vector2(-3f, 4f);
            sim.Step();
            AssertLook(-0.6f, 0.8f, egg, "Longer than full throttle: only the direction counts");

            egg.Control.Steer = new Vector2(0.05f, 0f);
            sim.Step();
            AssertLook(-0.6f, 0.8f, egg, "Steering too light to count leaves it alone");

            egg.Control.Steer = Vector2.zero;
            SimTestUtil.Steps(sim, 30);
            AssertLook(-0.6f, 0.8f, egg, "No steering leaves it alone");
            Assert.IsTrue(sim.StateIntact);
        }

        [Test]
        public void Look_IsNotTurnedByDrifting()
        {
            // The egg coasts upward. One step of steering to the right turns the look, while the travel stays mostly upward.
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, new Vector2(0f, 3f), SimTestUtil.Stats());
            AssertLook(0f, 1f, egg, "At spawn, along the starting velocity");

            egg.Control.Steer = new Vector2(1f, 0f);
            sim.Step();
            egg.Control.Steer = Vector2.zero;
            SimTestUtil.Steps(sim, 60);

            AssertLook(1f, 0f, egg, "Where the steering left it");
            Assert.Greater(egg.Speed, 2.5f, "The egg still drifts");
            Assert.Greater(egg.Facing.y, 0.9f, "Facing follows the travel, mostly upward, but the look does not");
        }

        [Test]
        public void Look_IsNotTurnedByKnockback()
        {
            // The standard ram from the +x side with knockback on, while the player looks up and never steers.
            ArenaConfig config = GuardConfig();
            config.KnockbackPerDamage = 0.12f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.95f, 0f), new Vector2(-8f, 0f), SimTestUtil.Stats());
            AssertLook(0f, 1f, player, "At rest in the middle, the look starts upward");

            SimTestUtil.Steps(sim, 30);

            Assert.IsTrue(log.Hits[0].Damaging, "The ram hurt");
            Assert.Less(player.Velocity.x, -8f, "and knocked the player away to the left");
            Assert.AreEqual(-1f, player.Facing.x, Tolerance, "Facing follows the knock");
            AssertLook(0f, 1f, player, "The look does not");
        }

        [Test]
        public void Look_FollowsTheSteeringAskedFor_EvenWhileAStunWeakensIt()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.StunSteerMult = 0.2f;
            ArenaSim sim = new ArenaSim(config);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            egg.StunLeft = 1f;
            // 0.3 of throttle asked for, of which the stun leaves 0.06: too light to turn anything on its own.
            egg.Control.Steer = new Vector2(0.3f, 0f);

            sim.Step();

            Assert.IsTrue(egg.IsStunned);
            Assert.AreEqual(0.3f * 0.2f * 30f * SimTestUtil.Dt, egg.Velocity.x, Tolerance, "The push is weak");
            AssertLook(1f, 0f, egg, "but the look turns all the same");
        }

        [Test]
        public void Look_TurnsToTheDashDirection_WhenADashStarts()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.DasherStats());
            egg.Control.Steer = new Vector2(1f, 0f);
            egg.Control.Dash = true;
            egg.Control.DashDir = new Vector2(0f, -2f);

            sim.Step();

            Assert.AreEqual(1, log.Dashes.Count);
            AssertLook(0f, -1f, egg, "The dash direction, not the steering");
            Assert.AreEqual(log.Dashes[0].Direction, egg.Look);

            // With the steering let go, the look stays on the dash direction through the dash and after it.
            egg.Control.Steer = Vector2.zero;
            SimTestUtil.Steps(sim, SimTestUtil.StepsFor(0.5f));
            Assert.IsFalse(egg.IsDashing);
            AssertLook(0f, -1f, egg, "After the dash");
            Assert.IsTrue(sim.StateIntact);
        }

        [TestCase(float.NaN, 1f)]
        [TestCase(float.PositiveInfinity, 0f)]
        [TestCase(0f, 0f)]
        public void Look_ThatIsBroken_GuardsNothing_AndTheSafetyNetRepairsIt(float x, float y)
        {
            ArenaSim sim = new ArenaSim(GuardConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.95f, 0f), new Vector2(-8f, 0f), SimTestUtil.Stats());
            player.Look = new Vector2(x, y);

            sim.Step();

            Assert.AreEqual(StandingTakes, log.Hits[0].DamageToA, Tolerance);
            Assert.IsFalse(log.Hits[0].GuardedA);
            AssertLook(0f, 1f, player, "Repaired the way a broken Facing is");
        }

        [Test]
        public void Look_OfTheWrongLength_IsMadeUnitAgain_KeepingItsDirection()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            egg.Look = new Vector2(3f, -4f);

            sim.Step();

            AssertLook(0.6f, -0.8f, egg, "Same direction, unit length");
        }
    }
}
