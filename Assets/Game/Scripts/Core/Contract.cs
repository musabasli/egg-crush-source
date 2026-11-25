using System;
using System.Collections.Generic;
using UnityEngine;

// The shared types and interfaces: the simulation, the view and the game loop all code against this file.
//
// Coordinates: the arena is a disc on the world XZ plane, centered on the world origin.
// The simulation works in 2D: a sim Vector2 (x, y) is world (x, 0, y). Always convert with
// SimMath.ToWorld / SimMath.ToSim. Never assign a Vector3 to a Vector2 (Unity keeps x, y, not x, z).
// Units: meters, seconds, meters per second.

namespace EasterGame
{
    /// <summary>Which side an egg fights for.</summary>
    public enum Team
    {
        Player = 0,
        Enemy = 1
    }

    /// <summary>A tag for views, brains and scoring. The simulation itself ignores it.</summary>
    public enum EggKind
    {
        Player = 0,
        Chaser = 1,
        Charger = 2,
        Tank = 3
    }

    /// <summary>What finished an egg off.</summary>
    public enum CrushCause
    {
        Impact = 0,
        WallSlam = 1,
        Shockwave = 2,
        Ability = 3
    }

    /// <summary>
    /// What one egg wants to do this fixed step. Written by a brain, read by the simulation.
    /// </summary>
    public struct EggControl
    {
        /// <summary>
        /// Steering on the arena plane (x = world X, y = world Z). Its length (0..1) is the throttle,
        /// anything longer is clamped. The sim accelerates the egg by Steer * Stats.Acceleration.
        /// </summary>
        public Vector2 Steer;

        /// <summary>
        /// One-shot dash request. Set it true for one Think call. The sim starts the dash if the
        /// cooldown is over, and otherwise remembers the request for ArenaConfig.DashBuffer seconds.
        /// Eggs whose Stats.DashSpeed is zero cannot dash.
        /// </summary>
        public bool Dash;

        /// <summary>
        /// Direction of the requested dash. If it is (near) zero the sim uses Steer, then Egg.Facing.
        /// It does not need to be normalized.
        /// </summary>
        public Vector2 DashDir;

        /// <summary>
        /// 0..1 wind-up. While above zero the sim brakes the egg hard. Views show it as the charge
        /// telegraph (shake, red tint). A charger raises it over its telegraph time, then dashes.
        /// </summary>
        public float Windup;

        /// <summary>
        /// One-shot request to use the active ability (the Carrot Smash). Set it true for one Think call.
        /// The sim starts the swing if the ability cooldown is over, and otherwise remembers the request
        /// for ArenaConfig.DashBuffer seconds. Eggs whose Stats.AbilityCooldown is zero have no ability.
        /// </summary>
        public bool Ability;
    }

    /// <summary>
    /// Decides what an egg does. Implemented by the player input and the enemy AIs.
    /// </summary>
    public interface IEggBrain
    {
        /// <summary>
        /// Called by the sim once per fixed step for each alive egg, in spawn order, before movement.
        /// A rendered frame can contain zero, one or several fixed steps. Must not allocate.
        /// </summary>
        EggControl Think(IArenaSim sim, Egg self, float dt);
    }

    /// <summary>
    /// Everything about an egg that tuning and upgrades can change. A plain struct of public fields.
    /// The sim reads it every step, so an upgrade is simply: egg.Stats.Mass *= 1.2f;
    /// Starting values live in EggPresets.
    /// </summary>
    [Serializable]
    public struct EggStats
    {
        /// <summary>Full shell (hit points).</summary>
        public float MaxShell;
        /// <summary>Mass. Heavier eggs push harder and are pushed less.</summary>
        public float Mass;
        /// <summary>Collision radius in meters. Views scale the egg from it.</summary>
        public float Radius;
        /// <summary>Top speed from steering alone. Dashes and knockback may exceed it for a moment.</summary>
        public float MaxSpeed;
        /// <summary>Steering acceleration at full throttle.</summary>
        public float Acceleration;
        /// <summary>Multiplier on the damage this egg deals with impacts.</summary>
        public float ImpactDamage;
        /// <summary>Speed during a dash. Zero means this egg cannot dash.</summary>
        public float DashSpeed;
        /// <summary>How long a dash lasts.</summary>
        public float DashDuration;
        /// <summary>Seconds between dashes.</summary>
        public float DashCooldown;
        /// <summary>Extra damage multiplier while this egg is dashing.</summary>
        public float DashDamageMult;
        /// <summary>Multiplier on wall slam damage this egg takes (1 = full, 0.35 = sturdy).</summary>
        public float WallSlamTaken;
        /// <summary>Radius of the shockwave released when this egg crushes another. Zero = none.</summary>
        public float CrushShockwaveRadius;
        /// <summary>Shell healed each time this egg crushes another.</summary>
        public float HealOnCrush;
        /// <summary>Seconds between uses of the active ability (the Carrot Smash). Zero means this egg has no ability.</summary>
        public float AbilityCooldown;
        /// <summary>Reach of the hammer swing, measured from the egg's center.</summary>
        public float AbilityRadius;
        /// <summary>Shell the swing removes from each egg it hits (multiplied by ImpactDamage).</summary>
        public float AbilityDamage;
    }

