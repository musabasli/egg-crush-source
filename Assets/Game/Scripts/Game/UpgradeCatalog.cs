using UnityEngine;

namespace EasterGame
{
    /// <summary>The upgrades the player can pick between waves. The values are indexes into UpgradeCatalog.All.</summary>
    public enum UpgradeId
    {
        ThickShell = 0,
        HeavyYolk = 1,
        SugarRush = 2,
        SpikySprinkles = 3,
        QuickRoll = 4,
        RocketRoll = 5,
        YolkBlast = 6,
        YolkSnack = 7,
        BigEgg = 8,

        /// <summary>The Carrot Smash recharges faster.</summary>
        QuickCarrot = 9,

        /// <summary>The Carrot Smash reaches further and hits harder.</summary>
        GiantCarrot = 10,

        /// <summary>The fallback: always available, repairs the shell.</summary>
        GluePatch = 11
    }

    /// <summary>Everything the pick screen needs to show one upgrade. The effect itself lives in UpgradeCatalog.Apply.</summary>
    public sealed class UpgradeDef
    {
        public readonly UpgradeId Id;
        public readonly string Title;
        public readonly string Description;

        /// <summary>Two to four capital letters shown as the icon of the card.</summary>
        public readonly string Tag;

        /// <summary>How many times it can be taken in one run.</summary>
        public readonly int MaxStacks;

        public UpgradeDef(UpgradeId id, string title, string description, string tag, int maxStacks)
        {
            Id = id;
            Title = title;
            Description = description;
            Tag = tag;
            MaxStacks = maxStacks;
        }

        /// <summary>Card accent color, from the palette.</summary>
        public Color Tint
        {
            get
            {
                switch (Id)
                {
                    case UpgradeId.ThickShell: return Palette.EnemyMint;
                    case UpgradeId.HeavyYolk: return Palette.EnemyPurple;
                    case UpgradeId.SugarRush: return Palette.HeroYellow;
                    case UpgradeId.SpikySprinkles: return Palette.RivalRed;
                    case UpgradeId.QuickRoll: return Palette.HeroBlue;
                    case UpgradeId.RocketRoll: return Palette.EnemyOrange;
                    case UpgradeId.YolkBlast: return Palette.Yolk;
                    case UpgradeId.YolkSnack: return Palette.EnemyPink;
                    case UpgradeId.BigEgg: return Palette.RimLavender;
                    case UpgradeId.QuickCarrot: return Palette.AbilityTrail;
                    case UpgradeId.GiantCarrot: return Palette.Carrot;
                    default: return Palette.Sky;
                }
            }
        }
    }

    /// <summary>
    /// The upgrade list, the random pick of three, and what each upgrade does to the player's stats.
    /// Apply works on an EggStats struct, so it is a pure function: easy to test and free of allocations.
    /// </summary>
    public static class UpgradeCatalog
    {
        public const int Count = 12;

        /// <summary>Dash cooldown never gets shorter than this.</summary>
        public const float DashCooldownFloor = 0.35f;

        /// <summary>The Big Egg upgrade stops growing the egg here.</summary>
        public const float RadiusCap = 1.2f;

        /// <summary>The Carrot Smash never recharges faster than this many seconds.</summary>
        public const float AbilityCooldownFloor = 3f;

        /// <summary>The Giant Carrot upgrade stops growing the swing here.</summary>
        public const float AbilityRadiusCap = 4.5f;

        public static readonly UpgradeDef[] All =
        {
            new UpgradeDef(UpgradeId.ThickShell, "Thick Shell", "+30 shell and heal 30", "HP", 8),
            new UpgradeDef(UpgradeId.HeavyYolk, "Heavy Yolk", "Mass x1.2: push harder, get pushed less", "MASS", 6),
            new UpgradeDef(UpgradeId.SugarRush, "Sugar Rush", "Speed and steering +12%", "SPD", 5),
            new UpgradeDef(UpgradeId.SpikySprinkles, "Spiky Sprinkles", "Impact damage +20%", "DMG", 6),
            new UpgradeDef(UpgradeId.QuickRoll, "Quick Roll", "Dash cooldown -20%", "CD", 6),
            new UpgradeDef(UpgradeId.RocketRoll, "Rocket Roll", "Dash is 15% faster and hits harder", "DASH", 5),
            new UpgradeDef(UpgradeId.YolkBlast, "Yolk Blast", "Crushing an egg sends out a shockwave", "BOOM", 3),
            new UpgradeDef(UpgradeId.YolkSnack, "Yolk Snack", "Heal 6 shell for every egg you crush", "YUM", 5),
            new UpgradeDef(UpgradeId.BigEgg, "Big Egg", "Bigger and heavier: size +12%", "BIG", 5),
            new UpgradeDef(UpgradeId.QuickCarrot, "Quick Carrot", "Carrot Smash recharges 20% faster", "FAST", 5),
            new UpgradeDef(UpgradeId.GiantCarrot, "Giant Carrot", "Carrot Smash reaches further and hits harder", "SMASH", 3),
            new UpgradeDef(UpgradeId.GluePatch, "Glue Patch", "Repair half of your shell now", "FIX", int.MaxValue)
        };

