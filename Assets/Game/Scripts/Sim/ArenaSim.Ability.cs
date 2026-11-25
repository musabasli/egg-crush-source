using UnityEngine;

// The active ability, the Carrot Smash. The rules are the comment on AbilityEvent in Core/Contract.cs;
// this file adds the details that comment leaves open.
//
// The swing
//   A request (EggControl.Ability) is remembered for ArenaConfig.DashBuffer seconds, like a dash. The swing
//   starts in the movement pass of a step, after a dash that starts in the same step (so it starts along the
//   dash), when the egg has the ability, its cooldown is over and no swing is running. The cooldown starts
//   with the swing. The swing lasts ArenaConfig.AbilityDuration (at least one step) and sweeps
//   ArenaConfig.AbilityTurns full circles, starting at the egg's Facing.
//   The hammer turns the way the egg spins: SpinDir +1 (clockwise seen from above) makes the angle shrink,
//   so AbilityEvent.Direction is -SpinDir.
//   In every step of the swing, starting with the step it starts in, the hammer sweeps on from where it
//   stopped, evenly in time, and Egg.AbilityAngle is where it is at the end of the step, wrapped to
//   (-pi, pi] like Mathf.Atan2. The last step always completes the sweep. AbilityEnded is raised in the first
//   step after the time runs out, or when the egg leaves the arena (crushed, despawned, cleared) mid-swing.
//
// The hit rule
//   After movement and contacts, each alive egg of another team is hit in the first step of the swing in
//   which (1) it is within the reach (the swing's radius plus its own radius) at the end of the step, and
//   (2) the hammer passes its bearing during the step, counting the egg's own motion around the user in that
//   step. So an egg that comes into reach ahead of the hammer is hit when the hammer gets there, an egg that
//   comes in behind it is safe unless the swing goes around again (AbilityTurns above 1), and an egg cannot
//   slip past the hammer by moving against the sweep between two steps. Each egg is hit at most once per swing.
//   A hit removes AbilityDamage times the user's ImpactDamage (SpawnGrace still protects the shell), sets the
//   egg's velocity to ArenaConfig.AbilityKnockback over the square root of its mass, straight away from the
//   user, stuns it for ArenaConfig.AbilityStun and launches it with the user as launcher. The player's front
//   guard never cuts a hammer hit, so HitEvent.GuardedA and GuardedB are always false for it.
//
// The armor
//   While swinging, an egg takes no damage, knockback, stun or launch from contacts, wall slams, shockwaves or
//   other hammers, but it still collides and bounces. IArenaSim.Damage is an explicit request and goes
//   through, as it does through SpawnGrace and PlayerHurtGrace; that is how a swinging egg can be crushed.

namespace EasterGame
{
    public sealed partial class ArenaSim
    {
        private const float TwoPi = Mathf.PI * 2f;
        /// <summary>Angles closer than this (radians) count as equal in the hit test.</summary>
        private const float AngleEpsilon = 1e-4f;
        private const float MaxTurns = 100f;

        // ---- Start and end ----

        private void RequestAbility(Egg egg)
        {
            if (!egg.HasAbility)
            {
                return;
            }

            // At least long enough to be used in this very step, even with a zero DashBuffer.
            egg.AbilityBufferLeft = SafeClamp(config.DashBuffer, TimerEpsilon * 2f, MaxSeconds);
        }

        private void TryStartAbility(Egg egg)
        {
            if (egg.AbilityBufferLeft <= 0f || egg.AbilityCooldownLeft > 0f || egg.AbilityTimeLeft > 0f || !egg.HasAbility)
            {
                return;
            }

            float duration = SafeClamp(config.AbilityDuration, ArenaConfig.FixedDt, MaxSeconds);
            float turns = SafeClamp(config.AbilityTurns, 0f, MaxTurns);
            Vector2 facing = egg.Facing;
            float start = IsFinite(facing) && facing.sqrMagnitude > NearZeroSqr ? Mathf.Atan2(facing.y, facing.x) : 0f;

            egg.AbilityBufferLeft = 0f;
            egg.AbilityCooldownLeft = SafeClamp(egg.Stats.AbilityCooldown, 0f, MaxSeconds);
            egg.AbilityTimeLeft = duration;
            egg.AbilityAngle = start;
            egg.SwingStartAngle = start;
            egg.SwingDirection = egg.SpinDir < 0 ? 1 : -1;
            egg.SwingDuration = duration;
            egg.SwingSweep = TwoPi * turns;
            egg.SwingReach = SafeClamp(egg.Stats.AbilityRadius, 0f, MaxRadius * 10f);
            egg.SwingProgress = 0f;
            egg.SwingStep = 0;
            egg.SwingHitCount = 0;

            AbilityEvent started;
            started.Egg = egg;
            started.Position = egg.Position;
            started.Radius = egg.SwingReach;
            started.Duration = duration;
            started.StartAngle = start;
            started.Direction = egg.SwingDirection;
            EnqueueAbilityStarted(started);
        }

        /// <summary>Finish the swing of an egg and raise AbilityEnded. Safe to call only while it is swinging.</summary>
        private void EndSwing(Egg egg)
        {
            egg.AbilityTimeLeft = 0f;
            egg.SwingHitCount = 0;
            Enqueue(EventKind.AbilityEnded, egg);
        }

        // ---- The sweep ----

        private void SweepHammers(float dt)
        {
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg user = eggs[i];
                if (user.Alive && user.AbilityTimeLeft > 0f)
                {
                    SweepHammer(user, dt);
                }
            }
        }

