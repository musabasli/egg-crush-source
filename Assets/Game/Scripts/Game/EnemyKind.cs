using UnityEngine;

namespace EasterGame
{
    /// <summary>Which brain an enemy kind uses.</summary>
    public enum BrainType
    {
        Chaser = 0,
        Charger = 1,
        Tank = 2
    }

    /// <summary>
    /// One kind of enemy as data: its stats come from EggPresets.For(Kind), scaled per wave, and it carries
    /// its brain, score, wave budget cost, first wave and body colors.
    /// </summary>
    public sealed class EnemyKind
    {
        public readonly EggKind Kind;
        public readonly string Name;
        public readonly BrainType Brain;

        /// <summary>
        /// Points for crushing one, for showing and for tests. The game awards EnemyKinds.ScoreFor, which gives the same
        /// number from a constant, so editing this field in memory changes nothing.
        /// </summary>
        public readonly int Score;

        /// <summary>How much of a wave's budget one egg of this kind uses.</summary>
        public readonly int Cost;

        /// <summary>The first wave in which this kind appears. That wave is guaranteed to contain one.</summary>
        public readonly int MinWave;

        /// <summary>Relative chance of being picked while filling a wave.</summary>
        public readonly float Weight;

        /// <summary>How many of this kind one wave may hold in its first wave (MinWave).</summary>
        public readonly int CapBase;

        /// <summary>The cap grows by one every this many waves after MinWave.</summary>
        public readonly int CapEveryWaves;

        /// <summary>Two body colors to pick from, so a wave is not all the same shade.</summary>
        public readonly Color ColorA;
        public readonly Color ColorB;

        public EnemyKind(EggKind kind, string name, BrainType brain, int score, int cost, int minWave, float weight,
            int capBase, int capEveryWaves, Color colorA, Color colorB)
        {
            Kind = kind;
            Name = name;
            Brain = brain;
            Score = score;
            Cost = cost;
            MinWave = minWave;
            Weight = weight;
            CapBase = capBase;
            CapEveryWaves = capEveryWaves;
            ColorA = colorA;
            ColorB = colorB;
        }

        /// <summary>The most eggs of this kind that one wave may hold. New kinds start with a few and grow slowly.</summary>
        public int CapAt(int wave)
        {
            return CapBase + Mathf.Max(0, wave - MinWave) / Mathf.Max(1, CapEveryWaves);
        }

        /// <summary>The preset for this kind, made stronger the later the wave is (wave 1 is the preset itself).</summary>
        public EggStats BuildStats(int wave)
        {
            EggStats stats = EggPresets.For(Kind);
            int steps = Mathf.Max(0, wave - 1);
            float shell = 1f + GameTuning.ShellPerWave * steps;
            float speed = Mathf.Min(GameTuning.SpeedScaleCap, 1f + GameTuning.SpeedPerWave * steps);
            float damage = Mathf.Min(GameTuning.DamageScaleCap, 1f + GameTuning.DamagePerWave * steps);

            stats.MaxShell *= shell;
            stats.MaxSpeed *= speed;
            stats.Acceleration *= speed;
            stats.ImpactDamage *= damage;
            if (stats.DashSpeed > 0f)
            {
                // Dashing enemies recover a little faster in later waves, never below 60% of the preset.
                stats.DashCooldown = Mathf.Max(stats.DashCooldown * 0.6f, stats.DashCooldown * (1f - 0.04f * steps));
            }

            return stats;
        }

        public Color PickColor(ref GameRng rng)
        {
            return rng.Chance(0.5f) ? ColorA : ColorB;
        }

        /// <summary>A fresh brain for one egg. Each egg needs its own, because brains keep timers.</summary>
        public IEggBrain CreateBrain(int wave, int seed)
        {
            switch (Brain)
            {
                case BrainType.Charger: return new ChargerBrain(seed, wave);
                case BrainType.Tank: return new TankBrain(seed);
                default: return new ChaserBrain(seed);
            }
        }
    }

    /// <summary>The table of enemy kinds.</summary>
    public static class EnemyKinds
    {
        // Points per crush. Compile-time constants (anti-cheat): the points awarded and the score check in
        // Plausibility both come from here, from the compiled code, not from memory a cheat engine can edit.
        public const int ChaserScore = 10;
        public const int ChargerScore = 25;
        public const int TankScore = 60;

        // Chasers fill whatever budget is left, so they have no practical cap. Chargers start with one per wave
        // and gain one every two waves. Tanks start with one and gain one every three waves.
        public static readonly EnemyKind Chaser = new EnemyKind(
            EggKind.Chaser, "Chaser", BrainType.Chaser, ChaserScore, 1, 1, 5f, 99, 1, Palette.EnemyPink, Palette.EnemyMint);

        public static readonly EnemyKind Charger = new EnemyKind(
            EggKind.Charger, "Charger", BrainType.Charger, ChargerScore, 2, 3, 3f, 1, 2, Palette.EnemyOrange, Palette.HeroYellow);

        public static readonly EnemyKind Tank = new EnemyKind(
            EggKind.Tank, "Tank", BrainType.Tank, TankScore, 4, 5, 1.5f, 1, 3, Palette.EnemyPurple, Palette.EnemyPurple);

        /// <summary>All enemy kinds, cheapest first.</summary>
        public static readonly EnemyKind[] All = { Chaser, Charger, Tank };

        public static EnemyKind For(EggKind kind)
        {
            switch (kind)
            {
                case EggKind.Charger: return Charger;
                case EggKind.Tank: return Tank;
                default: return Chaser;
            }
        }

        /// <summary>Points for crushing an egg of this kind, from the constants above (the same kinds as For).</summary>
        public static int ScoreFor(EggKind kind)
        {
            switch (kind)
            {
                case EggKind.Charger: return ChargerScore;
                case EggKind.Tank: return TankScore;
                default: return ChaserScore;
            }
        }
    }
}