    /// <summary>Two eggs touched. Raised for damaging hits and for harmless bumps above ArenaConfig.BumpEventMinSpeed.</summary>
    public struct HitEvent
    {
        public Egg A;
        public Egg B;
        /// <summary>Contact point on the arena plane.</summary>
        public Vector2 Point;
        /// <summary>Unit normal pointing from A to B.</summary>
        public Vector2 Normal;
        /// <summary>How fast the two were closing along the normal, before the bounce.</summary>
        public float ClosingSpeed;
        public float DamageToA;
        public float DamageToB;
        /// <summary>0..1 strength of the hit for effects (shake, flash, hit-stop).</summary>
        public float Intensity01;
        /// <summary>True if either egg lost shell.</summary>
        public bool Damaging;
        public int Tick;
        /// <summary>
        /// True when this is the Carrot Smash hammer hitting B (A is the egg swinging it). Then ClosingSpeed
        /// is zero, DamageToA is zero, Point is on B's edge facing A, and Intensity01 is one.
        /// </summary>
        public bool ByAbility;
        /// <summary>
        /// True when A took damage in this hit and its front guard cut that damage (B hit A where A was looking,
        /// see ArenaConfig.PlayerGuardArc). DamageToA is the amount after the cut. Always false for hammer hits.
        /// </summary>
        public bool GuardedA;
        /// <summary>The same for B: B took damage and its front guard cut it.</summary>
        public bool GuardedB;
    }

    /// <summary>An egg hit the rim hard enough to matter.</summary>
    public struct WallSlamEvent
    {
        public Egg Egg;
        public Vector2 Point;
        /// <summary>Unit normal pointing back into the arena.</summary>
        public Vector2 Normal;
        public float Speed;
        /// <summary>Shell lost. Zero for a bounce that only deserves an effect.</summary>
        public float Damage;
        public float Intensity01;
    }

    /// <summary>An egg's shell reached zero. Raised once per egg, after the step that crushed it.</summary>
    public struct CrushEvent
    {
        public Egg Victim;
        /// <summary>The egg that dealt the final blow. Null for a wall slam with no recent attacker.</summary>
        public Egg Killer;
        /// <summary>Who gets the score: the killer, or the egg that launched the killer. May be null.</summary>
        public Egg Credit;
        public Vector2 Position;
        /// <summary>The victim's velocity at the moment of the crush (fragments inherit it).</summary>
        public Vector2 Velocity;
        public CrushCause Cause;
        /// <summary>0 for a direct crush, 1+ for crushes caused by a shockwave chain.</summary>
        public int ChainDepth;
    }

    /// <summary>An egg started a dash.</summary>
    public struct DashEvent
    {
        public Egg Egg;
        public Vector2 Position;
        /// <summary>Unit direction of the dash.</summary>
        public Vector2 Direction;
    }

    /// <summary>A crush shockwave went off.</summary>
    public struct ShockwaveEvent
    {
        /// <summary>The egg whose stats caused it.</summary>
        public Egg Source;
        public Vector2 Center;
        public float Radius;
    }

    /// <summary>An egg regained shell.</summary>
    public struct HealEvent
    {
        public Egg Egg;
        public float Amount;
    }

    /// <summary>
    /// An egg started its active ability, the Carrot Smash: a giant carrot hammer sweeps around the egg.
    ///
    /// Rules the sim follows (ArenaConfig holds the numbers):
    /// - It starts when the egg's control asks for it (EggControl.Ability), the egg has the ability
    ///   (Stats.AbilityCooldown above zero), the cooldown is over and no swing is running.
    /// - The swing lasts ArenaConfig.AbilityDuration seconds and sweeps ArenaConfig.AbilityTurns full circles,
    ///   starting at the egg's Facing. Egg.AbilityAngle is the hammer's current direction in every step.
    /// - Every alive egg of the other team within Stats.AbilityRadius plus its own radius is hit once per swing,
    ///   at the moment the hammer's direction passes over it: it loses Stats.AbilityDamage times the user's
    ///   ImpactDamage (CrushCause.Ability), is thrown straight away from the user (ArenaConfig.AbilityKnockback),
    ///   is stunned (ArenaConfig.AbilityStun) and becomes launched with the user as its launcher.
    ///   Each such hit raises Hit with ByAbility set.
    /// - While swinging, the user takes no damage, no knockback and no stun from anything. It still collides.
    /// - The cooldown (Stats.AbilityCooldown) starts when the swing starts.
    /// </summary>
    public struct AbilityEvent
    {
        public Egg Egg;
        public Vector2 Position;
        /// <summary>Reach of this swing (Stats.AbilityRadius at the start).</summary>
        public float Radius;
        /// <summary>How long the swing will last.</summary>
        public float Duration;
        /// <summary>Hammer direction at the start, in radians on the arena plane (see Egg.AbilityAngle).</summary>
        public float StartAngle;
        /// <summary>+1 if AbilityAngle increases during the swing, -1 if it decreases.</summary>
        public int Direction;
    }

