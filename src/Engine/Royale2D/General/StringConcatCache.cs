namespace Royale2D
{
    // This avoids allocations when concatenating well-defined pairs (i.e. sprite name conventions)
    // Only use this when the possible concatenation pairs are small and well-defined.
    // Unbounded or high-cardinality inputs can make this cache grow without limit.
    public static class StringConcatCache
    {
        static readonly Dictionary<string, Dictionary<string, string>> cache = [];
        static readonly Dictionary<string, Dictionary<int, string>> intCache = [];

        public static string Get(string leftString, string rightString)
        {
            if (!cache.TryGetValue(leftString, out Dictionary<string, string>? rightStringToConcat))
            {
                rightStringToConcat = [];
                cache[leftString] = rightStringToConcat;
            }

            if (!rightStringToConcat.TryGetValue(rightString, out string? concatString))
            {
                concatString = leftString + rightString;
                rightStringToConcat[rightString] = concatString;
            }

            return concatString;
        }

        public static string Get(string str, int number)
        {
            if (!intCache.TryGetValue(str, out Dictionary<int, string>? numberToConcat))
            {
                numberToConcat = [];
                intCache[str] = numberToConcat;
            }

            if (!numberToConcat.TryGetValue(number, out string? concatString))
            {
                concatString = CreateStringIntConcat(str, number);
                numberToConcat[number] = concatString;
            }

            return concatString;
        }

        private static string CreateStringIntConcat(string str, int number)
        {
            return string.Create(str.Length + GetIntCharCount(number), (str, number), static (chars, state) =>
            {
                state.str.AsSpan().CopyTo(chars);
                WriteInt(chars[state.str.Length..], state.number);
            });
        }

        private static int GetIntCharCount(int number)
        {
            if (number == 0) return 1;

            int count = number < 0 ? 1 : 0;
            uint value = GetAbsoluteValue(number);
            while (value > 0)
            {
                count++;
                value /= 10;
            }

            return count;
        }

        private static void WriteInt(Span<char> chars, int number)
        {
            if (number == 0)
            {
                chars[0] = '0';
                return;
            }

            uint value = GetAbsoluteValue(number);
            int index = chars.Length;
            while (value > 0)
            {
                uint digit = value % 10;
                chars[--index] = (char)('0' + digit);
                value /= 10;
            }

            if (number < 0)
            {
                chars[0] = '-';
            }
        }

        private static uint GetAbsoluteValue(int number)
        {
            return number < 0 ? (uint)(-(number + 1)) + 1 : (uint)number;
        }
    }
}
