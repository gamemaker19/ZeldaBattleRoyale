namespace Royale2D
{
    public class NetcodeSafeRng
    {
        long seed;
        const long a = 48271;  // Multiplier
        const long c = 0;      // Increment
        const long m = 2147483647; // Modulus (2^31 - 1, a prime number)

        public NetcodeSafeRng(int seed)
        {
            if (seed == 0) seed = 1;
            this.seed = seed;
        }

        int Next()
        {
            seed = (a * seed + c) % m;
            return (int)seed;
        }

        // Inclusive
        public int RandomRange(int min, int max)
        {
            // Ensure range is positive
            int range = max - min + 1;
            return (int)(Next() % range) + min;
        }
    }
}
