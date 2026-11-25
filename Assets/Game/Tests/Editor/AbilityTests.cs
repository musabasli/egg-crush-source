using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace EasterGame.Tests
{
    /// <summary>
    /// The Carrot Smash. Unless a test says otherwise: a 0.5 s swing of one full turn (30 steps of 12 degrees),
    /// 3 m reach, 45 damage, 8 s cooldown, and the user spins clockwise (SpinDir +1), so the hammer angle shrinks.
    /// </summary>
    public class AbilityTests
    {
        private const float Tolerance = 1e-4f;
        private const float StepAngle = 2f * Mathf.PI / 30f;

        private static ArenaSim NewSim(out EventLog log)
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            log = new EventLog(sim);
            return sim;
        }

        private static Egg SpawnUser(ArenaSim sim, Vector2 facing, int spinDir)
        {
            Egg user = sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.AbilityStats(), Vector2.zero, Vector2.zero, null, spinDir);
            user.Facing = facing;
            return user;
        }

        /// <summary>An enemy that hardly moves when hit (very heavy) and never breaks.</summary>
        private static Egg SpawnPost(ArenaSim sim, Vector2 position, float radius = 0.5f)
        {
            return SimTestUtil.SpawnEnemy(sim, position, Vector2.zero, SimTestUtil.Stats(1e4f, radius, 1e6f));
        }

        private static Vector2 AtBearing(float degrees, float distance)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * distance;
        }

        // ---- Start, sweep, cooldown, buffer ----

        [Test]
        public void Start_RaisesAbilityStarted_AndSetsUpTheSwing()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.AbilityStarts.Count);
            AbilityEvent started = log.AbilityStarts[0];
            Assert.AreSame(user, started.Egg);
            Assert.AreEqual(Vector2.zero, started.Position);
            Assert.AreEqual(3f, started.Radius, Tolerance);
            Assert.AreEqual(sim.Config.AbilityDuration, started.Duration, Tolerance);
            Assert.AreEqual(0f, started.StartAngle, Tolerance, "Starts at Facing");
            Assert.AreEqual(-1, started.Direction, "A clockwise egg swings clockwise: the angle shrinks");

            Assert.IsTrue(user.IsUsingAbility);
            Assert.AreEqual(sim.Config.AbilityDuration, user.AbilityTimeLeft, Tolerance);
            Assert.AreEqual(8f, user.AbilityCooldownLeft, Tolerance, "The cooldown starts with the swing");
            Assert.AreEqual(1f, user.AbilityCooldown01, Tolerance);
            Assert.IsFalse(user.Control.Ability, "The request is consumed");
            Assert.AreEqual(0f, SimTestUtil.AngleDelta(user.AbilityAngle, -StepAngle), Tolerance, "One step of the sweep is done");
        }

        [Test]
        public void Start_CounterclockwiseEgg_SwingsTheOtherWay()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(0f, 1f), -1);
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.AbilityStarts[0].Direction);
            Assert.AreEqual(Mathf.PI / 2f, log.AbilityStarts[0].StartAngle, Tolerance);
            Assert.AreEqual(0f, SimTestUtil.AngleDelta(user.AbilityAngle, Mathf.PI / 2f + StepAngle), Tolerance);
        }

        [TestCase(1f)]
        [TestCase(2f)]
        public void Sweep_CoversAbilityTurnsInAbilityDuration_ThenEndsOnce(float turns)
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.AbilityTurns = turns;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg user = SpawnUser(sim, new Vector2(0f, 1f), 1);
            user.Control.Ability = true;
            int steps = SimTestUtil.StepsFor(config.AbilityDuration);
            float start = Mathf.PI / 2f;

            for (int k = 1; k <= steps; k++)
            {
                sim.Step();
                float expected = start - 2f * Mathf.PI * turns * k / steps;
                Assert.AreEqual(0f, SimTestUtil.AngleDelta(user.AbilityAngle, expected), 1e-3f, "Hammer angle at step " + k);
                Assert.LessOrEqual(Mathf.Abs(user.AbilityAngle), Mathf.PI + Tolerance, "Wrapped like Mathf.Atan2");
                Assert.IsTrue(user.IsUsingAbility, "Still swinging at step " + k);
            }

            Assert.AreEqual(0, log.AbilityEnds.Count);
            sim.Step();
            Assert.IsFalse(user.IsUsingAbility);
            Assert.AreEqual(1, log.AbilityEnds.Count);
            Assert.AreSame(user, log.AbilityEnds[0]);

            SimTestUtil.Steps(sim, 60);
            Assert.AreEqual(1, log.AbilityEnds.Count, "AbilityEnded is raised once per swing");
        }

        [Test]
        public void Cooldown_BlocksANewSwing_UntilItRunsOut()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);

            user.Control.Ability = true;
            sim.Step();                       // tick 1: swing, 8 s cooldown
            SimTestUtil.Steps(sim, 98);       // ticks 2..99
            user.Control.Ability = true;
            sim.Step();                       // tick 100: far too early, the buffer runs out long before
            SimTestUtil.Steps(sim, 380);      // ticks 101..480
            Assert.AreEqual(1, log.AbilityStarts.Count);
            Assert.Greater(user.AbilityCooldownLeft, 0f);

            user.Control.Ability = true;
            sim.Step();                       // tick 481: exactly 8 s after the first swing
            Assert.AreEqual(2, log.AbilityStarts.Count);
        }

        [Test]
        public void Request_DuringTheCooldown_IsRememberedForDashBuffer()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            user.Control.Ability = true;
            sim.Step();                       // tick 1
            SimTestUtil.Steps(sim, 474);      // ticks 2..475
            user.Control.Ability = true;
            sim.Step();                       // tick 476: 0.083 s of cooldown left, buffered
            SimTestUtil.Steps(sim, 4);        // ticks 477..480
            Assert.AreEqual(1, log.AbilityStarts.Count);
            sim.Step();                       // tick 481: the remembered request fires on its own
            Assert.AreEqual(2, log.AbilityStarts.Count);

            EventLog lateLog;
            ArenaSim late = NewSim(out lateLog);
            Egg early = SpawnUser(late, new Vector2(1f, 0f), 1);
            early.Control.Ability = true;
            late.Step();                      // tick 1
            SimTestUtil.Steps(late, 468);     // ticks 2..469
            early.Control.Ability = true;
            late.Step();                      // tick 470: 0.18 s left, longer than the 0.15 s buffer
            SimTestUtil.Steps(late, 20);
            Assert.AreEqual(1, lateLog.AbilityStarts.Count, "The request was forgotten before the cooldown ended");
        }

        [Test]
        public void Request_WhileSwinging_StartsTheNextSwingWhenThisOneEnds()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            EggStats stats = SimTestUtil.AbilityStats();
            stats.AbilityCooldown = 0.2f;
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, Vector2.zero, Vector2.zero, null, 1);

            user.Control.Ability = true;
            sim.Step();                       // tick 1: a 0.5 s swing with only a 0.2 s cooldown
            SimTestUtil.Steps(sim, 24);       // ticks 2..25
            user.Control.Ability = true;
            sim.Step();                       // tick 26: cooldown over, but a swing is running
            SimTestUtil.Steps(sim, 4);        // ticks 27..30
            Assert.AreEqual(1, log.AbilityStarts.Count);

            log.Reset();
            sim.Step();                       // tick 31: the first swing ends, the remembered request starts the next
            CollectionAssert.AreEqual(new[] { "AbilityEnded:1", "AbilityStarted:1" }, log.Order);
        }

        [Test]
        public void EggsWithoutTheAbility_IgnoreTheRequest()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg plain = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            EggStats negative = SimTestUtil.AbilityStats();
            negative.AbilityCooldown = -3f;
            Egg broken = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, negative);
            Assert.IsFalse(plain.HasAbility);
            Assert.IsFalse(broken.HasAbility);

            plain.Control.Ability = true;
            broken.Control.Ability = true;
            SimTestUtil.Steps(sim, 5);

            Assert.AreEqual(0, log.AbilityStarts.Count);
            Assert.IsFalse(plain.IsUsingAbility);
            Assert.IsFalse(broken.IsUsingAbility);
            Assert.AreEqual(0f, plain.AbilityCooldownLeft);
            Assert.IsFalse(plain.Control.Ability, "Consumed all the same");
        }

        [Test]
        public void ADashAndASwing_RunTogether_AndTheSwingStartsAlongTheDash()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            EggStats stats = SimTestUtil.DasherStats();
            stats.AbilityCooldown = 8f;
            stats.AbilityRadius = 3f;
            stats.AbilityDamage = 45f;
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, Vector2.zero, Vector2.zero, null, 1);
            user.Control.Dash = true;
            user.Control.DashDir = new Vector2(0f, -1f);
            user.Control.Ability = true;

            sim.Step();

            Assert.IsTrue(user.IsDashing);
            Assert.IsTrue(user.IsUsingAbility);
            Assert.AreEqual(-17f, user.Velocity.y, Tolerance);
            Assert.AreEqual(-Mathf.PI / 2f, log.AbilityStarts[0].StartAngle, Tolerance);
            Assert.Less(log.Order.IndexOf("Dashed:1"), log.Order.IndexOf("AbilityStarted:1"));
        }

        // ---- Hits ----

        [Test]
        public void EachEnemyInReach_IsHitExactlyOncePerSwing_EvenOverTwoTurns()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.AbilityTurns = 2f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg east = SpawnPost(sim, new Vector2(2f, 0f));
            Egg north = SpawnPost(sim, new Vector2(0f, 2.5f));
            Egg southwest = SpawnPost(sim, new Vector2(-1.5f, -1.5f));
            Egg friend = sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.Stats(), new Vector2(-2.5f, 0.5f), Vector2.zero, null);

            user.Control.Ability = true;
            SimTestUtil.Steps(sim, 31);

            Assert.AreEqual(1, log.HammerHitsOn(east));
            Assert.AreEqual(1, log.HammerHitsOn(north));
            Assert.AreEqual(1, log.HammerHitsOn(southwest));
            Assert.AreEqual(0, log.HammerHitsOn(friend), "Teammates are never hit");
            Assert.AreEqual(3, log.HammerHits.Count);
        }

        [Test]
        public void Hit_HappensInTheStepWhereTheHammerPassesTheEgg()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg south = SpawnPost(sim, new Vector2(0f, -2f));   // -90 degrees: between -84 and -96, step 8
            Egg north = SpawnPost(sim, new Vector2(0f, 2f));    // +90 = -270 degrees: between -264 and -276, step 23
            user.Control.Ability = true;

            float before = 0f;
            for (int k = 1; k <= 30; k++)
            {
                int hitsBefore = log.HammerHits.Count;
                sim.Step();
                float after = user.AbilityAngle;
                for (int h = hitsBefore; h < log.HammerHits.Count; h++)
                {
                    Egg target = log.HammerHits[h].B;
                    float bearing = SimTestUtil.Bearing(user.Position, target.Position);
                    // Clockwise: the hammer went from 'before' down to 'after' in this step and passed the bearing.
                    float passed = Mathf.Repeat(before - bearing, 2f * Mathf.PI);
                    float arc = Mathf.Repeat(before - after, 2f * Mathf.PI);
                    Assert.LessOrEqual(passed, arc + 1e-3f, "Egg " + target.Id + " was hit in step " + k + " but the hammer did not pass it");
                }

                before = after;
            }

            Assert.AreEqual(2, log.HammerHits.Count);
            Assert.AreSame(south, log.HammerHits[0].B);
            Assert.AreEqual(8, log.HammerHits[0].Tick);
            Assert.AreSame(north, log.HammerHits[1].B);
            Assert.AreEqual(23, log.HammerHits[1].Tick);
        }

        [Test]
        public void Reach_IsTheSwingRadiusPlusTheEggsOwnRadius()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg inside = SpawnPost(sim, new Vector2(3.45f, 0f));
            Egg outside = SpawnPost(sim, new Vector2(0f, 3.55f));
            Egg bigInside = SpawnPost(sim, new Vector2(-3.95f, 0f), 1f);
            Egg bigOutside = SpawnPost(sim, new Vector2(0f, -4.05f), 1f);
            user.Control.Ability = true;

            SimTestUtil.Steps(sim, 31);

            Assert.AreEqual(1, log.HammerHitsOn(inside), "3.45 is within 3 + 0.5");
            Assert.AreEqual(0, log.HammerHitsOn(outside), "3.55 is beyond 3 + 0.5");
            Assert.AreEqual(1, log.HammerHitsOn(bigInside), "3.95 is within 3 + 1");
            Assert.AreEqual(0, log.HammerHitsOn(bigOutside), "4.05 is beyond 3 + 1");
        }

        [Test]
        public void Hit_RemovesAbilityDamageTimesImpactDamage_AndRaisesAMarkedHit()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            EggStats stats = SimTestUtil.AbilityStats();
            stats.AbilityDamage = 20f;
            stats.ImpactDamage = 1.5f;
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, Vector2.zero, Vector2.zero, null, 1);
            user.Facing = new Vector2(1f, 0f);
            Egg target = SimTestUtil.SpawnEnemy(sim, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats());
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.HammerHits.Count);
            HitEvent hit = log.HammerHits[0];
            Assert.IsTrue(hit.ByAbility);
            Assert.AreSame(user, hit.A);
            Assert.AreSame(target, hit.B);
            Assert.AreEqual(30f, hit.DamageToB, Tolerance);
            Assert.AreEqual(0f, hit.DamageToA);
            Assert.AreEqual(0f, hit.ClosingSpeed);
            Assert.AreEqual(1f, hit.Intensity01);
            Assert.IsTrue(hit.Damaging);
            Assert.AreEqual(1, hit.Tick);
            Assert.AreEqual(1f, hit.Normal.x, Tolerance);
            Assert.AreEqual(0f, hit.Normal.y, Tolerance);
            Assert.AreEqual(1.5f, hit.Point.x, Tolerance, "On the egg's edge facing the user");
            Assert.AreEqual(0f, hit.Point.y, Tolerance);
            Assert.AreEqual(70f, target.Shell, Tolerance);
        }

        [Test]
        public void Hit_ThrowsTheEggStraightAway_AtKnockbackOverRootMass()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg target = SimTestUtil.SpawnEnemy(sim, new Vector2(2f, -0.3f), new Vector2(-5f, -3f), SimTestUtil.Stats(4f, 0.5f, 1000f));
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.HammerHits.Count, "Hit in the first step");
            Vector2 away = (target.Position - user.Position).normalized;
            Assert.AreEqual(13f / 2f, target.Speed, Tolerance, "AbilityKnockback 13 over the square root of mass 4");
            Assert.AreEqual(away.x, target.Velocity.normalized.x, Tolerance);
            Assert.AreEqual(away.y, target.Velocity.normalized.y, Tolerance);
        }

        [Test]
        public void Hit_StunsAndLaunches_WithTheUserAsLauncher_SoItsCrushesCreditTheUser()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg thrown = SimTestUtil.SpawnEnemy(sim, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));
            Egg victim = SimTestUtil.SpawnEnemy(sim, new Vector2(6f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 5f));
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(sim.Config.AbilityStun, thrown.StunLeft, Tolerance);
            Assert.IsTrue(thrown.IsLaunched);
            Assert.AreSame(user, thrown.LastAttacker);
            CollectionAssert.Contains(log.Launches, thrown);

            SimTestUtil.Steps(sim, 20);

            Assert.IsFalse(victim.Alive);
            Assert.AreEqual(1, log.Crushes.Count);
            Assert.AreSame(victim, log.Crushes[0].Victim);
            Assert.AreSame(thrown, log.Crushes[0].Killer);
            Assert.AreSame(user, log.Crushes[0].Credit, "The launcher gets the credit");
        }

        [Test]
        public void Crush_ByTheHammer_HasCauseAbility_AndCreditsTheUser()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            SimTestUtil.SpawnEnemy(sim, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 10f));
            user.Control.Ability = true;

            sim.Step();

            CollectionAssert.AreEqual(new[] { "Spawned:1", "Spawned:2", "AbilityStarted:1", "Hammer:1-2", "Crushed:2", "Removed:2" }, log.Order);
            CrushEvent crush = log.Crushes[0];
            Assert.AreEqual(CrushCause.Ability, crush.Cause);
            Assert.AreSame(user, crush.Killer);
            Assert.AreSame(user, crush.Credit);
            Assert.AreEqual(0, crush.ChainDepth);
            Assert.Greater(crush.Velocity.x, 0f, "The pieces fly away from the user");
        }

        [Test]
        public void Events_StartHitAndLaunch_ThenOneAbilityEndedWhenTheTimeRunsOut()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            SimTestUtil.SpawnEnemy(sim, new Vector2(2f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));
            log.Reset();
            user.Control.Ability = true;

            sim.Step();
            CollectionAssert.AreEqual(new[] { "AbilityStarted:1", "Hammer:1-2", "Launched:2" }, log.Order);

            log.Reset();
            SimTestUtil.Steps(sim, 29);
            Assert.AreEqual(0, log.Order.Count);
            sim.Step();
            CollectionAssert.AreEqual(new[] { "AbilityEnded:1" }, log.Order);
        }

        // ---- The hit rule for eggs that move ----

        [Test]
        public void EggEnteringReach_AheadOfTheHammer_IsHitWhenTheHammerArrives()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg late = SpawnPost(sim, new Vector2(0f, 50f));
            user.Control.Ability = true;
            SimTestUtil.Steps(sim, 3);                // the hammer is at -36 degrees

            late.Position = AtBearing(-200f, 2f);     // not swept yet
            SimTestUtil.Steps(sim, 27);

            Assert.AreEqual(1, log.HammerHitsOn(late));
            Assert.AreEqual(17, log.HammerHits[0].Tick, "-200 degrees lies between -192 and -204: step 17");
        }

        [Test]
        public void EggEnteringReach_BehindTheHammer_IsSafeForTheRestOfASingleTurn()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg late = SpawnPost(sim, new Vector2(0f, 50f));
            user.Control.Ability = true;
            SimTestUtil.Steps(sim, 5);                // the hammer is at -60 degrees

            late.Position = AtBearing(-20f, 2f);      // swept in step 2 already
            SimTestUtil.Steps(sim, 26);

            Assert.IsFalse(user.IsUsingAbility);
            Assert.AreEqual(0, log.HammerHitsOn(late));
        }

        [Test]
        public void EggMovingAgainstTheSweep_CannotSlipPastTheHammer()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Egg runner = SimTestUtil.SpawnEnemy(sim, new Vector2(0f, 50f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));
            user.Control.Ability = true;
            SimTestUtil.Steps(sim, 4);                // the hammer is at -48 degrees

            // 15 degrees ahead of the hammer and running counterclockwise at about 20 degrees a step: in step 5
            // the hammer goes from -48 to -60 while the egg goes from -63 to about -44. The egg starts the step
            // beyond the hammer's arc and ends it behind the hammer, so only a check that follows both through
            // the step sees them cross.
            float start = -63f * Mathf.Deg2Rad;
            runner.Position = AtBearing(-63f, 2f);
            float speed = 2f * (20f * Mathf.Deg2Rad) / SimTestUtil.Dt;
            runner.Velocity = new Vector2(-Mathf.Sin(start), Mathf.Cos(start)) * speed;

            sim.Step();

            float endBearing = SimTestUtil.Bearing(user.Position, runner.Position);
            Assert.Less(start, -60f * Mathf.Deg2Rad, "It started the step beyond the hammer's arc for that step");
            Assert.Greater(endBearing, -48f * Mathf.Deg2Rad, "and ended it behind the hammer");
            Assert.AreEqual(1, log.HammerHitsOn(runner));
            Assert.AreEqual(5, log.HammerHits[0].Tick);
        }

        // ---- Armor ----

        [Test]
        public void Armor_ARamCostsNothing_AndAddsNoKnockbackOrStun_ButTheUserStillBounces()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.StunPerDamage = 0.02f;
            config.KnockbackPerDamage = 0.12f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            EggStats stats = SimTestUtil.AbilityStats();
            stats.AbilityRadius = 0.01f;            // keep the hammer itself out of this test
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, Vector2.zero, Vector2.zero, null, 1);
            Egg rammer = SimTestUtil.SpawnEnemy(sim, new Vector2(-0.95f, 0f), new Vector2(20f, 0f), SimTestUtil.Stats(1f, 0.5f, 1000f));
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count);
            Assert.AreEqual(0f, log.Hits[0].DamageToA, "The swinging egg loses nothing");
            Assert.Greater(log.Hits[0].DamageToB, 0f, "It still hurts the rammer");
            Assert.AreEqual(100f, user.Shell);
            Assert.AreEqual(0f, user.StunLeft);
            Assert.IsNull(user.LastAttacker);
            Assert.AreEqual(18.5f, user.Velocity.x, 1e-3f, "Only the bounce: (1 + 0.85) * 20 / 2, no knockback on top");
            Assert.Less(rammer.Shell, 1000f);
        }

        [Test]
        public void Armor_AWallSlamCostsNothing_ButTheUserStillBounces()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            config.StunPerDamage = 0.02f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            EggStats stats = SimTestUtil.AbilityStats();
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, new Vector2(7.3f, 0f), new Vector2(20f, 0f), null, 1);
            user.Control.Ability = true;

            sim.Step();

            Assert.AreEqual(1, log.WallSlams.Count);
            Assert.AreEqual(0f, log.WallSlams[0].Damage);
            Assert.AreEqual(100f, user.Shell);
            Assert.AreEqual(0f, user.StunLeft);
            Assert.AreEqual(-20f * config.RimRestitution, user.Velocity.x, 1e-3f);
        }

        [Test]
        public void Armor_AShockwavePassesOverTheSwingingEgg()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            EggStats stats = SimTestUtil.AbilityStats();
            stats.AbilityRadius = 0.01f;
            Egg user = sim.Spawn(EggKind.Player, Team.Player, stats, Vector2.zero, Vector2.zero, null, 1);
            Egg buddy = sim.Spawn(EggKind.Player, Team.Player, SimTestUtil.Stats(1f, 0.5f, 1f), new Vector2(3f, 0f), Vector2.zero, null);
            EggStats bomberStats = SimTestUtil.Stats();
            bomberStats.CrushShockwaveRadius = 4f;
            sim.Spawn(EggKind.Chaser, Team.Enemy, bomberStats, new Vector2(3.95f, 0f), new Vector2(-10f, 0f), null);
            user.Control.Ability = true;

            sim.Step();

            Assert.IsFalse(buddy.Alive, "The enemy crushed the teammate");
            Assert.AreEqual(1, log.Shockwaves.Count, "and its shockwave went off right next to the user");
            Assert.AreEqual(Vector2.zero, user.Velocity, "No push");
            Assert.AreEqual(100f, user.Shell, "No damage");
        }

        [Test]
        public void Armor_TheExplicitDamageCallStillGetsThrough_ButStunsNothing()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.StunPerDamage = 0.02f;
            ArenaSim sim = new ArenaSim(config);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            user.Control.Ability = true;
            sim.Step();

            sim.Damage(user, 10f, null, CrushCause.Impact);

            Assert.AreEqual(90f, user.Shell, Tolerance);
            Assert.AreEqual(0f, user.StunLeft);
        }

        // ---- AbilityEnded when the user leaves ----

        [Test]
        public void AbilityEnded_WhenTheUserIsCrushedMidSwing()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            user.Control.Ability = true;
            sim.Step();
            log.Reset();

            sim.Damage(user, 1000f, null, CrushCause.Impact);

            CollectionAssert.AreEqual(new[] { "Crushed:1", "AbilityEnded:1", "Removed:1" }, log.Order);
            Assert.IsFalse(user.IsUsingAbility);
            SimTestUtil.Steps(sim, 40);
            Assert.AreEqual(1, log.AbilityEnds.Count);
        }

        [Test]
        public void AbilityEnded_WhenTheUserIsDespawnedMidSwing()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            user.Control.Ability = true;
            sim.Step();
            log.Reset();

            sim.Despawn(user);

            CollectionAssert.AreEqual(new[] { "AbilityEnded:1", "Removed:1" }, log.Order);
            Assert.IsFalse(user.IsUsingAbility);
        }

        [Test]
        public void AbilityEnded_OnClear_AndNoSwingSurvivesIt()
        {
            EventLog log;
            ArenaSim sim = NewSim(out log);
            Egg user = SpawnUser(sim, new Vector2(1f, 0f), 1);
            SpawnPost(sim, new Vector2(20f, 0f));
            user.Control.Ability = true;
            sim.Step();
            log.Reset();

            sim.Clear();

            CollectionAssert.AreEqual(new[] { "AbilityEnded:1", "Removed:1", "Removed:2" }, log.Order);
            Assert.IsFalse(user.IsUsingAbility);

            Egg next = SpawnUser(sim, new Vector2(1f, 0f), 1);
            Assert.IsFalse(next.IsUsingAbility);
            Assert.AreEqual(0f, next.AbilityCooldownLeft);
            next.Control.Ability = true;
            sim.Step();
            Assert.IsTrue(next.IsUsingAbility, "A fresh egg swings at once");
            Assert.AreEqual(1, log.AbilityStarts.Count);
        }

        // ---- Whole runs ----

        /// <summary>The player keeps swinging (0.6 s cooldown) at heavy, unbreakable enemies that keep coming back.</summary>
        private static ArenaSim BuildHammerBrawl()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            EggStats player = EggPresets.Player();
            player.MaxShell = 1e6f;
            player.AbilityCooldown = 0.6f;
            ChaseBrain playerBrain = new ChaseBrain(Team.Enemy);
            playerBrain.UseAbility = true;
            sim.Spawn(EggKind.Player, Team.Player, player, Vector2.zero, Vector2.zero, playerBrain, 1);
            for (int i = 0; i < 4; i++)
            {
                EggStats enemy = EggPresets.Chaser();
                enemy.MaxShell = 1e6f;
                Vector2 position = AtBearing(i * 90f + 20f, 5f);
                sim.Spawn(EggKind.Chaser, Team.Enemy, enemy, position, Vector2.zero, new ChaseBrain(Team.Player), i % 2 == 0 ? 1 : -1);
            }

            return sim;
        }

        [Test]
        public void TwoRunsWithSwings_ProduceIdenticalState()
        {
            ArenaSim first = BuildHammerBrawl();
            EventLog firstLog = new EventLog(first);
            ArenaSim second = BuildHammerBrawl();
            EventLog secondLog = new EventLog(second);

            for (int i = 0; i < 900; i++)
            {
                first.Step();
                second.Step();
            }

            Assert.Greater(firstLog.AbilityStarts.Count, 3, "The hammer swung again and again");
            Assert.Greater(firstLog.HammerHits.Count, 3, "and hit things");
            Assert.AreEqual(SimTestUtil.Snapshot(first, firstLog), SimTestUtil.Snapshot(second, secondLog));
        }

        [Test]
        [Category("UnityOnly")]
        public void StepsWithSwings_DoNotAllocate_AfterWarmUp()
        {
            ArenaSim sim = BuildHammerBrawl();
            EventCounter counter = new EventCounter(sim);
            for (int i = 0; i < 120; i++)
            {
                sim.Step();
            }

            int swingsBefore = counter.AbilityStarts;
            Assert.That(() =>
            {
                for (int i = 0; i < 240; i++)
                {
                    sim.Step();
                }
            }, Is.Not.AllocatingGCMemory());

            Assert.Greater(counter.AbilityStarts, swingsBefore, "The hammer swung during the measured steps");
        }
    }
}
