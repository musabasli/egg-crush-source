namespace EasterGame
{
    /// <summary>
    /// Starting stats for each kind of egg. First guesses, meant to be tuned while playing.
    /// The game loop copies one of these, scales it for the wave, and passes it to IArenaSim.Spawn.
    /// </summary>
    public static class EggPresets
    {
        /// <summary>The player's egg: quick, sturdy against the rim, with a strong short dash.</summary>
        public static EggStats Player()
        {
            EggStats s = Baseline();
            s.MaxShell = 100f;
            s.Mass = 1f;
            s.Radius = 0.9f;
            s.MaxSpeed = 7.5f;
            s.Acceleration = 30f;
            s.ImpactDamage = 1f;
            s.DashSpeed = 17f;
            s.DashDuration = 0.2f;
            s.DashCooldown = 1f;
            s.DashDamageMult = 1.5f;
            s.WallSlamTaken = 0.35f;
            // The Carrot Smash: one full hammer circle every 8 seconds.
            s.AbilityCooldown = 8f;
            s.AbilityRadius = 3.2f;
            s.AbilityDamage = 45f;
            return s;
        }

        /// <summary>Small, light, steady pursuit. Cannot dash.</summary>
        public static EggStats Chaser()
        {
            EggStats s = Baseline();
            s.MaxShell = 30f;
            s.Mass = 0.8f;
            s.Radius = 0.78f;
            s.MaxSpeed = 5f;
            s.Acceleration = 14f;
            s.ImpactDamage = 0.8f;
            return s;
        }

        /// <summary>Lines up, telegraphs, then dashes at the player.</summary>
        public static EggStats Charger()
        {
            EggStats s = Baseline();
            s.MaxShell = 45f;
            s.Mass = 1f;
            s.Radius = 0.85f;
            s.MaxSpeed = 4f;
            s.Acceleration = 12f;
            // A full charger dash into a slow player should cost roughly a fifth of a fresh shell.
            // (At 15 speed, 1.4 dash multiplier and 1.0 impact it took 40 to 49 in one hit.)
            s.ImpactDamage = 0.8f;
            s.DashSpeed = 13f;
            s.DashDuration = 0.25f;
            s.DashCooldown = 2.5f;
            s.DashDamageMult = 1f;
            return s;
        }

        /// <summary>Big, heavy and slow. Hard to move, hurts when it connects.</summary>
        public static EggStats Tank()
        {
            EggStats s = Baseline();
            s.MaxShell = 110f;
            s.Mass = 2.5f;
            s.Radius = 1.2f;
            s.MaxSpeed = 3f;
            s.Acceleration = 8f;
            s.ImpactDamage = 1.2f;
            return s;
        }

        /// <summary>Preset for a kind.</summary>
        public static EggStats For(EggKind kind)
        {
            switch (kind)
            {
                case EggKind.Player: return Player();
                case EggKind.Chaser: return Chaser();
                case EggKind.Charger: return Charger();
                case EggKind.Tank: return Tank();
                default: return Chaser();
            }
        }

        /// <summary>Neutral values every preset starts from.</summary>
        public static EggStats Baseline()
        {
            EggStats s = new EggStats();
            s.MaxShell = 30f;
            s.Mass = 1f;
            s.Radius = 0.78f;
            s.MaxSpeed = 5f;
            s.Acceleration = 14f;
            s.ImpactDamage = 1f;
            s.DashSpeed = 0f;
            s.DashDuration = 0.2f;
            s.DashCooldown = 1f;
            s.DashDamageMult = 1f;
            s.WallSlamTaken = 1f;
            s.CrushShockwaveRadius = 0f;
            s.HealOnCrush = 0f;
            return s;
        }
    }
}
