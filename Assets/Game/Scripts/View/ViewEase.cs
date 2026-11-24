using UnityEngine;

namespace EasterGame
{
    /// <summary>Easing curves for the view. All take and return 0..1.</summary>
    public static class ViewEase
    {
        public static float OutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>Overshoots past 1 and settles back (classic 1.70158 back ease).</summary>
        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float s = 1.70158f;
            float u = t - 1f;
            return 1f + (s + 1f) * u * u * u + s * u * u;
        }

        public static float OutElastic(float t)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f || t >= 1f)
            {
                return t;
            }

            const float c4 = 2f * Mathf.PI / 3f;
            return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * c4) + 1f;
        }

        /// <summary>Smooth ramp between two edges (like the shader smoothstep).</summary>
        public static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Frame-rate independent approach of current toward target.</summary>
        public static float Damp(float current, float target, float rate, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * dt));
        }
    }

    /// <summary>
    /// A damped spring on one number. Set Value for an instant jump, add to Velocity for a kick.
    /// Steps in small slices, so it stays stable at any frame time.
    /// </summary>
    public struct Spring
    {
        public float Value;
        public float Velocity;

        public Spring(float value)
        {
            Value = value;
            Velocity = 0f;
        }

        public void Step(float target, float stiffness, float damping, float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.008f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float accel = (target - Value) * stiffness - Velocity * damping;
                Velocity += accel * h;
                Value += Velocity * h;
            }
        }
    }

    /// <summary>
    /// A tiny deterministic random number generator for building meshes, textures and effects.
    /// Does not touch UnityEngine.Random, so it cannot disturb the game's own random numbers.
    /// </summary>
    public struct ViewRng
    {
        private uint state;

        public ViewRng(uint seed)
        {
            state = seed * 747796405u + 2891336453u;
            if (state == 0u)
            {
                state = 1u;
            }
        }

        /// <summary>0 (inclusive) to 1 (exclusive).</summary>
        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFFu) / 16777216f;
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * Next();
        }

        /// <summary>-1 or +1.</summary>
        public float Sign()
        {
            return Next() < 0.5f ? -1f : 1f;
        }
    }
}
