using UnityEngine;

// Movement half of ArenaSim: timers, brains, dash, steering, egg contacts and the rim.
//
// Spin convention: SpinDir +1 spins clockwise seen from above (sim x to the right, sim y up the screen),
// which is a growing Unity yaw around +Y, the way EggView draws it. The spin kicks below follow from that.
//
// Look (Egg.Look, the center of the player's front guard): it starts as the spawn Facing. In the movement pass,
// steering longer than FacingMinSteer turns it to the steering direction. That is the steering the brain asked
// for, so a stunned egg still turns its look even though the stun weakens the push. A dash that starts turns it
// to the dash direction. Nothing else does: the velocity never turns it, so drifting and knockback leave it where
// it was. Facing, by contrast, follows the velocity whenever the egg moves.
//
// Hardening: every stat is read through SafeClamp (NaN, infinite, zero or negative values become the
// nearest sane value), control vectors are sanitized, and EnforceFiniteState repairs anything left over at
// the end of each step, so no step ever leaves a non-finite position, velocity or shell behind.

namespace EasterGame
{
    public sealed partial class ArenaSim
    {
        private const float MinMass = 0.05f;
        private const float MaxMass = 1e4f;
        private const float MinRadius = 0.05f;
        private const float MaxRadius = 100f;
        private const float MaxSpeedLimit = 1000f;
        private const float MaxAcceleration = 1e5f;
        private const float MaxSeconds = 3600f;
        private const float MaxMultiplier = 1e4f;
        /// <summary>Largest shell or damage amount the sim works with.</summary>
        private const float MaxAmount = 1e9f;
        /// <summary>Timers below this count as finished, so float rounding never costs a whole extra step.</summary>
        private const float TimerEpsilon = 1e-5f;
        /// <summary>Squared length below which a direction counts as zero.</summary>
        private const float NearZeroSqr = 1e-6f;
        private const float FacingMinSpeed = 0.5f;
        /// <summary>Steering shorter than this turns neither Facing nor Look.</summary>
        private const float FacingMinSteer = 0.1f;
        /// <summary>How far the squared length of Look may stray from one before the safety net normalizes it again.</summary>
        private const float LookUnitSlack = 1e-4f;

        // ---- Small helpers ----

        /// <summary>Clamp that also cleans up bad input: NaN and negative infinity give min, positive infinity gives max.</summary>
        private static float SafeClamp(float value, float min, float max)
        {
            if (value > min)
            {
                return value < max ? value : max;
            }

            return min;
        }

        private static float MassOf(Egg egg)
        {
            return SafeClamp(egg.Stats.Mass, MinMass, MaxMass);
        }

        private static float RadiusOf(Egg egg)
        {
            return SafeClamp(egg.Stats.Radius, MinRadius, MaxRadius);
        }

        private static float MaxSpeedOf(Egg egg)
        {
            return SafeClamp(egg.Stats.MaxSpeed, 0f, MaxSpeedLimit);
        }

        private static float CountDown(float value, float dt)
        {
            value -= dt;
            return value > TimerEpsilon ? value : 0f;
        }

        /// <summary>The vector turned a quarter turn counterclockwise.</summary>
        private static Vector2 Perp(Vector2 v)
        {
            return new Vector2(-v.y, v.x);
        }

        private static bool IsFinite(Vector2 v)
        {
            return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
        }

        private static Vector2 Sanitize(Vector2 v)
        {
            return IsFinite(v) ? v : Vector2.zero;
        }

        /// <summary>Unit vector along v, even for huge components. False for zero, tiny or broken vectors.</summary>
        private static bool TryNormalize(Vector2 v, out Vector2 unit)
        {
            unit = Vector2.zero;
            if (!IsFinite(v))
            {
                return false;
            }

            float scale = Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
            if (!(scale > 1e-3f))
            {
                return false;
            }

            v /= scale;
            unit = v / v.magnitude;
            return true;
        }

        /// <summary>A finite velocity no faster than MaxSpeedLimit (absurd speeds would overflow the math).</summary>
        private static Vector2 LimitSpeed(Vector2 velocity)
        {
            if (!IsFinite(velocity))
            {
                return Vector2.zero;
            }

            if (velocity.sqrMagnitude <= MaxSpeedLimit * MaxSpeedLimit)
            {
                return velocity;
            }

            Vector2 unit;
            return TryNormalize(velocity, out unit) ? unit * MaxSpeedLimit : Vector2.zero;
        }