    /// <summary>
    /// On-screen controls for touch screens. The HUD writes the button presses here and the player brain
    /// reads them. The stick fields go the other way.
    /// </summary>
    public static class HudInput
    {
        /// <summary>Set true by the HUD's dash button. The player brain sets it back to false when it takes the dash.</summary>
        public static bool DashRequested;

        /// <summary>Set true by the HUD's ability button. The player brain sets it back to false when it takes the request.</summary>
        public static bool AbilityRequested;

        /// <summary>
        /// Set by the HUD. Returns true if a screen position (pixels, origin at the bottom left, as the
        /// Input System reports pointer positions) lies on an interactive HUD control. May be null.
        /// </summary>
        public static Func<Vector2, bool> IsOverControl;

        // The floating stick of touch screens runs the other way: the player brain writes it every frame
        // and the HUD only draws it.

        /// <summary>True while a finger is steering.</summary>
        public static bool StickActive;

        /// <summary>Where the stick is anchored on screen (pixels, origin at the bottom left).</summary>
        public static Vector2 StickOrigin;

        /// <summary>The finger's offset from the anchor in pixels, never longer than StickRadius.</summary>
        public static Vector2 StickOffset;

        /// <summary>The stick's reach in pixels: full throttle at this distance from the anchor.</summary>
        public static float StickRadius;

        /// <summary>
        /// True if the position is on an interactive HUD control. The player brain must ignore any touch
        /// or click that starts on one, so pressing a button never steers or dashes the egg.
        /// </summary>
        public static bool Over(Vector2 screenPosition)
        {
            return IsOverControl != null && IsOverControl(screenPosition);
        }

        /// <summary>Forget everything. Called by the GameRunner when the game starts.</summary>
        public static void Reset()
        {
            DashRequested = false;
            AbilityRequested = false;
            IsOverControl = null;
            StickActive = false;
            StickOrigin = Vector2.zero;
            StickOffset = Vector2.zero;
            StickRadius = 0f;
        }
    }

    /// <summary>
    /// The arena simulation as the rest of the game sees it. Pure C#, deterministic, fixed step.
    /// Implemented by ArenaSim, constructed as: new ArenaSim(ArenaConfig config).
    ///
    /// Events are queued during a step and raised in order right after it, on the main thread,
    /// so handlers may call Spawn, Heal, Damage, Despawn and FreezeFor safely.
    /// </summary>
    public interface IArenaSim
    {
        /// <summary>Tuning. Fields may be changed at runtime and take effect on the next step.</summary>
        ArenaConfig Config { get; }

        /// <summary>Number of fixed steps simulated so far.</summary>
        int Tick { get; }

        /// <summary>0..1 blend between the last two fixed steps, for smooth rendering. See Egg.RenderPosition.</summary>
        float Alpha { get; }

        /// <summary>All alive eggs in spawn order. Iterate with a for loop (foreach allocates).</summary>
        IReadOnlyList<Egg> Eggs { get; }

        /// <summary>The first alive egg of Team.Player, or null.</summary>
        Egg Player { get; }

        int AliveCount(Team team);

        /// <summary>
        /// Advance by a rendered frame's delta time. Runs zero or more fixed steps of ArenaConfig.FixedDt
        /// (at most Config.MaxStepsPerAdvance, the rest is dropped) and returns how many ran.
        /// While frozen (see FreezeFor) it runs none. Called once per Update by the GameRunner.
        /// </summary>
        int Advance(float deltaTime);

        /// <summary>Run exactly one fixed step, ignoring any freeze. For tests.</summary>
        void Step();

        /// <summary>
        /// Hit-stop: run no fixed steps until this many seconds of Advance time have passed
        /// (the freeze counts down with the deltaTime given to Advance). Longer requests win, they do not add up.
        /// </summary>
        void FreezeFor(float seconds);

        /// <summary>True while a FreezeFor is in effect.</summary>
        bool IsFrozen { get; }

