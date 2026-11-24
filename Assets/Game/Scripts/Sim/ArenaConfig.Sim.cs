// Extra tuning for the arena simulation. The shared fields live in Core/ArenaConfig.cs.

namespace EasterGame
{
    public sealed partial class ArenaConfig
    {
        // ---- Sim extras ----

        /// <summary>Drag per second while an egg winds up (EggControl.Windup above zero). This is the hard brake.</summary>
        public float WindupBrake = 10f;

        /// <summary>
        /// Speed in meters per second added to each egg's own speed into the hit before it is weighed by mass
        /// in the damage split, so a heavy egg standing still still counts for something.
        /// </summary>
        public float ImpactMassBias = 1f;

        /// <summary>Speed in meters per second at which Hit and WallSlam effects reach full intensity.</summary>
        public float HitIntensitySpeed = 17f;

        /// <summary>Closing speed below which egg contacts and rim touches give no spin kick (stops eggs grinding into a spin).</summary>
        public float SpinKickMinSpeed = 1.5f;

        /// <summary>Share of ShockwavePush still felt at the very edge of a shockwave (1 means no falloff).</summary>
        public float ShockwaveEdgePush = 0.5f;
    }
}
