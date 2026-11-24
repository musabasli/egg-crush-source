using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    public class CollisionTests
    {
        private const float Tolerance = 1e-4f;

        /// <summary>Quiet config where no contact can deal damage, to look at the physics alone.</summary>
        private static ArenaConfig PhysicsOnly()
        {
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.MinImpact = 1000f;
            return config;
        }

        [Test]
        public void HeadOn_EqualMass_BouncesWithRestitution()
        {
            ArenaConfig config = PhysicsOnly();
            ArenaSim sim = new ArenaSim(config);
            Egg a = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats());
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats());

            sim.Step();

            float bounce = 5f * config.EggRestitution;
            Assert.AreEqual(-bounce, a.Velocity.x, Tolerance);
            Assert.AreEqual(bounce, b.Velocity.x, Tolerance);
            Assert.AreEqual(0f, a.Velocity.y, Tolerance);
            Assert.AreEqual(1f, Vector2.Distance(a.Position, b.Position), Tolerance);
        }

        [Test]
        public void UnequalMass_ConservesMomentum_AndTheHeavierEggChangesLess()
        {
            ArenaSim sim = new ArenaSim(PhysicsOnly());
            Egg light = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.6f, 0.1f), new Vector2(6f, 1f), SimTestUtil.Stats(1f, 0.6f));
            Egg heavy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), new Vector2(-2f, 0.5f), SimTestUtil.Stats(2.5f, 0.6f));
            Vector2 lightBefore = light.Velocity;
            Vector2 heavyBefore = heavy.Velocity;
            Vector2 momentumBefore = lightBefore * 1f + heavyBefore * 2.5f;

            sim.Step();

            Vector2 momentumAfter = light.Velocity * 1f + heavy.Velocity * 2.5f;
            Assert.AreEqual(momentumBefore.x, momentumAfter.x, 1e-3f);
            Assert.AreEqual(momentumBefore.y, momentumAfter.y, 1e-3f);
            Assert.Less((heavy.Velocity - heavyBefore).magnitude, (light.Velocity - lightBefore).magnitude);
            Assert.GreaterOrEqual(Vector2.Distance(light.Position, heavy.Position), 1.2f - Tolerance);
        }

        [Test]
        public void Overlap_IsSeparated_LighterEggMovesMore()
        {
            ArenaSim sim = new ArenaSim(PhysicsOnly());
            Egg light = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f));
            Egg heavy = SimTestUtil.SpawnEnemy(sim, new Vector2(0.3f, 0f), Vector2.zero, SimTestUtil.Stats(3f));

            sim.Step();

            Assert.AreEqual(1f, Vector2.Distance(light.Position, heavy.Position), Tolerance);
            float lightMoved = Mathf.Abs(light.Position.x);
            float heavyMoved = Mathf.Abs(heavy.Position.x - 0.3f);
            Assert.AreEqual(3f, lightMoved / heavyMoved, 1e-3f, "Positional correction splits by inverse mass");
            Assert.AreEqual(0f, light.Speed, Tolerance, "Resting overlap gets no bounce");
        }

        [Test]
        public void ExactOverlap_IsSeparatedDeterministically()
        {
            ArenaSim sim = new ArenaSim(PhysicsOnly());
            Egg a = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg b = SimTestUtil.SpawnEnemy(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(-0.5f, a.Position.x, Tolerance);
            Assert.AreEqual(0.5f, b.Position.x, Tolerance);
        }

        [Test]
        public void DifferentRadii_TouchAtTheSumOfRadii()
        {
            ArenaSim touching = new ArenaSim(PhysicsOnly());
            Egg small = SimTestUtil.SpawnPlayer(touching, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f, 0.4f));
            Egg big = SimTestUtil.SpawnEnemy(touching, new Vector2(1.39f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 1f));

            touching.Step();

            Assert.AreEqual(1.4f, Vector2.Distance(small.Position, big.Position), Tolerance);

            ArenaSim apart = new ArenaSim(PhysicsOnly());
            Egg small2 = SimTestUtil.SpawnPlayer(apart, Vector2.zero, Vector2.zero, SimTestUtil.Stats(1f, 0.4f));
            Egg big2 = SimTestUtil.SpawnEnemy(apart, new Vector2(1.41f, 0f), Vector2.zero, SimTestUtil.Stats(1f, 1f));

            apart.Step();

            Assert.AreEqual(0f, small2.Position.x, Tolerance);
            Assert.AreEqual(1.41f, big2.Position.x, Tolerance);
        }

        [Test]
        public void SeparatingOverlap_GetsNoBounce()
        {
            ArenaSim sim = new ArenaSim(PhysicsOnly());
            Egg a = SimTestUtil.SpawnPlayer(sim, Vector2.zero, new Vector2(-1f, 0f), SimTestUtil.Stats());
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.9f, 0f), new Vector2(1f, 0f), SimTestUtil.Stats());

            sim.Step();

            Assert.AreEqual(-1f, a.Velocity.x, Tolerance);
            Assert.AreEqual(1f, b.Velocity.x, Tolerance);
            Assert.GreaterOrEqual(Vector2.Distance(a.Position, b.Position), 1f - Tolerance);
        }

        [Test]
        public void SpinKick_SameSpin_DeflectsBothSideways()
        {
            ArenaConfig config = PhysicsOnly();
            config.SpinKick = 0.3f;
            config.SpinKickCap = 5f;
            ArenaSim sim = new ArenaSim(config);
            Egg a = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats(), 1);
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats(), 1);

            sim.Step();

            // Normal impulse (1 + e) * closing / (1/m + 1/m) = 1.85 * 10 / 2; the kick is 0.3 of it.
            // Both spin clockwise: at the contact A's right side slides toward -y and drags B that way.
            float kick = 0.3f * (1f + config.EggRestitution) * 10f / 2f;
            Assert.AreEqual(-kick, b.Velocity.y, Tolerance);
            Assert.AreEqual(kick, a.Velocity.y, Tolerance);
            Assert.AreEqual(5f * config.EggRestitution, b.Velocity.x, Tolerance, "The kick does not change the bounce");
        }

        [Test]
        public void SpinKick_OppositeSpinsOfEqualSize_Cancel()
        {
            ArenaConfig config = PhysicsOnly();
            config.SpinKick = 0.3f;
            ArenaSim sim = new ArenaSim(config);
            Egg a = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats(), 1);
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats(), -1);

            sim.Step();

            Assert.AreEqual(0f, a.Velocity.y, Tolerance);
            Assert.AreEqual(0f, b.Velocity.y, Tolerance);
        }

        [Test]
        public void SpinKick_IsCappedPerEgg()
        {
            ArenaConfig config = PhysicsOnly();
            config.SpinKick = 0.3f;
            config.SpinKickCap = 1f;
            ArenaSim sim = new ArenaSim(config);
            Egg a = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(5f, 0f), SimTestUtil.Stats(), 1);
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.45f, 0f), new Vector2(-5f, 0f), SimTestUtil.Stats(), 1);

            sim.Step();

            Assert.AreEqual(-1f, b.Velocity.y, Tolerance);
            Assert.AreEqual(1f, a.Velocity.y, Tolerance);
        }

        [Test]
        public void SpinKick_NotForSlowPushing()
        {
            ArenaConfig config = PhysicsOnly();
            config.SpinKick = 0.3f;
            ArenaSim sim = new ArenaSim(config);
            Egg a = SimTestUtil.SpawnPlayer(sim, new Vector2(-0.45f, 0f), new Vector2(0.5f, 0f), SimTestUtil.Stats(), 1);
            Egg b = SimTestUtil.SpawnEnemy(sim, new Vector2(0.5f, 0f), new Vector2(-0.5f, 0f), SimTestUtil.Stats(), 1);

            sim.Step();

            Assert.AreEqual(0f, a.Velocity.y, Tolerance);
            Assert.AreEqual(0f, b.Velocity.y, Tolerance);
            Assert.Less(a.Velocity.x, 0f, "They still bounce");
        }
    }
}