        /// <summary>
        /// False once the sim has noticed that state it owns (an egg's shell or one of its timers) was changed
        /// from outside between two of its own steps, for example by a memory editor. It stays false until Clear.
        /// The game loop treats false as tampering. Changes made through this interface (Heal, Damage, Spawn,
        /// Despawn, Clear) and changes to Egg.Stats, Egg.Brain, Egg.Control and Egg.Tint never count.
        /// </summary>
        bool StateIntact { get; }

        /// <summary>
        /// Add an egg. Shell starts at stats.MaxShell. Each spawn creates a new Egg object that is never
        /// reused, so references held in events stay valid. spinDir is +1 or -1.
        /// </summary>
        Egg Spawn(EggKind kind, Team team, EggStats stats, Vector2 position, Vector2 velocity, IEggBrain brain, int spinDir = 1);

        /// <summary>True if a circle of this radius at this position overlaps no alive egg and lies inside the rim.</summary>
        bool IsClear(Vector2 position, float radius);

        /// <summary>Nearest alive egg of a team to a point, optionally skipping one egg. Null if none.</summary>
        Egg Nearest(Vector2 position, Team team, Egg exclude = null);

        /// <summary>Restore shell, capped at MaxShell. Raises Healed.</summary>
        void Heal(Egg egg, float amount);

        /// <summary>Remove shell from outside a collision. Crushes the egg at zero. source may be null.</summary>
        void Damage(Egg egg, float amount, Egg source, CrushCause cause);

        /// <summary>Remove an egg without crushing it (no Crushed event). Raises Removed.</summary>
        void Despawn(Egg egg);

        /// <summary>Remove every egg and reset Tick, freeze and timers. Raises Removed for each egg.</summary>
        void Clear();

        /// <summary>An egg entered the arena.</summary>
        event Action<Egg> Spawned;
        /// <summary>An egg left the arena for any reason (crushed, despawned, cleared). Raised after Crushed.</summary>
        event Action<Egg> Removed;
        /// <summary>An egg was knocked fast enough to become a projectile (Egg.IsLaunched).</summary>
        event Action<Egg> Launched;
        event Action<HitEvent> Hit;
        event Action<WallSlamEvent> WallSlam;
        event Action<CrushEvent> Crushed;
        event Action<DashEvent> Dashed;
        event Action<ShockwaveEvent> Shockwave;
        event Action<HealEvent> Healed;
        /// <summary>An egg started its Carrot Smash. See AbilityEvent for the rules.</summary>
        event Action<AbilityEvent> AbilityStarted;
        /// <summary>The swing of this egg ended (its time ran out, or the egg was crushed or removed).</summary>
        event Action<Egg> AbilityEnded;
    }

    /// <summary>
    /// Implemented by the game loop as the class GameFlow. The GameRunner is the
    /// only MonoBehaviour that drives time. Every Update, in this order, it:
    ///   1. calls Tick(unscaled frame time, clamped to 0.1),
    ///   2. if SimRunning, calls IArenaSim.Advance(frame time * SimTimeScale),
    ///   3. publishes the result in GameClock.
    /// Nobody writes UnityEngine.Time.timeScale. Slow motion is SimTimeScale, hit-stop is IArenaSim.FreezeFor.
    /// </summary>
    public interface IGameFlow
    {
        /// <summary>Run the state machine, waves, score and HUD for this frame.</summary>
        void Tick(float unscaledDeltaTime);

        /// <summary>False on the title screen, while paused, while the player picks an upgrade, and on game over.</summary>
        bool SimRunning { get; }

        /// <summary>1 normally. Below 1 for slow motion (for example the beat after the player is crushed).</summary>
        float SimTimeScale { get; }

        /// <summary>Pause or resume. The runner calls SetPaused(true) when the app loses focus.</summary>
        void SetPaused(bool paused);
    }

    /// <summary>
    /// Frame timing published by the GameRunner after it has advanced the simulation.
    /// Read-only for everyone else. Views use Dt for anything that should stop with the game
    /// (spin, wobble, fragments) and UnscaledDt for feedback that must keep moving (camera shake, UI).
    /// </summary>
    public static class GameClock
    {
        /// <summary>Game time that passed this frame. Zero while paused, picking an upgrade, or in hit-stop.</summary>
        public static float Dt;

        /// <summary>Real time that passed this frame, clamped to 0.1.</summary>
        public static float UnscaledDt;

        /// <summary>Mirror of IGameFlow.SimRunning for code that has no reference to the game loop.</summary>
        public static bool SimRunning;

        /// <summary>
        /// Real seconds since SimRunning last turned true. Player input ignores presses while SimRunning
        /// is false and for the first 0.2 seconds after it turns true, so the click that closed a menu
        /// or picked an upgrade is not also read as a dash.
        /// </summary>
        public static float RunningFor;
    }
}
