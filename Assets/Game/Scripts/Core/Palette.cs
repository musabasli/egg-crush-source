using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// The single source of color for the whole game (the art bible palette).
    /// Every material, light tint, particle and UI element reads from here.
    /// Do not write literal colors anywhere else.
    /// Style: glossy candy-toy cartoon, soft pastel arena, bright spring morning.
    /// </summary>
    public static class Palette
    {
        // Arena and surroundings
        public static readonly Color Floor = Hex(0xF3C6E5);
        public static readonly Color FloorSecond = Hex(0xCDB9F5);
        public static readonly Color FloorThird = Hex(0xFFE7B8);
        public static readonly Color FloorBlue = Hex(0xBFD9F7);
        public static readonly Color RimCream = Hex(0xFFF1DC);
        public static readonly Color RimPink = Hex(0xF28CC0);
        public static readonly Color RimLavender = Hex(0xB99AF0);
        public static readonly Color Meadow = Hex(0x7FCB4A);
        public static readonly Color MeadowDark = Hex(0x5FAE3C);
        public static readonly Color Wicker = Hex(0xD9903D);
        public static readonly Color Sky = Hex(0xBFE8FF);

        // Eggs
        public static readonly Color HeroBlue = Hex(0x3FA7F0);
        public static readonly Color HeroYellow = Hex(0xFFD23C);
        public static readonly Color EnemyPink = Hex(0xF45FA6);
        public static readonly Color EnemyMint = Hex(0x6FD9A8);
        public static readonly Color EnemyPurple = Hex(0xB690F2);
        public static readonly Color EnemyOrange = Hex(0xFF9930);
        public static readonly Color RivalRed = Hex(0xEE3A46);
        public static readonly Color ShellInside = Hex(0xFFF3E0);
        public static readonly Color Face = Hex(0x3B2A33);
        public static readonly Color EyeShine = Hex(0xFFFDF5);
        public static readonly Color Blush = Hex(0xFF8FB3);
        public static readonly Color Tongue = Hex(0xFF6F91);
        public static readonly Color Sweat = Hex(0x7FD4FF);
        public static readonly Color Crack = Hex(0x5A3A52);

        /// <summary>Pure white, for multiplying textures and vertex colors without changing them.</summary>
        public static readonly Color Neutral = Hex(0xFFFFFF);

        // Light and shadow
        public static readonly Color Sun = Hex(0xFFF4D6);
        public static readonly Color Ambient = Hex(0xD9C8F0);
        public static readonly Color ShadowPlum = Hex(0x7A5C9E);

        // Effects
        public static readonly Color Yolk = Hex(0xFFC21A);
        public static readonly Color YolkLight = Hex(0xFFE23A);
        public static readonly Color EggWhite = Hex(0xFFF9E8);
        public static readonly Color ImpactWhite = Hex(0xFFFDF5);
        public static readonly Color Spark = Hex(0xFFE23A);
        public static readonly Color Puff = Hex(0xFFF1DC);
        public static readonly Color Telegraph = Hex(0xEE3A46);
        /// <summary>The front guard arc of the player's egg.</summary>
        public static readonly Color Guard = Hex(0x2E8CFF);

        // Ability (the carrot hammer) and spin effects
        public static readonly Color Carrot = Hex(0xFF7A1A);
        public static readonly Color CarrotLeaf = Hex(0x6FD12A);
        public static readonly Color HammerWood = Hex(0xF2B56B);
        public static readonly Color AbilityTrail = Hex(0xFFB01F);
        public static readonly Color AbilityTrailHot = Hex(0xFFE96B);
        public static readonly Color RibbonWhite = Hex(0xFFFDF5);
        public static readonly Color RibbonPink = Hex(0xFF9AD5);
        public static readonly Color RibbonBlue = Hex(0x8FD8FF);
        public static readonly Color RibbonLilac = Hex(0xC9A7FF);
        public static readonly Color RibbonYellow = Hex(0xFFE96B);
        public static readonly Color RibbonMint = Hex(0x9FF0C8);

        /// <summary>The pastel rainbow used by the fast spin ribbons and the ground ring, in order.</summary>
        public static readonly Color[] RibbonColors =
        {
            RibbonPink, RibbonYellow, RibbonMint, RibbonBlue, RibbonLilac
        };

        // UI
        public static readonly Color UiAbility = Hex(0xFF7A1A);
        public static readonly Color UiPanel = Hex(0x4A2F63, 0.92f);
        public static readonly Color UiCard = Hex(0xFFF1DC);
        public static readonly Color UiCardHover = Hex(0xFFE23A);
        public static readonly Color UiText = Hex(0xFFFDF5);
        public static readonly Color UiTextDark = Hex(0x3B2A33);
        public static readonly Color UiShellBar = Hex(0x6FD9A8);
        public static readonly Color UiShellBarLow = Hex(0xEE3A46);
        public static readonly Color UiBarBack = Hex(0x3B2A33, 0.6f);
        public static readonly Color UiDash = Hex(0x3FA7F0);
        public static readonly Color UiAccent = Hex(0xFFC21A);

        /// <summary>Colors enemy kinds may pick from, in spawn order.</summary>
        public static readonly Color[] EnemyColors =
        {
            EnemyPink, EnemyMint, EnemyPurple, EnemyOrange, RivalRed
        };

        /// <summary>Default body color for a kind of egg.</summary>
        public static Color ForKind(EggKind kind)
        {
            switch (kind)
            {
                case EggKind.Player: return HeroBlue;
                case EggKind.Chaser: return EnemyPink;
                case EggKind.Charger: return EnemyOrange;
                case EggKind.Tank: return EnemyPurple;
                default: return EnemyMint;
            }
        }

        /// <summary>Blend from a to b by t (0..1).</summary>
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.LerpUnclamped(a, b, Mathf.Clamp01(t));
        }

        /// <summary>Build a color from 0xRRGGBB and an alpha.</summary>
        public static Color Hex(uint rgb, float alpha = 1f)
        {
            float r = ((rgb >> 16) & 0xFF) / 255f;
            float g = ((rgb >> 8) & 0xFF) / 255f;
            float b = (rgb & 0xFF) / 255f;
            return new Color(r, g, b, alpha);
        }

        /// <summary>Same color with a different alpha.</summary>
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
