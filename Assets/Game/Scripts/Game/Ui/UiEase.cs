using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// A few easing curves for the HUD. Pure functions, no coroutines, no allocations. The HUD feeds them
    /// real (unscaled) time, so menus keep moving while the game is paused or in slow motion.
    /// </summary>
    public static class UiEase
    {
        /// <summary>Fast start, soft landing. 0 at t = 0, 1 at t = 1.</summary>
        public static float OutCubic(float t)
        {
            float u = 1f - Mathf.Clamp01(t);
            return 1f - u * u * u;
        }

        /// <summary>Overshoots to about 1.1 and settles at 1. The "pop" of banners and cards.</summary>
        public static float OutBack(float t)
        {
            const float Overshoot = 1.70158f;
            float u = Mathf.Clamp01(t) - 1f;
            return 1f + (Overshoot + 1f) * u * u * u + Overshoot * u * u;
        }

        /// <summary>A smooth wave between min and max that repeats every period seconds.</summary>
        public static float Pulse(float time, float period, float min, float max)
        {
            float wave = 0.5f + 0.5f * Mathf.Sin(time * (6.2831855f / Mathf.Max(0.01f, period)));
            return Mathf.Lerp(min, max, wave);
        }
    }
}