        // Scratch lists for Roll, so that rolling allocates nothing. Used from the main thread only.
        private static readonly UpgradeId[] Candidates = new UpgradeId[Count];
        private static readonly float[] Weights = new float[Count];

        public static UpgradeDef Get(UpgradeId id)
        {
            return All[(int)id];
        }

        /// <summary>True if the upgrade can still be offered, given how often it was taken and the current stats.</summary>
        public static bool IsAvailable(UpgradeId id, in EggStats stats, int stacks)
        {
            if (stacks >= All[(int)id].MaxStacks)
            {
                return false;
            }

            switch (id)
            {
                case UpgradeId.QuickRoll:
                    return stats.DashSpeed > 0f && stats.DashCooldown > DashCooldownFloor + 0.01f;
                case UpgradeId.RocketRoll:
                    return stats.DashSpeed > 0f;
                case UpgradeId.BigEgg:
                    return stats.Radius < RadiusCap - 0.005f;
                case UpgradeId.QuickCarrot:
                    return stats.AbilityCooldown > AbilityCooldownFloor + 0.01f;
                case UpgradeId.GiantCarrot:
                    return stats.AbilityCooldown > 0f && stats.AbilityRadius < AbilityRadiusCap - 0.01f;
                default:
                    return true;
            }
        }

        /// <summary>
        /// Change the stats the way the upgrade says. Returns how much shell the player should be healed
        /// right now (zero for most upgrades). The caller heals through IArenaSim.Heal.
        /// </summary>
        public static float Apply(UpgradeId id, ref EggStats stats)
        {
            switch (id)
            {
                case UpgradeId.ThickShell:
                    stats.MaxShell += 30f;
                    return 30f;
                case UpgradeId.HeavyYolk:
                    stats.Mass *= 1.2f;
                    return 0f;
                case UpgradeId.SugarRush:
                    stats.MaxSpeed *= 1.12f;
                    stats.Acceleration *= 1.12f;
                    return 0f;
                case UpgradeId.SpikySprinkles:
                    stats.ImpactDamage *= 1.2f;
                    return 0f;
                case UpgradeId.QuickRoll:
                    stats.DashCooldown = Mathf.Max(DashCooldownFloor, stats.DashCooldown * 0.8f);
                    return 0f;
                case UpgradeId.RocketRoll:
                    stats.DashSpeed *= 1.15f;
                    stats.DashDamageMult += 0.25f;
                    return 0f;
                case UpgradeId.YolkBlast:
                    stats.CrushShockwaveRadius += 2.5f;
                    return 0f;
                case UpgradeId.YolkSnack:
                    stats.HealOnCrush += 6f;
                    return 0f;
                case UpgradeId.BigEgg:
                    stats.Radius = Mathf.Min(RadiusCap, stats.Radius * 1.12f);
                    stats.Mass *= 1.1f;
                    return 0f;
                case UpgradeId.QuickCarrot:
                    if (stats.AbilityCooldown > 0f)
                    {
                        stats.AbilityCooldown = Mathf.Max(AbilityCooldownFloor, stats.AbilityCooldown * 0.8f);
                    }

                    return 0f;
                case UpgradeId.GiantCarrot:
                    if (stats.AbilityCooldown > 0f)
                    {
                        stats.AbilityRadius = Mathf.Min(AbilityRadiusCap, stats.AbilityRadius * 1.15f);
                        stats.AbilityDamage += 10f;
                    }

                    return 0f;
                case UpgradeId.GluePatch:
                    return stats.MaxShell * 0.5f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Pick up to offers.Length different upgrades at random and write them into offers.
        /// Upgrades that are used up are skipped, and Glue Patch is offered more often when the shell is low.
        /// Returns how many were written (3 whenever enough upgrades are available, and Glue Patch always is).
        /// </summary>
        public static int Roll(ref GameRng rng, in EggStats stats, float shellFraction, int[] stacks, UpgradeDef[] offers)
        {
            int available = 0;
            for (int i = 0; i < Count; i++)
            {
                UpgradeId id = (UpgradeId)i;
                if (!IsAvailable(id, stats, stacks[i]))
                {
                    continue;
                }

                Candidates[available] = id;
                Weights[available] = id == UpgradeId.GluePatch ? PatchWeight(shellFraction) : 1f;
                available++;
            }

            int wanted = Mathf.Min(offers.Length, available);
            for (int slot = 0; slot < wanted; slot++)
            {
                float total = 0f;
                for (int k = 0; k < available; k++)
                {
                    total += Weights[k];
                }

                float pick = rng.Value() * total;
                int chosen = available - 1;
                float running = 0f;
                for (int k = 0; k < available; k++)
                {
                    running += Weights[k];
                    if (pick < running)
                    {
                        chosen = k;
                        break;
                    }
                }

                offers[slot] = All[(int)Candidates[chosen]];

                // Remove the chosen entry by moving the last one into its place.
                available--;
                Candidates[chosen] = Candidates[available];
                Weights[chosen] = Weights[available];
            }

            return wanted;
        }

        private static float PatchWeight(float shellFraction)
        {
            if (shellFraction < 0.4f)
            {
                return 2.5f;
            }

            return shellFraction < 0.7f ? 1.2f : 0.5f;
        }
    }
}
