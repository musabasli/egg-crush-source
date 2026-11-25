using UnityEngine;

// Combat half of ArenaSim: impact damage, launch, wall slam, crush, shockwave and heal.
//
// Impact damage (velocities from before the bounce):
//   n = unit normal from A to B, closing = dot(vA - vB, n).
//   No damage below MinImpact, while the pair is on PairHitCooldown, or while either egg has SpawnGrace.
//   weightA = massA * (max(0, dot(vA, n)) + ImpactMassBias), weightB likewise with -n.
//   shareA = weightA / (weightA + weightB); pool = (closing - MinImpact) * DamagePerSpeed.
//   toB = pool * 2 * shareA * A.ImpactDamage (* A.DashDamageMult while dashing, * LaunchDamageMult while launched).
//   toA mirrors it with 1 - shareA. So the egg that carries more speed and mass into the hit deals more and takes less.
//
// Who may hurt whom:
//   Different teams: always, except that a launched egg never hurts its launcher's team.
//   Same team: physics only, unless one of the two is launched. Then both take damage and the launcher
//   gets the credit for both.
//
// Launch: an enemy knocked to LaunchSpeed or faster by a damaging hit credited to the player becomes a
// projectile for LaunchDuration. Only the player's side turns enemies into projectiles this way. The Carrot
// Smash launches every egg it hits, with the swinging egg as launcher (see ArenaSim.Ability.cs).
//
// Armor: an egg that is swinging the hammer (Egg.IsUsingAbility) takes no damage, knockback, stun or launch
// from anything inside the sim. Only the explicit IArenaSim.Damage call gets through.

namespace EasterGame
{
    public sealed partial class ArenaSim
    {
        private struct PendingCrush
        {
            public Egg Victim;
            public Egg Killer;
            public Egg Credit;
            public CrushCause Cause;
            public int ChainDepth;
        }

        private float Intensity(float speed)
        {
            return Mathf.Clamp01(speed / Mathf.Max(0.01f, config.HitIntensitySpeed));
        }

        // ---- Impacts ----

        private void ResolveImpact(Egg a, Egg b, Vector2 normal, Vector2 velocityA, Vector2 velocityB, float closing, float radiusA)
        {
            float rawToA = 0f;
            float rawToB = 0f;
            Egg creditForA = null;
            Egg creditForB = null;

            if (closing >= config.MinImpact && a.SpawnGraceLeft <= 0f && b.SpawnGraceLeft <= 0f && !PairOnCooldown(a, b))
            {
                bool aHurtsB = CanHurt(a, b);
                bool bHurtsA = CanHurt(b, a);
                if (aHurtsB || bHurtsA)
                {
                    float bias = Mathf.Max(0f, config.ImpactMassBias);
                    float weightA = MassOf(a) * (Mathf.Max(0f, Vector2.Dot(velocityA, normal)) + bias);
                    float weightB = MassOf(b) * (Mathf.Max(0f, -Vector2.Dot(velocityB, normal)) + bias);
                    float total = weightA + weightB;
                    float shareA = total > 0f ? weightA / total : 0.5f;
                    float pool = (closing - config.MinImpact) * Mathf.Max(0f, config.DamagePerSpeed);

                    if (aHurtsB)
                    {
                        rawToB = pool * 2f * shareA * DamageMultiplier(a);
                        creditForB = CreditForHit(a, b);
                    }

                    if (bHurtsA)
                    {
                        rawToA = pool * 2f * (1f - shareA) * DamageMultiplier(b);
                        creditForA = CreditForHit(b, a);
                    }
                }
            }

            float toB = rawToB > 0f ? ApplyDamage(b, rawToB, a, creditForB, CrushCause.Impact, 0, true) : 0f;
            float toA = rawToA > 0f ? ApplyDamage(a, rawToA, b, creditForA, CrushCause.Impact, 0, true) : 0f;
            StunFromDamage(b, toB);
            StunFromDamage(a, toA);
            bool damaging = toA > 0f || toB > 0f;

            if (damaging || closing >= config.BumpEventMinSpeed)
            {
                HitEvent hit;
                hit.A = a;
                hit.B = b;
                hit.Point = a.Position + normal * radiusA;
                hit.Normal = normal;
                hit.ClosingSpeed = closing;
                hit.DamageToA = toA;
                hit.DamageToB = toB;
                hit.Intensity01 = Intensity(closing);
                hit.Damaging = damaging;
                hit.Tick = tick;
                hit.ByAbility = false;
                EnqueueHit(hit);
            }

            if (!damaging)
            {
                return;
            }

            StartPairCooldown(a, b);
            if (toB > 0f)
            {
                Knock(b, normal, toB, creditForB);
            }

            if (toA > 0f)
            {
                Knock(a, -normal, toA, creditForA);
            }
        }

