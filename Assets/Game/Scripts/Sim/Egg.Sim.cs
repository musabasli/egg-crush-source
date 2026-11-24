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
    }
}
