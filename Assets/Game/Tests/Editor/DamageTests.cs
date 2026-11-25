using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    public class DamageTests
    {
        private const float Tolerance = 1e-3f;

        // The standard hit used below: a player at 8 m/s runs into a resting enemy, both mass 1.
        // closing 8, pool (8 - 3) * 1.5 = 7.5, weights 1 * (8 + 1) = 9 and 1 * (0 + 1) = 1, share 0.9.
        private const float StandardToEnemy = 7.5f * 2f * 0.9f;   // 13.5
        private const float StandardToPlayer = 7.5f * 2f * 0.1f;  // 1.5

        private static void SetUpStandardHit(Egg player, Egg enemy)
        {
            player.Position = new Vector2(-0.45f, 0f);
            player.Velocity = new Vector2(8f, 0f);
            enemy.Position = new Vector2(0.5f, 0f);
            enemy.Velocity = Vector2.zero;
        }

        private static void MoveApart(Egg player, Egg enemy)
        {
            player.Position = new Vector2(-20f, 0f);
            player.Velocity = Vector2.zero;
            enemy.Position = new Vector2(20f, 0f);
            enemy.Velocity = Vector2.zero;
        }

        [Test]
        public void Split_FasterEggDealsMoreAndTakesLess()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count);
            HitEvent hit = log.Hits[0];
            Assert.AreSame(player, hit.A);
            Assert.AreSame(enemy, hit.B);
            Assert.IsTrue(hit.Damaging);
            Assert.AreEqual(8f, hit.ClosingSpeed, Tolerance);
            Assert.AreEqual(StandardToEnemy, hit.DamageToB, Tolerance);
            Assert.AreEqual(StandardToPlayer, hit.DamageToA, Tolerance);
            Assert.Greater(hit.DamageToB, hit.DamageToA);
            Assert.AreEqual(1f, hit.Normal.x, Tolerance);
            Assert.AreEqual(8f / sim.Config.HitIntensitySpeed, hit.Intensity01, Tolerance);
            Assert.AreEqual(1, hit.Tick);
            Assert.AreEqual(0.5f, Vector2.Distance(hit.Point, player.Position), Tolerance);
            Assert.AreEqual(100f - StandardToEnemy, enemy.Shell, Tolerance);
            Assert.AreEqual(100f - StandardToPlayer, player.Shell, Tolerance);
            Assert.AreSame(player, enemy.LastAttacker);
            Assert.AreSame(enemy, player.LastAttacker);
        }

        [Test]
        public void Split_HeavierEggDealsMore()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats(2f));
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats(1f));

            sim.Step();

            // closing 10, pool 10.5, weights 2 * 6 = 12 and 1 * 6 = 6.
            HitEvent hit = log.Hits[0];
            Assert.AreEqual(10.5f * 2f * (2f / 3f), hit.DamageToB, Tolerance);
            Assert.AreEqual(10.5f * 2f * (1f / 3f), hit.DamageToA, Tolerance);
        }

        [Test]
        public void BelowMinImpact_NoDamage_ButABumpEvent()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(2.5f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count);
            Assert.IsFalse(log.Hits[0].Damaging);
            Assert.AreEqual(0f, log.Hits[0].DamageToA);
            Assert.AreEqual(0f, log.Hits[0].DamageToB);
            Assert.AreEqual(100f, player.Shell);
            Assert.AreEqual(100f, enemy.Shell);
            Assert.Greater(enemy.Velocity.x, 0f, "Still a bounce");
        }

        [Test]
        public void VerySlowTouch_RaisesNoHitEvent()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(1f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(0, log.Hits.Count);
            Assert.Greater(enemy.Velocity.x, 0f, "Still a bounce");
        }

        [Test]
        public void PairCooldown_BlocksTheSamePairWithinTheWindow()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));

            SetUpStandardHit(player, enemy);
            sim.Step();
            float afterFirst = enemy.Shell;
            Assert.AreEqual(1000f - StandardToEnemy, afterFirst, Tolerance);

            SetUpStandardHit(player, enemy);
            sim.Step();
            Assert.AreEqual(afterFirst, enemy.Shell, "Second hit inside PairHitCooldown");
            Assert.AreEqual(2, log.Hits.Count);
            Assert.IsFalse(log.Hits[1].Damaging);

            MoveApart(player, enemy);
            SimTestUtil.Steps(sim, SimTestUtil.StepsFor(sim.Config.PairHitCooldown));

            SetUpStandardHit(player, enemy);
            sim.Step();
            Assert.AreEqual(afterFirst - StandardToEnemy, enemy.Shell, Tolerance, "Cooldown over");
        }

        [Test]
        public void EnemyAgainstEnemy_IsPhysicsOnly()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            Egg a = SimTestUtil.SpawnEnemy(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats());
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(100f, a.Shell);
            Assert.AreEqual(100f, b.Shell);
            Assert.AreEqual(1, log.Hits.Count);
            Assert.IsFalse(log.Hits[0].Damaging);
            Assert.Less(a.Velocity.x, 0f);
            Assert.Greater(b.Velocity.x, 0f);
        }

        [Test]
        public void Launch_LaunchedEnemyCrushesAnotherEnemy_CreditGoesToTheLauncher()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.KnockbackPerDamage = 0.12f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(14f, 0f), SimTestUtil.Stats());
            Egg projectile = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));
            Egg target = SimTestUtil.SpawnEnemy(sim, new Vector2(3f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 10f));

            sim.Step();

            Assert.IsTrue(projectile.IsLaunched);
            Assert.GreaterOrEqual(projectile.Speed, config.LaunchSpeed);
            Assert.AreEqual(1, log.Launches.Count);
            Assert.AreSame(projectile, log.Launches[0]);
            Assert.IsFalse(player.IsLaunched, "The player is never launched");

            SimTestUtil.Steps(sim, 9);

            Assert.IsFalse(target.Alive);
            Assert.AreEqual(1, log.Crushes.Count);
            CrushEvent crush = log.Crushes[0];
            Assert.AreSame(target, crush.Victim);
            Assert.AreSame(projectile, crush.Killer);
            Assert.AreSame(player, crush.Credit);
            Assert.AreEqual(CrushCause.Impact, crush.Cause);
            Assert.AreEqual(0, crush.ChainDepth);

            HitEvent enemyHit = default(HitEvent);
            bool found = false;
            for (int i = 0; i < log.Hits.Count; i++)
            {
                if (log.Hits[i].A == projectile && log.Hits[i].B == target)
                {
                    enemyHit = log.Hits[i];
                    found = true;
                }
            }

            Assert.IsTrue(found, "The projectile hit the other enemy");
            Assert.IsTrue(enemyHit.Damaging);
            Assert.Greater(enemyHit.DamageToB, enemyHit.DamageToA);
            Assert.Greater(enemyHit.DamageToA, 0f, "Both eggs crack in a launched hit");
        }

        [Test]
        public void Launch_LaunchedEggNeverHurtsItsLaunchersTeam()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.KnockbackPerDamage = 0.12f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(14f, 0f), SimTestUtil.Stats());
            Egg projectile = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));

            sim.Step();
            Assert.IsTrue(projectile.IsLaunched);
            float playerShell = player.Shell;

            // Wait out the pair cooldown, then throw the still-launched egg back at the player.
            SimTestUtil.Steps(sim, SimTestUtil.StepsFor(config.PairHitCooldown));
            Assert.IsTrue(projectile.IsLaunched);
            projectile.Position = player.Position + new Vector2(0.95f, 0f);
            projectile.Velocity = new Vector2(-12f, 0f);
            float projectileShell = projectile.Shell;
            log.Reset();

            sim.Step();

            Assert.AreEqual(1, log.Hits.Count);
            Assert.AreEqual(0f, log.Hits[0].DamageToA, "No damage to the launcher's team");
            Assert.Greater(log.Hits[0].DamageToB, 0f, "The player still hurts the projectile");
            Assert.AreEqual(playerShell, player.Shell);
            Assert.Less(projectile.Shell, projectileShell);
        }

        [Test]
        public void PlayerHurtGrace_BlocksDamageRightAfterAHit()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.PlayerHurtGrace = 0.3f;
            ArenaSim sim = new ArenaSim(config);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg first = SimTestUtil.SpawnEnemy(sim, new Vector2(-0.95f, 0f), new Vector2(10f, 0f), SimTestUtil.Stats(1f, 0.5f, 1000f));
            Egg second = SimTestUtil.SpawnEnemy(sim, new Vector2(20f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));

            // closing 10, pool 10.5, the enemy carries 11 of 12 weight.
            float hard = 10.5f * 2f * (11f / 12f);
            sim.Step();
            Assert.AreEqual(100f - hard, player.Shell, Tolerance);

            player.Position = Vector2.zero;
            player.Velocity = Vector2.zero;
            first.Position = new Vector2(-20f, 0f);
            first.Velocity = Vector2.zero;
            second.Position = new Vector2(0.95f, 0f);
            second.Velocity = new Vector2(-10f, 0f);
            float secondShell = second.Shell;
            sim.Step();
            Assert.AreEqual(100f - hard, player.Shell, Tolerance, "Inside the hurt grace");
            Assert.Less(second.Shell, secondShell, "The player still deals damage during its grace");

            second.Position = new Vector2(20f, 0f);
            second.Velocity = Vector2.zero;
            SimTestUtil.Steps(sim, 18);

            player.Position = Vector2.zero;
            player.Velocity = Vector2.zero;
            second.Position = new Vector2(0.95f, 0f);
            second.Velocity = new Vector2(-10f, 0f);
            sim.Step();
            Assert.AreEqual(100f - 2f * hard, player.Shell, Tolerance, "Grace over");
        }

        [Test]
        public void SpawnGrace_NoDamageEitherWay_UntilItEnds()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.SpawnGrace = 0.5f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, SimTestUtil.Stats());

            SetUpStandardHit(player, enemy);
            sim.Step();
            Assert.AreEqual(100f, player.Shell);
            Assert.AreEqual(100f, enemy.Shell);
            Assert.IsFalse(log.Hits[0].Damaging);
            Assert.Greater(enemy.Velocity.x, 0f, "They still collide");

            MoveApart(player, enemy);
            SimTestUtil.Steps(sim, 30);

            SetUpStandardHit(player, enemy);
            sim.Step();
            Assert.AreEqual(100f - StandardToEnemy, enemy.Shell, Tolerance);
        }

        [Test]
        public void Knockback_AddsSpeedPerDamage_DividedByMass_AndCapped()
        {
            Assert.AreEqual(0.12f * StandardToEnemy / 1f, KnockbackGain(1f, 0.12f, 8f), Tolerance);

            float heavyDamage;
            float heavyGain = KnockbackGain(2f, 0.12f, 8f, out heavyDamage);
            Assert.AreEqual(0.12f * heavyDamage / 2f, heavyGain, Tolerance);

            Assert.AreEqual(0.5f, KnockbackGain(1f, 0.12f, 0.5f), Tolerance);
        }

        private static float KnockbackGain(float enemyMass, float perDamage, float cap)
        {
            float damage;
            return KnockbackGain(enemyMass, perDamage, cap, out damage);
        }

        /// <summary>Extra speed the enemy gets from knockback in the standard hit, against the same hit without it.</summary>
        private static float KnockbackGain(float enemyMass, float perDamage, float cap, out float damage)
        {
            ArenaConfig without = SimTestUtil.QuietConfig();
            ArenaConfig with = SimTestUtil.QuietConfig();
            with.KnockbackPerDamage = perDamage;
            with.KnockbackCap = cap;

            ArenaSim plain = new ArenaSim(without);
            SimTestUtil.SpawnPlayer(plain, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg plainEnemy = SimTestUtil.SpawnEnemy(plain, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(enemyMass));
            plain.Step();

            ArenaSim knocked = new ArenaSim(with);
            EventLog log = new EventLog(knocked);
            SimTestUtil.SpawnPlayer(knocked, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg knockedEnemy = SimTestUtil.SpawnEnemy(knocked, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(enemyMass));
            knocked.Step();

            damage = log.Hits[0].DamageToB;
            return knockedEnemy.Velocity.x - plainEnemy.Velocity.x;
        }

        [Test]
        public void Stun_ScalesWithDamage_UpToTheCap()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.StunPerDamage = 0.02f;
            config.StunCap = 0.8f;
            ArenaSim sim = new ArenaSim(config);
            SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(StandardToEnemy * 0.02f, enemy.StunLeft, Tolerance);
            Assert.IsTrue(enemy.IsStunned);

            ArenaSim hard = new ArenaSim(config);
            SimTestUtil.SpawnPlayer(hard, new Vector2(-0.6f, 0f), new Vector2(40f, 0f), SimTestUtil.Stats(1f, 0.5f, 1000f));
            Egg battered = SimTestUtil.SpawnEnemy(hard, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 1000f));

            hard.Step();

            Assert.AreEqual(0.8f, battered.StunLeft, Tolerance);
        }

        [Test]
        public void DashDamageMult_AppliesWhileDashing()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            EventLog log = new EventLog(sim);
            EggStats dasher = SimTestUtil.DasherStats();
            dasher.DashSpeed = 8f;
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), Vector2.zero, dasher);
            SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), Vector2.zero, SimTestUtil.Stats());
            player.Control.Dash = true;
            player.Control.DashDir = new Vector2(1f, 0f);

            sim.Step();

            Assert.IsTrue(player.IsDashing);
            Assert.AreEqual(StandardToEnemy * 1.5f, log.Hits[0].DamageToB, Tolerance);
            Assert.AreEqual(StandardToPlayer, log.Hits[0].DamageToA, Tolerance);
        }

        [Test]
        public void WallSlam_CostsShellAboveTheMinimumSpeed_ThenCoolsDown()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            config.StunPerDamage = 0.02f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg egg = SimTestUtil.SpawnEnemy(sim, new Vector2(7.4f, 0f), new Vector2(12f, 0f), SimTestUtil.Stats());

            sim.Step();

            float expected = (12f - 6f) * 4f;
            Assert.AreEqual(100f - expected, egg.Shell, Tolerance);
            Assert.AreEqual(1, log.WallSlams.Count);
            WallSlamEvent slam = log.WallSlams[0];
            Assert.AreSame(egg, slam.Egg);
            Assert.AreEqual(expected, slam.Damage, Tolerance);
            Assert.AreEqual(12f, slam.Speed, Tolerance);
            Assert.AreEqual(-1f, slam.Normal.x, Tolerance);
            Assert.AreEqual(8f, slam.Point.x, Tolerance);
            Assert.AreEqual(12f / config.HitIntensitySpeed, slam.Intensity01, Tolerance);
            Assert.IsTrue(egg.IsStunned, "Wall slam damage stuns too");

            egg.Position = new Vector2(7.4f, 0f);
            egg.Velocity = new Vector2(12f, 0f);
            sim.Step();

            Assert.AreEqual(100f - expected, egg.Shell, Tolerance, "Inside WallSlamCooldown");
            Assert.AreEqual(1, log.WallSlams.Count);
        }

        [Test]
        public void WallSlam_UsesWallSlamTaken_AndSlowBouncesOnlyRaiseAnEvent()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;

            ArenaSim sturdy = new ArenaSim(config);
            EggStats stats = SimTestUtil.Stats();
            stats.WallSlamTaken = 0.35f;
            Egg player = SimTestUtil.SpawnPlayer(sturdy, new Vector2(7.4f, 0f), new Vector2(12f, 0f), stats);
            sturdy.Step();
            Assert.AreEqual(100f - 6f * 4f * 0.35f, player.Shell, Tolerance);

            ArenaSim gentle = new ArenaSim(config);
            EventLog log = new EventLog(gentle);
            Egg egg = SimTestUtil.SpawnEnemy(gentle, new Vector2(7.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats());
            gentle.Step();
            Assert.AreEqual(100f, egg.Shell);
            Assert.AreEqual(1, log.WallSlams.Count);
            Assert.AreEqual(0f, log.WallSlams[0].Damage);
        }

        [Test]
        public void WallSlam_Crush_IsCreditedToTheLastAttacker()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.ArenaRadius = 8f;
            config.KnockbackPerDamage = 0.12f;
            ArenaSim sim = new ArenaSim(config);
            EventLog log = new EventLog(sim);
            Egg player = SimTestUtil.SpawnPlayer(sim, new Vector2(6.05f, 0f), new Vector2(8f, 0f), SimTestUtil.Stats());
            Egg enemy = SimTestUtil.SpawnEnemy(sim, new Vector2(7f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 20f));

            SimTestUtil.Steps(sim, 6);

            Assert.IsFalse(enemy.Alive);
            Assert.AreEqual(1, log.Crushes.Count);
            CrushEvent crush = log.Crushes[0];
            Assert.AreSame(enemy, crush.Victim);
            Assert.AreEqual(CrushCause.WallSlam, crush.Cause);
            Assert.AreSame(player, crush.Killer);
            Assert.AreSame(player, crush.Credit);
            Assert.AreEqual(1, log.WallSlams.Count);
        }

        [Test]
        public void Heal_NeverLeavesShellAboveMaxShell()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f, 0.5f, 30f));
            egg.Shell = 10f;

            sim.Heal(egg, float.PositiveInfinity);
            Assert.AreEqual(30f, egg.Shell);

            sim.Heal(egg, float.NaN);
            Assert.AreEqual(30f, egg.Shell);

            egg.Stats.MaxShell = 20f;
            sim.Heal(egg, 5f);
            Assert.AreEqual(20f, egg.Shell, "Brought down to a lowered MaxShell");

            egg.Stats.MaxShell = float.NaN;
            sim.Heal(egg, 5f);
            Assert.AreEqual(20f, egg.Shell, "A broken MaxShell changes nothing");
        }
    }
}