        private static bool CanHurt(Egg dealer, Egg receiver)
        {
            if (dealer.IsLaunched && dealer.Launcher != null && dealer.Launcher.Team == receiver.Team)
            {
                return false;
            }

            if (dealer.Team != receiver.Team)
            {
                return true;
            }

            return dealer.IsLaunched || receiver.IsLaunched;
        }

        /// <summary>Who scores the damage the dealer does to the receiver.</summary>
        private static Egg CreditForHit(Egg dealer, Egg receiver)
        {
            if (dealer.IsLaunched && dealer.Launcher != null)
            {
                return dealer.Launcher;
            }

            if (dealer.Team == receiver.Team && receiver.IsLaunched && receiver.Launcher != null)
            {
                // A launched egg broke on a teammate: still the launcher's doing.
                return receiver.Launcher;
            }

            return dealer;
        }

        /// <summary>The egg that gets the credit for anything this egg does: its launcher while launched, else itself.</summary>
        private static Egg CreditOwner(Egg egg)
        {
            return egg.IsLaunched && egg.Launcher != null ? egg.Launcher : egg;
        }

        private float DamageMultiplier(Egg dealer)
        {
            float multiplier = SafeClamp(dealer.Stats.ImpactDamage, 0f, MaxMultiplier);
            if (dealer.IsDashing)
            {
                multiplier *= SafeClamp(dealer.Stats.DashDamageMult, 0f, MaxMultiplier);
            }

            if (dealer.IsLaunched)
            {
                multiplier *= SafeClamp(config.LaunchDamageMult, 0f, MaxMultiplier);
            }

            return multiplier;
        }

        /// <summary>Extra speed away from the hit, per point of damage, divided by mass and capped. Then maybe launch.</summary>
        private void Knock(Egg victim, Vector2 direction, float damage, Egg credit)
        {
            if (victim.IsUsingAbility)
            {
                return;
            }

            float push = Mathf.Min(SafeClamp(config.KnockbackPerDamage, 0f, MaxMultiplier) * damage / MassOf(victim), SafeClamp(config.KnockbackCap, 0f, MaxSpeedLimit));
            if (push > 0f)
            {
                victim.Velocity += direction * push;
            }

            TryLaunch(victim, credit);
        }

        private void TryLaunch(Egg victim, Egg credit)
        {
            if (credit == null || !victim.Alive || victim.IsUsingAbility || !(config.LaunchDuration > 0f))
            {
                return;
            }

            if (credit.Team != Team.Player || victim.Team != Team.Enemy)
            {
                return;
            }

            float launchSpeed = Mathf.Max(0f, config.LaunchSpeed);
            if (victim.Velocity.sqrMagnitude < launchSpeed * launchSpeed)
            {
                return;
            }

            bool wasLaunched = victim.IsLaunched;
            victim.LaunchedTimeLeft = SafeClamp(config.LaunchDuration, 0f, MaxSeconds);
            victim.Launcher = credit;
            if (!wasLaunched)
            {
                Enqueue(EventKind.Launched, victim);
            }
        }

        /// <summary>Launch an egg no matter how fast it moves (the Carrot Smash), with this launcher.</summary>
        private void ForceLaunch(Egg victim, Egg launcher)
        {
            float duration = SafeClamp(config.LaunchDuration, 0f, MaxSeconds);
            if (!victim.Alive || victim.IsUsingAbility || !(duration > 0f))
            {
                return;
            }

            bool wasLaunched = victim.IsLaunched;
            if (duration > victim.LaunchedTimeLeft)
            {
                victim.LaunchedTimeLeft = duration;
            }

            victim.Launcher = launcher;
            if (!wasLaunched)
            {
                Enqueue(EventKind.Launched, victim);
            }
        }

        // ---- Shell ----

