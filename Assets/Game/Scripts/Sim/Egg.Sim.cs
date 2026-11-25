using UnityEngine;

// Private bookkeeping for Egg. The public surface lives in Core/Egg.cs.
// Only ArenaSim reads and writes these members.

namespace EasterGame
{
    public sealed partial class Egg
    {
        /// <summary>Number of recent opponents remembered for the pair hit cooldown.</summary>
        internal const int PairSlots = 4;

        /// <summary>Seconds a dash request made during cooldown stays valid (ArenaConfig.DashBuffer).</summary>
        internal float DashBufferLeft;

        /// <summary>Unit direction of the remembered dash request.</summary>
        internal Vector2 BufferedDashDir;

        /// <summary>Seconds the player cannot lose shell again (ArenaConfig.PlayerHurtGrace).</summary>
        internal float HurtGraceLeft;

        /// <summary>Seconds of spawn protection left (ArenaConfig.SpawnGrace).</summary>
        internal float SpawnGraceLeft;

        /// <summary>Seconds until a wall slam can cost shell again (ArenaConfig.WallSlamCooldown).</summary>
        internal float WallSlamCooldownLeft;

        /// <summary>Seconds until a harmless rim bounce may raise another WallSlam event.</summary>
        internal float WallEventCooldownLeft;

        /// <summary>Seconds left of the kill credit window that keeps LastAttacker set.</summary>
        internal float AttackerTimeLeft;

        /// <summary>Who scores if this egg is crushed while LastAttacker is still set.</summary>
        internal Egg AttackerCredit;

        /// <summary>The egg that launched this one (it gets the credit), while IsLaunched.</summary>
        internal Egg Launcher;

        /// <summary>Pair hit cooldown: ids of recent opponents this egg traded damage with.</summary>
        internal readonly int[] PairIds = new int[PairSlots];

        /// <summary>Pair hit cooldown: the tick until which each of those opponents cannot trade damage again.</summary>
        internal readonly int[] PairUntilTick = new int[PairSlots];

        // ---- The Carrot Smash swing (see ArenaSim.Ability.cs) ----

        /// <summary>Seconds an ability request made during cooldown stays valid (ArenaConfig.DashBuffer).</summary>
        internal float AbilityBufferLeft;

        /// <summary>Hammer direction when the swing started, in radians (not wrapped).</summary>
        internal float SwingStartAngle;

        /// <summary>+1 if the hammer angle grows during the swing, -1 if it shrinks.</summary>
        internal int SwingDirection;

        /// <summary>Length of this swing in seconds, at least one step.</summary>
        internal float SwingDuration;

        /// <summary>Total angle this swing sweeps, in radians (2 pi times ArenaConfig.AbilityTurns at the start).</summary>
        internal float SwingSweep;

        /// <summary>Reach of this swing from the egg's center (Stats.AbilityRadius at the start).</summary>
        internal float SwingReach;

        /// <summary>Share of the sweep already done, 0..1.</summary>
        internal float SwingProgress;

        /// <summary>Steps of this swing already simulated.</summary>
        internal int SwingStep;

        /// <summary>Ids of the eggs this swing has already hit; each egg is hit once per swing.</summary>
        internal int[] SwingHitIds = new int[16];

        /// <summary>How many entries of SwingHitIds belong to the current swing.</summary>
        internal int SwingHitCount;
    }
}