        private void SweepHammer(Egg user, float dt)
        {
            float from = user.SwingProgress;
            float to = (user.SwingStep + 1) * dt / user.SwingDuration;
            if (to > 1f || user.AbilityTimeLeft <= dt + TimerEpsilon)
            {
                // The last step of the swing always completes the sweep.
                to = 1f;
            }

            if (to < from)
            {
                to = from;
            }

            user.SwingStep++;
            user.SwingProgress = to;

            int direction = user.SwingDirection;
            float fromAngle = user.SwingStartAngle + direction * user.SwingSweep * from;
            float toAngle = user.SwingStartAngle + direction * user.SwingSweep * to;
            user.AbilityAngle = WrapPi(toAngle);

            float arc = user.SwingSweep * (to - from);
            if (!(arc > 0f))
            {
                return;
            }

            bool fullCircle = arc >= TwoPi - AngleEpsilon;
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg target = eggs[i];
                if (!target.Alive || target == user || target.Team == user.Team || AlreadyHit(user, target.Id))
                {
                    continue;
                }

                Vector2 offset = target.Position - user.Position;
                float reach = user.SwingReach + RadiusOf(target);
                float distanceSqr = offset.sqrMagnitude;
                if (distanceSqr > reach * reach)
                {
                    continue;
                }

                if (!fullCircle && distanceSqr > 1e-8f)
                {
                    float bearing = Mathf.Atan2(offset.y, offset.x);
                    Vector2 offsetBefore = target.PrevPosition - user.PrevPosition;
                    float bearingBefore = offsetBefore.sqrMagnitude > 1e-8f ? Mathf.Atan2(offsetBefore.y, offsetBefore.x) : bearing;

                    // How far ahead of the hammer the egg was when the step began, and how far it moved along
                    // the sweep itself during the step. The hammer gains arc - ownTurn on it.
                    float ahead = WrapTwoPi((bearingBefore - fromAngle) * direction);
                    if (ahead > TwoPi - AngleEpsilon)
                    {
                        ahead = 0f;
                    }

                    float ownTurn = WrapPi(bearing - bearingBefore) * direction;
                    if (ahead > arc - ownTurn + AngleEpsilon)
                    {
                        continue;
                    }
                }

                RememberHit(user, target.Id);
                float distance = Mathf.Sqrt(distanceSqr);
                Vector2 away = distance > 1e-5f ? offset / distance : new Vector2(Mathf.Cos(toAngle), Mathf.Sin(toAngle));
                HammerHit(user, target, away);
            }
        }

        private void HammerHit(Egg user, Egg target, Vector2 away)
        {
            bool armored = target.IsUsingAbility;
            float dealt = 0f;
            if (!armored)
            {
                Egg credit = CreditOwner(user);
                float amount = SafeClamp(user.Stats.AbilityDamage, 0f, MaxAmount) * SafeClamp(user.Stats.ImpactDamage, 0f, MaxMultiplier);
                dealt = ApplyDamage(target, amount, user, credit, CrushCause.Ability, 0, true);

                // The hammer is the last attack even when SpawnGrace kept the shell whole.
                RecordAttacker(target, user, credit);
                float speed = SafeClamp(config.AbilityKnockback, 0f, MaxSpeedLimit) / Mathf.Sqrt(MassOf(target));
                target.Velocity = away * speed;
                Stun(target, SafeClamp(config.AbilityStun, 0f, MaxSeconds));
            }

            HitEvent hit;
            hit.A = user;
            hit.B = target;
            hit.Point = target.Position - away * RadiusOf(target);
            hit.Normal = away;
            hit.ClosingSpeed = 0f;
            hit.DamageToA = 0f;
            hit.DamageToB = dealt;
            hit.Intensity01 = 1f;
            hit.Damaging = dealt > 0f;
            hit.Tick = tick;
            hit.ByAbility = true;
            hit.GuardedA = false;
            hit.GuardedB = false;
            EnqueueHit(hit);

            if (!armored)
            {
                ForceLaunch(target, user);
            }
        }

        // ---- Hits already made this swing ----

        private static bool AlreadyHit(Egg user, int id)
        {
            int[] ids = user.SwingHitIds;
            for (int k = 0; k < user.SwingHitCount; k++)
            {
                if (ids[k] == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static void RememberHit(Egg user, int id)
        {
            if (user.SwingHitCount == user.SwingHitIds.Length)
            {
                // Only with more eggs in reach than ever expected: grow once, then reuse.
                int[] bigger = new int[user.SwingHitIds.Length * 2];
                System.Array.Copy(user.SwingHitIds, bigger, user.SwingHitCount);
                user.SwingHitIds = bigger;
            }

            user.SwingHitIds[user.SwingHitCount] = id;
            user.SwingHitCount++;
        }

        // ---- Angles ----

        /// <summary>The angle wrapped to (-pi, pi].</summary>
        private static float WrapPi(float angle)
        {
            float wrapped = WrapTwoPi(angle + Mathf.PI) - Mathf.PI;
            return wrapped <= -Mathf.PI ? wrapped + TwoPi : wrapped;
        }

        /// <summary>The angle wrapped to [0, 2 pi).</summary>
        private static float WrapTwoPi(float angle)
        {
            if (float.IsNaN(angle) || float.IsInfinity(angle))
            {
                return 0f;
            }

            float wrapped = angle - TwoPi * Mathf.Floor(angle / TwoPi);
            return wrapped >= TwoPi || wrapped < 0f ? 0f : wrapped;
        }
    }
}
