namespace EasterGame
{
    /// <summary>
    /// Small deterministic random number generator (xorshift32). It is a struct so that every brain and
    /// the wave director can carry its own copy without allocating. Keep it in a field and call its
    /// methods there. Do not copy one by value and keep using both copies, they would repeat each other.
    /// </summary>
    public struct GameRng
    {
        private const uint FallbackState = 0x9E3779B9u;

        private uint state;

        public GameRng(int seed)
        {
            unchecked
            {
                // Scramble the seed so that small seeds (1, 2, 3) do not start with similar numbers.
                uint s = (uint)seed * 747796405u + 2891336453u;
                s ^= s >> 15;
                s *= 2246822519u;
                s ^= s >> 13;
                s *= 3266489917u;
                s ^= s >> 16;
                state = s != 0u ? s : FallbackState;
            }
        }

        /// <summary>The next 32 random bits.</summary>
        public uint NextUInt()
        {
            // default(GameRng) has state zero, which xorshift cannot leave. Guard it.
            uint x = state != 0u ? state : FallbackState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x;
            return x;
        }

        /// <summary>A non-negative int, handy for seeding another generator.</summary>
        public int NextInt()
        {
            return (int)(NextUInt() >> 1);
        }

        /// <summary>A float in [0, 1).</summary>
        public float Value()
        {
            return (NextUInt() >> 8) * (1f / 16777216f);
        }

        /// <summary>A float in [min, max).</summary>
        public float Range(float min, float max)
        {
            return min + (max - min) * Value();
        }

        /// <summary>An int in [minInclusive, maxExclusive). Returns minInclusive for an empty range.</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            int span = maxExclusive - minInclusive;
            if (span <= 1)
            {
                return minInclusive;
            }

            return minInclusive + (int)(NextUInt() % (uint)span);
        }

        /// <summary>+1 or -1.</summary>
        public int Sign()
        {
            return ((NextUInt() >> 16) & 1u) == 0u ? 1 : -1;
        }

        /// <summary>True with the given probability (0..1).</summary>
        public bool Chance(float probability)
        {
            return Value() < probability;
        }
    }
}
