using System.Collections.Generic;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>Shared helpers for the arena simulation tests.</summary>
    public static class SimTestUtil
    {
        public const float Dt = ArenaConfig.FixedDt;

        /// <summary>
        /// Every outside influence switched off (huge arena, no bowl, no drag, no spin kick, no knockback,
        /// no stun, no graces), so a test can switch on only the rule it checks. Damage rules stay at defaults.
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

        public EventLog(IArenaSim sim)
        {
            sim.Spawned += egg => { Spawns.Add(egg); Order.Add("Spawned:" + egg.Id); };
            sim.Removed += egg => { Removals.Add(egg); Order.Add("Removed:" + egg.Id); };
            sim.Launched += egg => { Launches.Add(egg); Order.Add("Launched:" + egg.Id); };
            sim.Hit += e => { Hits.Add(e); Order.Add("Hit:" + e.A.Id + "-" + e.B.Id); };
            sim.WallSlam += e => { WallSlams.Add(e); Order.Add("WallSlam:" + e.Egg.Id); };
            sim.Crushed += e => { Crushes.Add(e); Order.Add("Crushed:" + e.Victim.Id); };
            sim.Dashed += e => { Dashes.Add(e); Order.Add("Dashed:" + e.Egg.Id); };
            sim.Shockwave += e => { Shockwaves.Add(e); Order.Add("Shockwave:" + e.Source.Id); };
            sim.Healed += e => { Heals.Add(e); Order.Add("Healed:" + e.Egg.Id); };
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
        }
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

    /// <summary>Deterministic fighter: chases the nearest egg of the target team and dashes at it when close.</summary>
    public sealed class ChaseBrain : IEggBrain
    {
        public Team TargetTeam;
        public float DashRange = 3f;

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

            return control;
        }
    }
}