        /// <summary>
        /// Take shell from an egg and return how much was taken (zero if something blocked it). Records the
        /// attacker for the kill credit window, starts the player's hurt grace, and queues a crush at zero.
        /// A null attacker (wall slam, anonymous damage) leaves the kill to the last attacker, if still recent.
        /// With respectGrace, SpawnGrace, PlayerHurtGrace and the swing armor block it. Stun is up to the caller.
        /// </summary>
        private float ApplyDamage(Egg victim, float amount, Egg attacker, Egg credit, CrushCause cause, int chainDepth, bool respectGrace)
        {
            if (!victim.Alive || !(amount > 0f))
            {
                return 0f;
            }

            if (respectGrace)
            {
                if (victim.SpawnGraceLeft > 0f || victim.IsUsingAbility)
                {
                    return 0f;
                }

                if (victim.Team == Team.Player && victim.HurtGraceLeft > 0f)
                {
                    return 0f;
                }
            }

            if (amount > MaxAmount)
            {
                amount = MaxAmount;
            }

            victim.Shell -= amount;

            if (victim.Team == Team.Player)
            {
                victim.HurtGraceLeft = Mathf.Max(victim.HurtGraceLeft, SafeClamp(config.PlayerHurtGrace, 0f, MaxSeconds));
            }

            if (attacker != null && attacker != victim)
            {
                RecordAttacker(victim, attacker, credit);
            }

            if (!(victim.Shell > 0f))
            {
                victim.Shell = 0f;
                victim.Alive = false;

                PendingCrush crush;
                crush.Victim = victim;
                crush.Killer = attacker != null ? attacker : victim.LastAttacker;
                crush.Credit = attacker != null ? credit : victim.AttackerCredit;
                crush.Cause = cause;
                crush.ChainDepth = chainDepth;
                pendingCrushes.Add(crush);
            }

            return amount;
        }

        /// <summary>Remember who hit this egg last and who scores if it is crushed soon.</summary>
        private void RecordAttacker(Egg victim, Egg attacker, Egg credit)
        {
            victim.LastAttacker = attacker;
            victim.AttackerCredit = credit;
            victim.AttackerTimeLeft = SafeClamp(config.KillCreditWindow, 0f, MaxSeconds);
        }

        /// <summary>Stun for at least this long. The swing armor blocks it.</summary>
        private static void Stun(Egg egg, float seconds)
        {
            if (egg.IsUsingAbility || !(seconds > egg.StunLeft))
            {
                return;
            }

            egg.StunLeft = seconds;
        }

        /// <summary>The stun that comes with losing shell: StunPerDamage per point, up to StunCap.</summary>
        private void StunFromDamage(Egg egg, float damage)
        {
            if (!(damage > 0f))
            {
                return;
            }

            float seconds = Mathf.Min(damage * SafeClamp(config.StunPerDamage, 0f, MaxSeconds), SafeClamp(config.StunCap, 0f, MaxSeconds));
            Stun(egg, seconds);
        }

        /// <summary>
        /// Restore shell, never above MaxShell. A shell already above MaxShell is brought down to it. With a
        /// broken MaxShell (NaN or negative) nothing changes.
        /// </summary>
        private void HealInternal(Egg egg, float amount)
        {
            float maxShell = egg.Stats.MaxShell;
            if (!(maxShell >= 0f))
            {
                return;
            }

            if (maxShell > MaxAmount)
            {
                maxShell = MaxAmount;
            }

            if (egg.Shell > maxShell)
            {
                egg.Shell = maxShell;
                return;
            }

            float room = maxShell - egg.Shell;
            float gained = amount < room ? amount : room;
            if (!(gained > 0f))
            {
                return;
            }

            egg.Shell += gained;

            HealEvent heal;
            heal.Egg = egg;
            heal.Amount = gained;
            EnqueueHeal(heal);
        }

        // ---- The rim ----

        private void ResolveWallHit(Egg egg, Vector2 outward, float speed, float arenaRadius)
        {
            float damage = 0f;
            if (speed > config.WallSlamMinSpeed && egg.WallSlamCooldownLeft <= 0f)
            {
                float raw = (speed - config.WallSlamMinSpeed) * SafeClamp(config.WallSlamDamagePerSpeed, 0f, MaxMultiplier) * SafeClamp(egg.Stats.WallSlamTaken, 0f, MaxMultiplier);
                damage = ApplyDamage(egg, raw, null, null, CrushCause.WallSlam, 0, true);
                StunFromDamage(egg, damage);
                if (damage > 0f)
                {
                    egg.WallSlamCooldownLeft = SafeClamp(config.WallSlamCooldown, 0f, MaxSeconds);
                }
            }

            // Harmless bounces still raise an event for effects, at most once per WallSlamCooldown.
            bool notable = speed >= config.BumpEventMinSpeed;
            if (damage <= 0f && (!notable || egg.WallEventCooldownLeft > 0f))
            {
                return;
            }

            egg.WallEventCooldownLeft = Mathf.Max(0f, config.WallSlamCooldown);

            WallSlamEvent slam;
            slam.Egg = egg;
            slam.Point = outward * arenaRadius;
            slam.Normal = -outward;
            slam.Speed = speed;
            slam.Damage = damage;
            slam.Intensity01 = Intensity(speed);
            EnqueueWallSlam(slam);
        }

