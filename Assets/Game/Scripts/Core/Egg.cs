using UnityEngine;

// Shared by the simulation, the view and the game loop.
// The simulation may add its own private bookkeeping in another part of this partial class
// (Assets/Game/Scripts/Sim/Egg.Sim.cs), using internal or private members only.

namespace EasterGame
{
    /// <summary>
    /// One egg in the arena: identity, stats, and the state the simulation writes each fixed step.
    /// Views and brains read it. Only the sim writes Position, Velocity, Shell and the timers;
    /// everyone else changes an egg through IArenaSim (Heal, Damage, Despawn) or through Stats.
    /// </summary>
    public sealed partial class Egg
    {
        // ---- Identity: set at spawn, never changes ----

        /// <summary>Unique per sim, counting up from 1. Never reused.</summary>
        public int Id;
        public Team Team;
        public EggKind Kind;
        /// <summary>+1 or -1. Direction of the spin, for the spin kick and for the visual rotation.</summary>
        public int SpinDir = 1;
        /// <summary>Body color for views. Set by whoever spawns the egg, right after Spawn returns.</summary>
        public Color Tint = Palette.Neutral;

        // ---- Stats: tuning and upgrades write here (must stay a field, not a property) ----

        public EggStats Stats;

        // ---- State: written by the simulation only ----

        /// <summary>Position on the arena plane after the latest fixed step.</summary>
        public Vector2 Position;
        /// <summary>Position after the step before that. Use RenderPosition for drawing.</summary>
        public Vector2 PrevPosition;
        public Vector2 Velocity;
        /// <summary>Unit vector: the last meaningful direction of travel or steering. Never zero.</summary>
        public Vector2 Facing = new Vector2(0f, 1f);
        /// <summary>
        /// Unit vector: where the egg is looking. It follows the steering (EggControl.Steer), and a dash turns
        /// it to the dash direction. With no steering it keeps its last direction, so drifting and knockback
        /// never turn it. Never zero. The player's front guard is centered on it (ArenaConfig.PlayerGuardArc).
        /// </summary>
        public Vector2 Look = new Vector2(0f, 1f);
        /// <summary>Current shell (hit points). Zero means crushed.</summary>
        public float Shell;
        /// <summary>Seconds until the next dash is allowed.</summary>
        public float DashCooldownLeft;
        /// <summary>Seconds left of the current dash. Zero when not dashing.</summary>
        public float DashTimeLeft;
        /// <summary>Seconds of stun left. Steering is weak while stunned.</summary>
        public float StunLeft;
        /// <summary>Seconds left as a launched projectile that can hurt its own team.</summary>
        public float LaunchedTimeLeft;
        /// <summary>Seconds until the active ability can be used again.</summary>
        public float AbilityCooldownLeft;
        /// <summary>Seconds left of the current ability swing. Zero when not swinging.</summary>
        public float AbilityTimeLeft;
        /// <summary>
        /// Where the hammer points right now, as an angle in radians on the arena plane
        /// (Mathf.Atan2(direction.y, direction.x) of a sim direction). Only meaningful while IsUsingAbility.
        /// </summary>
        public float AbilityAngle;
        /// <summary>False once crushed or despawned. Dead eggs are no longer in IArenaSim.Eggs.</summary>
        public bool Alive;
        /// <summary>The last egg that damaged or launched this one, while the kill credit window lasts. May be null.</summary>
        public Egg LastAttacker;

        // ---- Control ----

        /// <summary>The latest control input. Written by the sim from Brain.Think, or directly when Brain is null (tests).</summary>
        public EggControl Control;
        /// <summary>Who decides for this egg. May be null.</summary>
        public IEggBrain Brain;

        // ---- Derived helpers ----

        /// <summary>0..1 shell remaining.</summary>
        public float ShellFraction
        {
            get { return Stats.MaxShell > 0f ? Mathf.Clamp01(Shell / Stats.MaxShell) : 0f; }
        }

        /// <summary>0 when the dash is ready, 1 right after dashing.</summary>
        public float DashCooldown01
        {
            get { return Stats.DashCooldown > 0f ? Mathf.Clamp01(DashCooldownLeft / Stats.DashCooldown) : 0f; }
        }

        public bool CanDash
        {
            get { return Stats.DashSpeed > 0f; }
        }

        public bool IsDashing
        {
            get { return DashTimeLeft > 0f; }
        }

        public bool IsLaunched
        {
            get { return LaunchedTimeLeft > 0f; }
        }

        public bool IsStunned
        {
            get { return StunLeft > 0f; }
        }

        /// <summary>True if this egg has the active ability at all.</summary>
        public bool HasAbility
        {
            get { return Stats.AbilityCooldown > 0f; }
        }

        /// <summary>True while the hammer is swinging.</summary>
        public bool IsUsingAbility
        {
            get { return AbilityTimeLeft > 0f; }
        }

        /// <summary>0 when the ability is ready, 1 right after using it.</summary>
        public float AbilityCooldown01
        {
            get { return Stats.AbilityCooldown > 0f ? Mathf.Clamp01(AbilityCooldownLeft / Stats.AbilityCooldown) : 0f; }
        }

        public float Speed
        {
            get { return Velocity.magnitude; }
        }

        /// <summary>Smoothed position for drawing: blend of the last two fixed steps by IArenaSim.Alpha.</summary>
        public Vector2 RenderPosition(float alpha)
        {
            return Vector2.LerpUnclamped(PrevPosition, Position, alpha);
        }
    }
}
