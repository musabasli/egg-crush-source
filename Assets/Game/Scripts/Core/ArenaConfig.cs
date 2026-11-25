using System;

// Shared by the simulation, the view and the game loop.
// The simulation may add further tuning fields in another part of this partial class
// (Assets/Game/Scripts/Sim/ArenaConfig.Sim.cs).

namespace EasterGame
{
    /// <summary>
    /// Arena and combat tuning. All values are first guesses, meant to be changed while playing.
    /// Units: meters, seconds, meters per second.
    /// </summary>
    [Serializable]
    public sealed partial class ArenaConfig
    {
        /// <summary>Length of one fixed simulation step.</summary>
        public const float FixedDt = 1f / 60f;

        // ---- Arena ----

        /// <summary>Radius of the play area. Egg centers stay within ArenaRadius minus their own radius.</summary>
        public float ArenaRadius = 8f;
        /// <summary>The bowl: acceleration toward the center per meter of distance from it.</summary>
        public float BowlPull = 0.8f;
        /// <summary>Velocity lost per second at any speed.</summary>
        public float Drag = 0.6f;
        /// <summary>Extra drag per second on the part of the speed above Stats.MaxSpeed.</summary>
        public float OverspeedDrag = 3.5f;
        /// <summary>At most this many fixed steps per Advance call. Extra time is dropped.</summary>
        public int MaxStepsPerAdvance = 5;

        // ---- Bounces ----

        public float EggRestitution = 0.85f;
        public float RimRestitution = 0.8f;
        /// <summary>Sideways kick on egg contact, as a fraction of the normal impulse (the Beyblade feel).</summary>
        public float SpinKick = 0.3f;
        /// <summary>Upper limit of the spin kick in meters per second.</summary>
        public float SpinKickCap = 5f;
        public float RimSpinKick = 0.2f;

        // ---- Impact damage ----

        /// <summary>Closing speed below this deals no damage.</summary>
        public float MinImpact = 3f;
        /// <summary>Damage pool per meter per second of closing speed above MinImpact.</summary>
        public float DamagePerSpeed = 1.5f;
        /// <summary>The same two eggs cannot damage each other again within this time.</summary>
        public float PairHitCooldown = 0.3f;
        /// <summary>Hits slower than this raise no Hit event at all.</summary>
        public float BumpEventMinSpeed = 1.5f;
        /// <summary>Extra knockback speed per point of damage, divided by the victim's mass.</summary>
        public float KnockbackPerDamage = 0.12f;
        public float KnockbackCap = 8f;
        /// <summary>Stun seconds per point of damage.</summary>
        public float StunPerDamage = 0.02f;
        public float StunCap = 0.8f;
        /// <summary>Steering multiplier while stunned.</summary>
        public float StunSteerMult = 0.2f;
        /// <summary>The player cannot be damaged again for this long after losing shell.</summary>
        public float PlayerHurtGrace = 0.3f;
        /// <summary>A freshly spawned egg collides but neither deals nor takes damage for this long.</summary>
        public float SpawnGrace = 0.5f;

        // ---- Front guard: the player's egg takes less from an egg that hits it where it is looking ----
        //
        // Rules the sim follows:
        // - Only eggs of Team.Player guard, and only against impact damage from another egg (not wall slams,
        //   shockwaves, the hammer or IArenaSim.Damage).
        // - A hit is on the front when the other egg lies inside the arc: the angle between the victim's
        //   Egg.Look and the direction from the victim to the other egg is at most PlayerGuardArc / 2.
        // - The damage of a front hit is multiplied by PlayerGuardTaken before it is applied, so the knockback
        //   and the stun that follow from the damage shrink with it. HitEvent.GuardedA or GuardedB reports it.

        /// <summary>Full width of the guarded arc in degrees, centered on Egg.Look. Zero or less switches the guard off.</summary>
        public float PlayerGuardArc = 120f;
        /// <summary>Multiplier on the impact damage the player takes from a hit on the front (0.5 = half, 1 or more = no guard).</summary>
        public float PlayerGuardTaken = 0.5f;

        // ---- Wall slam ----

        /// <summary>Hitting the rim faster than this costs shell.</summary>
        public float WallSlamMinSpeed = 6f;
        /// <summary>Damage per meter per second above WallSlamMinSpeed (times Stats.WallSlamTaken).</summary>
        public float WallSlamDamagePerSpeed = 4f;
        public float WallSlamCooldown = 0.3f;

        // ---- Launch: a knocked egg becomes a projectile ----

        /// <summary>An egg knocked to at least this speed by a damaging hit becomes launched.</summary>
        public float LaunchSpeed = 8f;
        public float LaunchDuration = 0.7f;
        /// <summary>Damage multiplier for hits dealt by a launched egg.</summary>
        public float LaunchDamageMult = 1.25f;
        /// <summary>How long the last attacker keeps the credit for a crush.</summary>
        public float KillCreditWindow = 2f;

        // ---- Dash ----

        /// <summary>A dash request made during cooldown is remembered for this long.</summary>
        public float DashBuffer = 0.15f;

        // ---- Active ability: the Carrot Smash (only for eggs with Stats.AbilityCooldown above zero) ----

        /// <summary>How long one swing lasts.</summary>
        public float AbilityDuration = 0.5f;
        /// <summary>How many full circles the hammer sweeps during one swing.</summary>
        public float AbilityTurns = 1f;
        /// <summary>Speed given to an egg hit by the swing, straight away from the user, divided by the square root of its mass.</summary>
        public float AbilityKnockback = 13f;
        /// <summary>Stun given to an egg hit by the swing.</summary>
        public float AbilityStun = 0.6f;

        // ---- Crush shockwave (only for eggs with Stats.CrushShockwaveRadius above zero) ----

        public float ShockwavePush = 7f;
        public float ShockwaveDamage = 12f;
    }
}