        // ---- Crushes ----

        /// <summary>
        /// Raise Crushed for every egg that reached zero shell, then apply the credit egg's HealOnCrush and
        /// crush shockwave. Eggs crushed by a shockwave are appended and handled in this same loop (chains).
        /// </summary>
        private void ResolveCrushes()
        {
            for (int i = 0; i < pendingCrushes.Count; i++)
            {
                PendingCrush crush = pendingCrushes[i];
                Egg victim = crush.Victim;

                CrushEvent crushed;
                crushed.Victim = victim;
                crushed.Killer = crush.Killer;
                crushed.Credit = crush.Credit;
                crushed.Position = victim.Position;
                crushed.Velocity = victim.Velocity;
                crushed.Cause = crush.Cause;
                crushed.ChainDepth = crush.ChainDepth;
                EnqueueCrush(crushed);

                Egg credit = crush.Credit;
                if (credit == null || !credit.Alive)
                {
                    continue;
                }

                float heal = SafeClamp(credit.Stats.HealOnCrush, 0f, MaxAmount);
                if (heal > 0f)
                {
                    HealInternal(credit, heal);
                }

                float shockwaveRadius = SafeClamp(credit.Stats.CrushShockwaveRadius, 0f, MaxRadius * 10f);
                if (shockwaveRadius > 0f)
                {
                    ReleaseShockwave(credit, victim.Position, shockwaveRadius, crush.ChainDepth + 1);
                }
            }

            pendingCrushes.Clear();
        }

        /// <summary>
        /// Push and hurt every alive egg of another team than the source within the radius (touching counts).
        /// The push is ShockwavePush divided by mass, fading to ShockwaveEdgePush of it at the edge.
        /// </summary>
        private void ReleaseShockwave(Egg source, Vector2 center, float radius, int chainDepth)
        {
            ShockwaveEvent wave;
            wave.Source = source;
            wave.Center = center;
            wave.Radius = radius;
            EnqueueShockwave(wave);

            float edgePush = SafeClamp(config.ShockwaveEdgePush, 0f, 1f);
            float push = SafeClamp(config.ShockwavePush, 0f, MaxSpeedLimit);
            float damage = SafeClamp(config.ShockwaveDamage, 0f, MaxAmount);
            for (int i = 0; i < eggs.Count; i++)
            {
                Egg egg = eggs[i];
                if (!egg.Alive || egg == source || egg.Team == source.Team || egg.IsUsingAbility)
                {
                    // A swinging egg shrugs the shockwave off entirely.
                    continue;
                }

                Vector2 delta = egg.Position - center;
                float distance = delta.magnitude;
                float reach = radius + RadiusOf(egg);
                if (distance > reach)
                {
                    continue;
                }

                Vector2 direction = distance > 1e-5f ? delta / distance : egg.Facing;
                float falloff = Mathf.Lerp(1f, edgePush, distance / reach);
                egg.Velocity += direction * (push * falloff / MassOf(egg));

                float dealt = ApplyDamage(egg, damage, source, source, CrushCause.Shockwave, chainDepth, true);
                StunFromDamage(egg, dealt);
                if (dealt > 0f)
                {
                    TryLaunch(egg, source);
                }
            }
        }

        // ---- Pair hit cooldown ----

        private bool PairOnCooldown(Egg a, Egg b)
        {
            int[] ids = a.PairIds;
            int[] until = a.PairUntilTick;
            for (int k = 0; k < Egg.PairSlots; k++)
            {
                if (ids[k] == b.Id && until[k] > tick)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartPairCooldown(Egg a, Egg b)
        {
            int steps = Mathf.CeilToInt(config.PairHitCooldown / ArenaConfig.FixedDt - 0.001f);
            int untilTick = tick + (steps > 1 ? steps : 1);
            RememberOpponent(a, b.Id, untilTick);
            RememberOpponent(b, a.Id, untilTick);
        }

        private static void RememberOpponent(Egg owner, int opponentId, int untilTick)
        {
            int[] ids = owner.PairIds;
            int[] until = owner.PairUntilTick;
            int slot = -1;
            for (int k = 0; k < Egg.PairSlots; k++)
            {
                if (ids[k] == opponentId)
                {
                    slot = k;
                    break;
                }
            }

            if (slot < 0)
            {
                // Reuse the slot that frees up first.
                slot = 0;
                for (int k = 1; k < Egg.PairSlots; k++)
                {
                    if (until[k] < until[slot])
                    {
                        slot = k;
                    }
                }
            }

            ids[slot] = opponentId;
            until[slot] = untilTick;
        }
    }
}
