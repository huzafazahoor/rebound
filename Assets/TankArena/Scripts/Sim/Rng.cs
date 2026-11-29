namespace TankArena.Sim
{
    /// <summary>
    /// Seeded random numbers (xorshift128+). Same seed, same sequence, on every platform, so a
    /// map and an AI-only match can be replayed from a single number. Kept as a class so separate
    /// systems (map, AI noise per tank) each own an independent stream.
    /// </summary>
    public sealed class Rng
    {
        private ulong _s0;
        private ulong _s1;

        public Rng(ulong seed)
        {
            // SplitMix64 to spread a small seed over the whole state.
            _s0 = SplitMix(ref seed);
            _s1 = SplitMix(ref seed);
            if (_s0 == 0 && _s1 == 0) _s1 = 1;
        }

        /// <summary>Derives an independent child seed, e.g. per round or per tank.</summary>
        public static ulong Derive(ulong seed, ulong salt)
        {
            ulong s = seed ^ (salt * 0x9E3779B97F4A7C15UL);
            return SplitMix(ref s);
        }

        private static ulong SplitMix(ref ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            ulong z = x;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public ulong NextULong()
        {
            ulong s1 = _s0;
            ulong s0 = _s1;
            _s0 = s0;
            s1 ^= s1 << 23;
            _s1 = s1 ^ s0 ^ (s1 >> 17) ^ (s0 >> 26);
            return _s1 + s0;
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextULong() >> 40) * (1f / (1UL << 24));

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max) => min + (max - min) * NextFloat();

        /// <summary>Uniform int in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextULong() % (ulong)(maxExclusive - min));
        }

        public bool Chance(float probability) => NextFloat() < probability;

        /// <summary>Roughly normal (sum of three uniforms), mean 0, about unit spread.</summary>
        public float Gaussianish() => (NextFloat() + NextFloat() + NextFloat() - 1.5f) * 2f;
    }
}
