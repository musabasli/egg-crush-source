using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>Shared helpers for the arena simulation tests.</summary>
    public static class SimTestUtil
    {
        public const float Dt = ArenaConfig.FixedDt;

        /// <summary>
        /// Every outside influence switched off (huge arena, no bowl, no drag, no spin kick, no knockback,
        /// no stun, no graces, no front guard), so a test can switch on only the rule it checks. The other damage
        /// rules stay at defaults. The front guard is off so that what the player takes does not depend on where it
        /// happens to look; GuardTests switches it on.
        /// </summary>
        public static ArenaConfig QuietConfig()
        {
            ArenaConfig config = new ArenaConfig();
            config.ArenaRadius = 1000f;
            config.BowlPull = 0f;
            config.Drag = 0f;
            config.OverspeedDrag = 0f;
            config.SpinKick = 0f;
            config.RimSpinKick = 0f;
            config.KnockbackPerDamage = 0f;
            config.StunPerDamage = 0f;
            config.PlayerHurtGrace = 0f;
            config.SpawnGrace = 0f;
            config.PlayerGuardArc = 0f;
            return config;
        }

        /// <summary>Plain stats: no dash, no upgrades, ImpactDamage 1, WallSlamTaken 1.</summary>
        public static EggStats Stats(float mass = 1f, float radius = 0.5f, float shell = 100f)
        {
            EggStats stats = new EggStats();
            stats.MaxShell = shell;
            stats.Mass = mass;
            stats.Radius = radius;
            stats.MaxSpeed = 7.5f;
            stats.Acceleration = 30f;
            stats.ImpactDamage = 1f;
            stats.DashSpeed = 0f;
            stats.DashDuration = 0.2f;
            stats.DashCooldown = 1f;
            stats.DashDamageMult = 1f;
            stats.WallSlamTaken = 1f;
            stats.CrushShockwaveRadius = 0f;
            stats.HealOnCrush = 0f;
            return stats;
        }

        /// <summary>Plain stats that can dash: 17 m/s for 0.2 s, 1 s cooldown, 1.5x damage while dashing.</summary>
        public static EggStats DasherStats(float mass = 1f, float radius = 0.5f, float shell = 100f)
        {
            EggStats stats = Stats(mass, radius, shell);
            stats.DashSpeed = 17f;
            stats.DashDuration = 0.2f;
            stats.DashCooldown = 1f;
            stats.DashDamageMult = 1.5f;
            return stats;
        }

        /// <summary>Plain stats with the Carrot Smash: 8 s cooldown, 3 m reach, 45 damage.</summary>
        public static EggStats AbilityStats(float mass = 1f, float radius = 0.5f, float shell = 100f)
        {
            EggStats stats = Stats(mass, radius, shell);
            stats.AbilityCooldown = 8f;
            stats.AbilityRadius = 3f;
            stats.AbilityDamage = 45f;
            return stats;
        }

        /// <summary>
        /// A small battle with every rule switched on: bowl, drag, spin kicks, dashes, launches, heal, shockwave
        /// and, when asked, the player's Carrot Smash with the given cooldown.
        /// </summary>
        public static ArenaSim BuildBattle(bool useAbility, float abilityCooldown)
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            EggStats player = EggPresets.Player();
            player.MaxShell = 400f;
            player.HealOnCrush = 4f;
            player.CrushShockwaveRadius = 2f;
            player.AbilityCooldown = useAbility ? abilityCooldown : 0f;
            ChaseBrain playerBrain = new ChaseBrain(Team.Enemy);
            playerBrain.UseAbility = useAbility;
            sim.Spawn(EggKind.Player, Team.Player, player, Vector2.zero, Vector2.zero, playerBrain, 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(6f, 0f), Vector2.zero, new ChaseBrain(Team.Player), 1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(-6f, 1f), Vector2.zero, new ChaseBrain(Team.Player), -1);
            sim.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(0f, 6f), Vector2.zero, new ChaseBrain(Team.Player), 1);
            sim.Spawn(EggKind.Tank, Team.Enemy, EggPresets.Tank(), new Vector2(0f, -6f), Vector2.zero, new ChaseBrain(Team.Player), -1);
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(4f, 4f), new Vector2(-3f, 2f), new ChaseBrain(Team.Player), 1);
            return sim;
        }

        /// <summary>Every number that matters, written exactly (round-trip format), plus the event log.</summary>
        public static string Snapshot(ArenaSim sim, EventLog log)
        {
            StringBuilder text = new StringBuilder();
            text.Append("tick ").Append(sim.Tick).Append(" alpha ").Append(F(sim.Alpha)).Append('\n');
            for (int i = 0; i < sim.Eggs.Count; i++)
            {
                Egg egg = sim.Eggs[i];
                text.Append(egg.Id)
                    .Append(" p ").Append(F(egg.Position.x)).Append(' ').Append(F(egg.Position.y))
                    .Append(" v ").Append(F(egg.Velocity.x)).Append(' ').Append(F(egg.Velocity.y))
                    .Append(" f ").Append(F(egg.Facing.x)).Append(' ').Append(F(egg.Facing.y))
                    .Append(" l ").Append(F(egg.Look.x)).Append(' ').Append(F(egg.Look.y))
                    .Append(" shell ").Append(F(egg.Shell))
                    .Append(" dash ").Append(F(egg.DashCooldownLeft)).Append(' ').Append(F(egg.DashTimeLeft))
                    .Append(" stun ").Append(F(egg.StunLeft))
                    .Append(" launch ").Append(F(egg.LaunchedTimeLeft))
                    .Append(" ability ").Append(F(egg.AbilityCooldownLeft)).Append(' ').Append(F(egg.AbilityTimeLeft)).Append(' ').Append(F(egg.AbilityAngle))
                    .Append('\n');
            }

            text.Append(string.Join(",", log.Order.ToArray())).Append('\n');
            for (int i = 0; i < log.Hits.Count; i++)
            {
                HitEvent hit = log.Hits[i];
                text.Append(hit.Tick).Append(':').Append(F(hit.ClosingSpeed)).Append('/').Append(F(hit.DamageToA)).Append('/').Append(F(hit.DamageToB))
                    .Append('/').Append(hit.GuardedA ? 'g' : '-').Append(hit.GuardedB ? 'g' : '-').Append(';');
            }

            return text.ToString();
        }

        private static string F(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>The difference between two angles wrapped to (-pi, pi], for comparing hammer angles.</summary>
        public static float AngleDelta(float a, float b)
        {
            float delta = Mathf.Repeat(a - b + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
            return delta;
        }

        /// <summary>Bearing of a point seen from another, in radians like Mathf.Atan2.</summary>
        public static float Bearing(Vector2 from, Vector2 to)
        {
            Vector2 offset = to - from;
            return Mathf.Atan2(offset.y, offset.x);
        }

        public static Egg SpawnPlayer(ArenaSim sim, Vector2 position, Vector2 velocity, EggStats stats, int spinDir = 1)
        {
            return sim.Spawn(EggKind.Player, Team.Player, stats, position, velocity, null, spinDir);
        }

        public static Egg SpawnEnemy(ArenaSim sim, Vector2 position, Vector2 velocity, EggStats stats, int spinDir = 1)
        {
            return sim.Spawn(EggKind.Chaser, Team.Enemy, stats, position, velocity, null, spinDir);
        }

        public static void Steps(IArenaSim sim, int count)
        {
            for (int i = 0; i < count; i++)
            {
                sim.Step();
            }
        }

        public static int StepsFor(float seconds)
        {
            return Mathf.RoundToInt(seconds / Dt);
        }
    }

    /// <summary>Records every sim event in the order it was raised.</summary>
    public sealed class EventLog
    {
        public readonly List<string> Order = new List<string>();
        public readonly List<Egg> Spawns = new List<Egg>();
        public readonly List<Egg> Removals = new List<Egg>();
        public readonly List<Egg> Launches = new List<Egg>();
        public readonly List<HitEvent> Hits = new List<HitEvent>();
        public readonly List<WallSlamEvent> WallSlams = new List<WallSlamEvent>();
        public readonly List<CrushEvent> Crushes = new List<CrushEvent>();
        public readonly List<DashEvent> Dashes = new List<DashEvent>();
        public readonly List<ShockwaveEvent> Shockwaves = new List<ShockwaveEvent>();
        public readonly List<HealEvent> Heals = new List<HealEvent>();
        public readonly List<AbilityEvent> AbilityStarts = new List<AbilityEvent>();
        public readonly List<Egg> AbilityEnds = new List<Egg>();

        /// <summary>Hammer hits (Hit events with ByAbility set) with the tick they happened in.</summary>
        public readonly List<HitEvent> HammerHits = new List<HitEvent>();

        public EventLog(IArenaSim sim)
        {
            sim.Spawned += egg => { Spawns.Add(egg); Order.Add("Spawned:" + egg.Id); };
            sim.Removed += egg => { Removals.Add(egg); Order.Add("Removed:" + egg.Id); };
            sim.Launched += egg => { Launches.Add(egg); Order.Add("Launched:" + egg.Id); };
            sim.Hit += e =>
            {
                Hits.Add(e);
                if (e.ByAbility)
                {
                    HammerHits.Add(e);
                    Order.Add("Hammer:" + e.A.Id + "-" + e.B.Id);
                }
                else
                {
                    Order.Add("Hit:" + e.A.Id + "-" + e.B.Id);
                }
            };
            sim.WallSlam += e => { WallSlams.Add(e); Order.Add("WallSlam:" + e.Egg.Id); };
            sim.Crushed += e => { Crushes.Add(e); Order.Add("Crushed:" + e.Victim.Id); };
            sim.Dashed += e => { Dashes.Add(e); Order.Add("Dashed:" + e.Egg.Id); };
            sim.Shockwave += e => { Shockwaves.Add(e); Order.Add("Shockwave:" + e.Source.Id); };
            sim.Healed += e => { Heals.Add(e); Order.Add("Healed:" + e.Egg.Id); };
            sim.AbilityStarted += e => { AbilityStarts.Add(e); Order.Add("AbilityStarted:" + e.Egg.Id); };
            sim.AbilityEnded += egg => { AbilityEnds.Add(egg); Order.Add("AbilityEnded:" + egg.Id); };
        }

        /// <summary>How many hammer hits this egg took.</summary>
        public int HammerHitsOn(Egg egg)
        {
            int count = 0;
            for (int i = 0; i < HammerHits.Count; i++)
            {
                if (HammerHits[i].B == egg)
                {
                    count++;
                }
            }

            return count;
        }

        public void Reset()
        {
            Order.Clear();
            Spawns.Clear();
            Removals.Clear();
            Launches.Clear();
            Hits.Clear();
            WallSlams.Clear();
            Crushes.Clear();
            Dashes.Clear();
            Shockwaves.Clear();
            Heals.Clear();
            AbilityStarts.Clear();
            AbilityEnds.Clear();
            HammerHits.Clear();
        }
    }

    /// <summary>Counts events without allocating (method handlers, no strings), for the allocation tests.</summary>
    public sealed class EventCounter
    {
        public int Total;
        public int AbilityStarts;
        public int HammerHits;

        public EventCounter(IArenaSim sim)
        {
            sim.Spawned += OnEgg;
            sim.Removed += OnEgg;
            sim.Launched += OnEgg;
            sim.Hit += OnHit;
            sim.WallSlam += OnWallSlam;
            sim.Crushed += OnCrush;
            sim.Dashed += OnDash;
            sim.Shockwave += OnShockwave;
            sim.Healed += OnHeal;
            sim.AbilityStarted += OnAbilityStarted;
            sim.AbilityEnded += OnEgg;
        }

        private void OnEgg(Egg egg) { Total++; }
        private void OnHit(HitEvent e) { Total++; if (e.ByAbility) { HammerHits++; } }
        private void OnWallSlam(WallSlamEvent e) { Total++; }
        private void OnCrush(CrushEvent e) { Total++; }
        private void OnDash(DashEvent e) { Total++; }
        private void OnShockwave(ShockwaveEvent e) { Total++; }
        private void OnHeal(HealEvent e) { Total++; }
        private void OnAbilityStarted(AbilityEvent e) { Total++; AbilityStarts++; }
    }

    /// <summary>Replays a fixed control every step, with a one-shot dash on request. Counts its calls.</summary>
    public sealed class FixedBrain : IEggBrain
    {
        public EggControl Control;
        public bool DashNext;
        public int Calls;

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            Calls++;
            EggControl control = Control;
            if (DashNext)
            {
                control.Dash = true;
                DashNext = false;
            }

            return control;
        }
    }

    /// <summary>
    /// Deterministic fighter: chases the nearest egg of the target team, dashes at it when close, and (with
    /// UseAbility) swings the Carrot Smash when it is in reach.
    /// </summary>
    public sealed class ChaseBrain : IEggBrain
    {
        public Team TargetTeam;
        public float DashRange = 3f;
        public bool UseAbility;

        public ChaseBrain(Team targetTeam)
        {
            TargetTeam = targetTeam;
        }

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            EggControl control = new EggControl();
            Egg target = sim.Nearest(self.Position, TargetTeam, self);
            if (target == null)
            {
                control.Steer = SimMath.Seek(self, Vector2.zero, 2f);
                return control;
            }

            control.Steer = SimMath.Seek(self, target.Position, 0f);
            Vector2 toTarget = target.Position - self.Position;
            if (self.CanDash && self.DashCooldownLeft <= 0f && toTarget.sqrMagnitude < DashRange * DashRange)
            {
                control.Dash = true;
                control.DashDir = toTarget;
            }

            float reach = self.Stats.AbilityRadius + target.Stats.Radius;
            if (UseAbility && self.HasAbility && self.AbilityCooldownLeft <= 0f && !self.IsUsingAbility && toTarget.sqrMagnitude < reach * reach)
            {
                control.Ability = true;
            }

            return control;
        }
    }
}