        private Vector2 ClampInsideRim(Vector2 position, float radius)
        {
            float limit = Mathf.Max(0f, config.ArenaRadius - radius);
            float distance = position.magnitude;
            if (distance <= limit)
            {
                return position;
            }

            return distance > 1e-5f ? position * (limit / distance) : Vector2.zero;
        }

        private static Vector2 InitialFacing(Vector2 position, Vector2 velocity)
        {
            float speed = velocity.magnitude;
            if (speed > 0.01f)
            {
                return velocity / speed;
            }

            // Standing still: look toward the middle of the arena.
            float distance = position.magnitude;
            if (distance > 0.01f)
            {
                return -position / distance;
            }

            return new Vector2(0f, 1f);
        }

        // ---- Timers ----

        private void CountDownTimers(float dt)
        {
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive)
                {
                    continue;
                }

                egg.PrevPosition = egg.Position;
                egg.DashCooldownLeft = CountDown(egg.DashCooldownLeft, dt);
                egg.DashTimeLeft = CountDown(egg.DashTimeLeft, dt);
                egg.StunLeft = CountDown(egg.StunLeft, dt);
                egg.DashBufferLeft = CountDown(egg.DashBufferLeft, dt);
                egg.HurtGraceLeft = CountDown(egg.HurtGraceLeft, dt);
                egg.SpawnGraceLeft = CountDown(egg.SpawnGraceLeft, dt);
                egg.WallSlamCooldownLeft = CountDown(egg.WallSlamCooldownLeft, dt);
                egg.WallEventCooldownLeft = CountDown(egg.WallEventCooldownLeft, dt);

                egg.AbilityCooldownLeft = CountDown(egg.AbilityCooldownLeft, dt);
                egg.AbilityBufferLeft = CountDown(egg.AbilityBufferLeft, dt);
                if (egg.AbilityTimeLeft > 0f)
                {
                    egg.AbilityTimeLeft = CountDown(egg.AbilityTimeLeft, dt);
                    if (egg.AbilityTimeLeft <= 0f)
                    {
                        EndSwing(egg);
                    }
                }

                egg.LaunchedTimeLeft = CountDown(egg.LaunchedTimeLeft, dt);
                if (egg.LaunchedTimeLeft <= 0f)
                {
                    egg.Launcher = null;
                }

