using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Base of the enemy brains. The sim calls Think once per fixed step for each egg. The brains work on
    /// the arena plane (Vector2 x = world X, y = world Z), keep their own timers, and never allocate in Think.
    /// </summary>
    public abstract class EnemyBrain : IEggBrain
    {
        protected GameRng Rng;
        protected float Age;
        protected readonly float SwayPhase;

        protected EnemyBrain(int seed)
        {
            Rng = new GameRng(seed);
            SwayPhase = Rng.Range(0f, 6.2831855f);
        }

        /// <summary>0..1 wind-up of a charger about to dash. Always zero for the other brains.</summary>
        public virtual float Windup
        {
            get { return 0f; }
        }

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            Age += dt;
            return Decide(sim, self, sim.Player, dt);
        }

        /// <summary>Decide what to do this step. player is null when there is no player egg.</summary>
        protected abstract EggControl Decide(IArenaSim sim, Egg self, Egg player, float dt);

        /// <summary>Steering that drifts back to the middle of the arena. Used when there is nobody to fight.</summary>
        protected static Vector2 IdleSteer(Egg self)
        {
            return SimMath.Seek(self, Vector2.zero, 2f);
        }

        /// <summary>Unit direction of v, or the fallback when v is (nearly) zero.</summary>
        protected static Vector2 Direction(Vector2 v, Vector2 fallback)
        {
            float length = v.magnitude;
            return length > 0.0001f ? v / length : fallback;
        }

        protected static Vector2 Rotate(Vector2 v, float radians)
        {
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        /// <summary>
        /// A push away from nearby eggs on the same team, so that a group of enemies spreads out instead of
        /// stacking on one spot. The strength grows from 0 at the edge of the range to 1 at contact.
        /// </summary>
        protected static Vector2 Separation(IArenaSim sim, Egg self, float extraRange)
        {
            Vector2 push = Vector2.zero;
            IReadOnlyList<Egg> eggs = sim.Eggs;
            int count = eggs.Count;
            for (int i = 0; i < count; i++)
            {
                Egg other = eggs[i];
                if (other == self || other.Team != self.Team)
                {
                    continue;
                }

                Vector2 away = self.Position - other.Position;
                float distance = away.magnitude;
                float range = self.Stats.Radius + other.Stats.Radius + extraRange;
                if (distance > 0.0001f && distance < range)
                {
                    push += away * ((1f - distance / range) / distance);
                }
            }

            return push;
        }
    }

    /// <summary>
    /// The small pest: runs at where the player is going, swaying a little while it is far away, and never
    /// stacks on top of its friends. It cannot dash.
    /// </summary>
    public sealed class ChaserBrain : EnemyBrain
    {
        /// <summary>The longest look-ahead, in seconds, when aiming at the player's movement.</summary>
        public float LeadTime = 0.35f;

        /// <summary>How far the path sways to the side while the player is far away.</summary>
        public float SwayDegrees = 18f;

        public float SwayRate = 1.7f;

        /// <summary>How hard the push away from friends is, as a fraction of top speed.</summary>
        public float SeparationWeight = 0.8f;

        public ChaserBrain(int seed) : base(seed)
        {
        }

        protected override EggControl Decide(IArenaSim sim, Egg self, Egg player, float dt)
        {
            EggControl control = new EggControl();
            if (player == null)
            {
                control.Steer = IdleSteer(self);
                return control;
            }

            float speed = Mathf.Max(0.1f, self.Stats.MaxSpeed);
            Vector2 toPlayer = player.Position - self.Position;
            float distance = toPlayer.magnitude;

            float lookAhead = Mathf.Min(LeadTime, distance / speed);
            Vector2 aim = player.Position + player.Velocity * lookAhead;
            Vector2 direction = Direction(aim - self.Position, self.Facing);

            // Sway while far away, run straight once close.
            float far01 = Mathf.Clamp01((distance - 2.5f) / 4f);
            float angle = Mathf.Sin(Age * SwayRate + SwayPhase) * SwayDegrees * Mathf.Deg2Rad * far01;
            direction = Rotate(direction, angle);

            Vector2 wanted = direction * speed + Separation(sim, self, 0.6f) * (speed * SeparationWeight);
            control.Steer = SimMath.VelocitySteer(self, wanted);
            return control;
        }
    }

    /// <summary>
    /// The striker: circles the player at a distance, then stops and winds up (EggControl.Windup rises from
    /// 0 to 1, the sim brakes the egg and the view shows the warning), locks its aim shortly before the end
    /// so a quick player can dodge, dashes, and recovers. A hit during the wind-up interrupts it.
    /// </summary>
    public sealed class ChargerBrain : EnemyBrain
    {
        private enum Stage
        {
            Roam,
            Telegraph,
            Dash,
            Recover
        }

        /// <summary>Seconds of wind-up before the dash.</summary>
        public float TelegraphTime;

        /// <summary>The aim stops following the player this many seconds before the dash.</summary>
        public float AimLockTime = 0.2f;

        public float RecoverTime = 0.9f;

        /// <summary>The distance it likes to keep while circling (center to center, the eggs are large).</summary>
        public float StandOffDistance = 4.4f;

        /// <summary>It only winds up when the player is between these two distances.</summary>
        public float StrikeMinDistance = 2.4f;
        public float StrikeMaxDistance = 5.4f;

        public float RoamTimeMin = 0.7f;
        public float RoamTimeMax = 1.5f;

        /// <summary>
        /// Called when a wind-up starts (the audio plays its warning). It runs inside the sim step and must be quick.
        /// The wave director sets it on every charger it spawns.
        /// </summary>
        public Action<Egg> WindupStarted;

        private readonly int orbitSign;
        private Stage stage = Stage.Roam;
        private float timer;
        private float windup;
        private Vector2 aim = new Vector2(0f, 1f);

        public ChargerBrain(int seed, int wave) : base(seed)
        {
            TelegraphTime = Mathf.Max(GameTuning.ChargerTelegraphMin,
                GameTuning.ChargerTelegraphStart - GameTuning.ChargerTelegraphPerWave * Mathf.Max(0, wave - 1));
            orbitSign = Rng.Sign();
            timer = Rng.Range(RoamTimeMin, RoamTimeMax);
        }

        public override float Windup
        {
            get { return windup; }
        }

        protected override EggControl Decide(IArenaSim sim, Egg self, Egg player, float dt)
        {
            EggControl control = new EggControl();
            if (player == null)
            {
                stage = Stage.Roam;
                windup = 0f;
                control.Steer = IdleSteer(self);
                return control;
            }

            Vector2 toPlayer = player.Position - self.Position;
            float distance = toPlayer.magnitude;
            Vector2 directionToPlayer = Direction(toPlayer, self.Facing);

            switch (stage)
            {
                case Stage.Roam:
                    timer -= dt;
                    control.Steer = RoamSteer(self, directionToPlayer, distance);
                    if (timer <= 0f && CanStrike(self) && distance >= StrikeMinDistance && distance <= StrikeMaxDistance)
                    {
                        stage = Stage.Telegraph;
                        timer = 0f;
                        windup = 0f;
                        aim = directionToPlayer;
                        if (WindupStarted != null)
                        {
                            WindupStarted(self);
                        }
                    }

                    break;

                case Stage.Telegraph:
                    if (self.StunLeft > 0.05f)
                    {
                        // Knocked about while winding up: the attack fizzles.
                        EnterRecover();
                        break;
                    }

                    timer += dt;
                    if (timer < TelegraphTime - AimLockTime)
                    {
                        aim = directionToPlayer;
                    }

                    windup = Mathf.Clamp01(timer / TelegraphTime);
                    control.Windup = windup;

                    // The view draws the warning lane along DashDir, so the lane locks when this aim locks.
                    // The sim reads DashDir only together with Dash.
                    control.DashDir = aim;
                    if (timer >= TelegraphTime)
                    {
                        control.Dash = true;
                        control.DashDir = aim;
                        control.Steer = aim;
                        control.Windup = 0f;
                        windup = 0f;
                        stage = Stage.Dash;
                        timer = 0f;
                    }

                    break;

                case Stage.Dash:
                    timer += dt;
                    control.Steer = aim;
                    if ((timer > 0.12f && !self.IsDashing) || timer > 0.6f)
                    {
                        EnterRecover();
                    }

                    break;

                default:
                    timer += dt;
                    control.Steer = SimMath.VelocitySteer(self, Direction(-self.Position, aim) * (self.Stats.MaxSpeed * 0.4f));
                    if (timer >= RecoverTime)
                    {
                        stage = Stage.Roam;
                        timer = Rng.Range(RoamTimeMin, RoamTimeMax);
                    }

                    break;
            }

            return control;
        }

        private void EnterRecover()
        {
            stage = Stage.Recover;
            timer = 0f;
            windup = 0f;
        }

        private static bool CanStrike(Egg self)
        {
            return self.CanDash && self.DashCooldownLeft <= 0f && !self.IsDashing && !self.IsStunned;
        }

        private Vector2 RoamSteer(Egg self, Vector2 directionToPlayer, float distance)
        {
            // Close in when farther than the stand-off distance, back off when closer, and circle sideways.
            float radial = Mathf.Clamp((distance - StandOffDistance) * 0.6f, -1f, 1f);
            Vector2 tangent = new Vector2(-directionToPlayer.y, directionToPlayer.x) * orbitSign;
            Vector2 wanted = directionToPlayer * radial + tangent * 0.8f;
            float length = wanted.magnitude;
            if (length > 1f)
            {
                wanted /= length;
            }

            return SimMath.VelocitySteer(self, wanted * (self.Stats.MaxSpeed * 0.85f));
        }
    }

    /// <summary>
    /// The heavy: slow and relentless. It only re-aims a few times a second, so its path is easy to read
    /// and easy to dodge, but it keeps its full push all the way into the player. It cannot dash.
    /// </summary>
    public sealed class TankBrain : EnemyBrain
    {
        public float AimInterval = 0.4f;
        public float LeadTime = 0.25f;

        private Vector2 aimPoint;
        private float aimTimer;
        private bool hasAim;

        public TankBrain(int seed) : base(seed)
        {
            aimTimer = Rng.Range(0f, AimInterval);
        }

        protected override EggControl Decide(IArenaSim sim, Egg self, Egg player, float dt)
        {
            EggControl control = new EggControl();
            if (player == null)
            {
                hasAim = false;
                control.Steer = IdleSteer(self);
                return control;
            }

            aimTimer -= dt;
            if (!hasAim || aimTimer <= 0f)
            {
                aimPoint = player.Position + player.Velocity * LeadTime;
                aimTimer = AimInterval;
                hasAim = true;
            }

            Vector2 direction = Direction(aimPoint - self.Position, self.Facing);
            control.Steer = SimMath.VelocitySteer(self, direction * self.Stats.MaxSpeed);
            return control;
        }
    }
}