                if (egg.LastAttacker != null || egg.AttackerCredit != null)
                {
                    egg.AttackerTimeLeft = CountDown(egg.AttackerTimeLeft, dt);
                    if (egg.AttackerTimeLeft <= 0f)
                    {
                        egg.LastAttacker = null;
                        egg.AttackerCredit = null;
                    }
                }
            }
        }

        // ---- Brains ----

        private void RunBrains(float dt)
        {
            // Count is read every pass on purpose: a brain may spawn an egg, which then thinks this step too.
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (egg.Alive && egg.Brain != null)
                {
                    egg.Control = egg.Brain.Think(this, egg, dt);
                }
            }
        }

        // ---- Dash and movement ----

        private void MoveEggs(float dt)
        {
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive)
                {
                    continue;
                }

                EggControl control = egg.Control;
                Vector2 steer = Sanitize(control.Steer);
                float steerLength = steer.magnitude;
                if (!(steerLength <= 1f))
                {
                    // Longer than full throttle (or so long the length overflowed): keep only the direction.
                    Vector2 unit;
                    bool usable = TryNormalize(steer, out unit);
                    steer = unit;
                    steerLength = usable ? 1f : 0f;
                }

                // Look follows the steering as asked for (ApplySteering weakens a copy while stunned), never the
                // velocity. A dash that starts just below turns it to the dash direction instead.
                if (steerLength > FacingMinSteer)
                {
                    egg.Look = steer / steerLength;
                }

                if (control.Dash)
                {
                    RequestDash(egg, control.DashDir, steer);
                    // The request is one-shot: when Brain is null (tests) it must not repeat every step.
                    egg.Control.Dash = false;
                }

                TryStartDash(egg);

                if (control.Ability)
                {
                    RequestAbility(egg);
                    egg.Control.Ability = false;
                }

                // After the dash, so a dash and a swing asked for together swing along the dash.
                TryStartAbility(egg);

                Vector2 velocity = LimitSpeed(egg.Velocity);
                if (!egg.IsDashing)
                {
                    velocity = ApplySteering(egg, velocity, steer, dt);
                    velocity -= egg.Position * (config.BowlPull * dt);
                    velocity *= Mathf.Max(0f, 1f - config.Drag * dt);
                    if (control.Windup > 0f)
                    {
                        velocity *= Mathf.Max(0f, 1f - config.WindupBrake * dt);
                    }

                    velocity = ApplyOverspeedDrag(egg, velocity, dt);
                }

                // Nothing broken goes on into the contacts, where it could spoil a healthy egg too.
                velocity = LimitSpeed(velocity);
                egg.Velocity = velocity;
                Vector2 moved = egg.Position + velocity * dt;
                egg.Position = IsFinite(moved) ? moved : (IsFinite(egg.PrevPosition) ? egg.PrevPosition : Vector2.zero);
                UpdateFacing(egg, steer, steerLength);
            }
        }

        /// <summary>Remember a dash request with its direction: DashDir, else Steer, else Facing.</summary>
        private void RequestDash(Egg egg, Vector2 dashDir, Vector2 steer)
        {
            if (!egg.CanDash)
            {
                return;
            }

            Vector2 direction;
            if (!TryNormalize(dashDir, out direction) && !TryNormalize(steer, out direction) && !TryNormalize(egg.Facing, out direction))
            {
                direction = new Vector2(0f, 1f);
            }

            egg.BufferedDashDir = direction;
            // At least long enough to be used in this very step, even with a zero DashBuffer.
            egg.DashBufferLeft = SafeClamp(config.DashBuffer, TimerEpsilon * 2f, MaxSeconds);
        }

        private void TryStartDash(Egg egg)
        {
            if (egg.DashBufferLeft <= 0f || egg.DashCooldownLeft > 0f || !egg.CanDash)
            {
                return;
            }

            Vector2 direction = egg.BufferedDashDir;
            egg.DashBufferLeft = 0f;
            egg.DashTimeLeft = SafeClamp(egg.Stats.DashDuration, 0f, MaxSeconds);
            egg.DashCooldownLeft = SafeClamp(egg.Stats.DashCooldown, 0f, MaxSeconds);

            // Never slower than DashSpeed along the dash, but keep extra speed the egg already had that way.
            float along = Vector2.Dot(egg.Velocity, direction);
            egg.Velocity = direction * Mathf.Max(SafeClamp(egg.Stats.DashSpeed, 0f, MaxSpeedLimit), along);
            egg.Facing = direction;
            egg.Look = direction;

            DashEvent dash;
            dash.Egg = egg;
            dash.Position = egg.Position;
            dash.Direction = direction;
            EnqueueDash(dash);
        }

        /// <summary>
        /// Steering acceleration (weaker while stunned). Steering may turn the egg at any speed, but never
        /// pushes it faster than the larger of Stats.MaxSpeed and the speed it already had.
        /// </summary>
        private Vector2 ApplySteering(Egg egg, Vector2 velocity, Vector2 steer, float dt)
        {
            if (egg.StunLeft > 0f)
            {
                steer *= Mathf.Max(0f, config.StunSteerMult);
            }

            if (steer.sqrMagnitude <= 0f)
            {
                return velocity;
            }

            float speedBefore = velocity.magnitude;
            Vector2 next = velocity + steer * (SafeClamp(egg.Stats.Acceleration, 0f, MaxAcceleration) * dt);
            float limit = Mathf.Max(MaxSpeedOf(egg), speedBefore);
            float speedAfter = next.magnitude;
            if (speedAfter > limit && speedAfter > 0f)
            {
                next *= limit / speedAfter;
            }

            return next;
        }

        /// <summary>The part of the speed above Stats.MaxSpeed decays by OverspeedDrag per second.</summary>
        private Vector2 ApplyOverspeedDrag(Egg egg, Vector2 velocity, float dt)
        {
            float maxSpeed = MaxSpeedOf(egg);
            float speed = velocity.magnitude;
            if (speed <= maxSpeed || speed <= 0f)
            {
                return velocity;
            }

            float excess = (speed - maxSpeed) * Mathf.Max(0f, 1f - config.OverspeedDrag * dt);
            return velocity * ((maxSpeed + excess) / speed);
        }

        private static void UpdateFacing(Egg egg, Vector2 steer, float steerLength)
        {
            float speed = egg.Velocity.magnitude;
            if (speed > FacingMinSpeed)
            {
                egg.Facing = egg.Velocity / speed;
            }
            else if (steerLength > FacingMinSteer)
            {
                egg.Facing = steer / steerLength;
            }
        }

        // ---- Egg against egg ----

        /// <summary>First contact pass: separation, bounce, spin kick and damage for every touching pair.</summary>
        private void CollideEggs()
        {
            int count = eggs.Count;
            for (int i = 0; i < count; i++)
            {
                Egg a = eggs[i];
                if (!a.Alive)
                {
                    continue;
                }

                for (int j = i + 1; j < count; j++)
                {
                    Egg b = eggs[j];
                    if (!b.Alive)
                    {
                        continue;
                    }

                    CollidePair(a, b);
                    if (!a.Alive)
                    {
                        // Crushed: it takes part in nothing else this step.
                        break;
                    }
                }
            }
        }

        private void CollidePair(Egg a, Egg b)
        {
            float radiusA = RadiusOf(a);
            float radiusB = RadiusOf(b);
            float reach = radiusA + radiusB;
            Vector2 delta = b.Position - a.Position;
            float distanceSqr = delta.sqrMagnitude;
            if (distanceSqr >= reach * reach)
            {
                return;
            }

            float distance = Mathf.Sqrt(distanceSqr);
            Vector2 normal = distance > 1e-5f ? delta / distance : new Vector2(1f, 0f);
            float inverseA = 1f / MassOf(a);
            float inverseB = 1f / MassOf(b);
            float inverseSum = inverseA + inverseB;

            // Push apart along the normal so they just touch. The lighter egg moves more.
            float penetration = reach - distance;
            a.Position -= normal * (penetration * inverseA / inverseSum);
            b.Position += normal * (penetration * inverseB / inverseSum);

            float closing = Vector2.Dot(a.Velocity - b.Velocity, normal);
            if (closing <= 0f)
            {
                return;
            }

            Vector2 velocityA = a.Velocity;
            Vector2 velocityB = b.Velocity;

            // Bounce: impulse along the normal with restitution, split by inverse mass.
            float impulse = (1f + Mathf.Max(0f, config.EggRestitution)) * closing / inverseSum;
            a.Velocity -= normal * (impulse * inverseA);
            b.Velocity += normal * (impulse * inverseB);

            if (closing >= config.SpinKickMinSpeed)
            {
                ApplySpinKick(a, b, normal, impulse, radiusA, radiusB, inverseA, inverseB);
            }

            ResolveImpact(a, b, normal, velocityA, velocityB, closing, radiusA);
        }

        /// <summary>
        /// The Beyblade deflection. Spinning surfaces slide past each other at the contact, and friction pushes
        /// the two eggs sideways in opposite directions. Same spin directions kick hardest, opposite spins on
        /// equal sizes cancel. The kick is a share of the normal impulse, capped at SpinKickCap m/s per egg.
        /// </summary>
        private void ApplySpinKick(Egg a, Egg b, Vector2 normal, float impulse, float radiusA, float radiusB, float inverseA, float inverseB)
        {
            float spin = a.SpinDir * radiusA + b.SpinDir * radiusB;
            if (spin == 0f || config.SpinKick <= 0f)
            {
                return;
            }

            float strength = Mathf.Abs(spin) / (radiusA + radiusB);
            float kick = config.SpinKick * impulse * strength;
            float cap = Mathf.Max(0f, config.SpinKickCap);
            float largestInverse = Mathf.Max(inverseA, inverseB);
            if (kick * largestInverse > cap)
            {
                kick = cap / largestInverse;
            }

            // Clockwise spin: A's surface at the contact slides along -Perp(normal), dragging B with it.
            Vector2 tangent = Perp(normal) * (spin > 0f ? -1f : 1f);
            b.Velocity += tangent * (kick * inverseB);
            a.Velocity -= tangent * (kick * inverseA);
        }

        /// <summary>Second contact pass: positions only, to undo overlaps left by the first pass and the rim.</summary>
        private void SeparateEggs()
        {
            int count = eggs.Count;
            for (int i = 0; i < count; i++)
            {
                Egg a = eggs[i];
                if (!a.Alive)
                {
                    continue;
                }

                for (int j = i + 1; j < count; j++)
                {
                    Egg b = eggs[j];
                    if (!b.Alive)
                    {
                        continue;
                    }

                    float reach = RadiusOf(a) + RadiusOf(b);
                    Vector2 delta = b.Position - a.Position;
                    float distanceSqr = delta.sqrMagnitude;
                    if (distanceSqr >= reach * reach)
                    {
                        continue;
                    }

                    float distance = Mathf.Sqrt(distanceSqr);
                    Vector2 normal = distance > 1e-5f ? delta / distance : new Vector2(1f, 0f);
                    float inverseA = 1f / MassOf(a);
                    float inverseB = 1f / MassOf(b);
                    float inverseSum = inverseA + inverseB;
                    float penetration = reach - distance;
                    a.Position -= normal * (penetration * inverseA / inverseSum);
                    b.Position += normal * (penetration * inverseB / inverseSum);
                }
            }
        }

        // ---- The rim ----

        /// <summary>
        /// Keep every egg center within ArenaRadius minus its radius. On the first pass an egg moving outward
        /// bounces with RimRestitution, gets the rim spin kick and may take wall slam damage. The second pass
        /// only clamps and removes any outward speed.
        /// </summary>
        private void ContainInRim(bool firstPass)
        {
            float arenaRadius = Mathf.Max(0f, config.ArenaRadius);
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive)
                {
                    continue;
                }

                float limit = Mathf.Max(0f, arenaRadius - RadiusOf(egg));
                float distance = egg.Position.magnitude;
                if (distance <= limit)
                {
                    continue;
                }

                Vector2 outward = distance > 1e-5f ? egg.Position / distance : new Vector2(1f, 0f);
                egg.Position = outward * limit;

                float outSpeed = Vector2.Dot(egg.Velocity, outward);
                if (outSpeed <= 0f)
                {
                    continue;
                }

                if (!firstPass)
                {
                    egg.Velocity -= outward * outSpeed;
                    continue;
                }

                egg.Velocity -= outward * ((1f + Mathf.Max(0f, config.RimRestitution)) * outSpeed);

                if (outSpeed >= config.SpinKickMinSpeed)
                {
                    // The spinning surface slides along the rim and friction pushes the egg the other way:
                    // a clockwise egg touching the rim moves along +Perp(outward).
                    float kick = Mathf.Min(config.RimSpinKick * outSpeed, Mathf.Max(0f, config.SpinKickCap));
                    if (kick > 0f)
                    {
                        egg.Velocity += Perp(outward) * (kick * egg.SpinDir);
                    }
                }

                ResolveWallHit(egg, outward, outSpeed, arenaRadius);
            }
        }

        // ---- Safety net ----

        /// <summary>
        /// Last line of defense, run once at the end of every step: whatever bad input got this far (a broken
        /// stat, a NaN in the tuning), no egg leaves the step with a non-finite position, velocity, shell,
        /// facing or hammer angle, nor with a look that is not a finite unit vector.
        /// </summary>
        private void EnforceFiniteState()
        {
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!IsFinite(egg.Position))
                {
                    egg.Position = ClampInsideRim(IsFinite(egg.PrevPosition) ? egg.PrevPosition : Vector2.zero, RadiusOf(egg));
                    if (!IsFinite(egg.Position))
                    {
                        egg.Position = Vector2.zero;
                    }
                }

                if (!IsFinite(egg.Velocity))
                {
                    egg.Velocity = Vector2.zero;
                }

                if (!(egg.Shell >= 0f))
                {
                    egg.Shell = 0f;
                }
                else if (egg.Shell > MaxAmount)
                {
                    egg.Shell = MaxAmount;
                }

                Vector2 facing;
                if (!TryNormalize(egg.Facing, out facing))
                {
                    egg.Facing = new Vector2(0f, 1f);
                }

                // The same repair for Look, which the front guard measures angles from, so it also must stay unit.
                Vector2 look;
                if (!TryNormalize(egg.Look, out look))
                {
                    egg.Look = new Vector2(0f, 1f);
                }
                else if (Mathf.Abs(egg.Look.sqrMagnitude - 1f) > LookUnitSlack)
                {
                    egg.Look = look;
                }

                if (float.IsNaN(egg.AbilityAngle) || float.IsInfinity(egg.AbilityAngle))
                {
                    egg.AbilityAngle = 0f;
                }
            }
        }
    }
}
