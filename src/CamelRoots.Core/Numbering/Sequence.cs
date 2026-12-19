using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Numbering
{
    /// <summary>Next-in-series for identifiers like sheet numbers: "A-101" → "A-102", "A-099" → "A-100", "B" → "C".</summary>
    public static class Sequence
    {
        /// <summary>
        /// Increments the last run of digits, keeping its zero padding (it grows when it has to).
        /// With no digits, increments a trailing run of one or two letters (Z → AA). Otherwise appends "1".
        /// </summary>
        public static string Next(string? value, int step = 1)
        {
            var s = value ?? string.Empty;
            if (step == 0) return s;

            int end = s.Length - 1;
            while (end >= 0 && !char.IsDigit(s[end])) end--;
            if (end >= 0)
            {
                int start = end;
                while (start > 0 && char.IsDigit(s[start - 1])) start--;
                var digits = s.Substring(start, end - start + 1);
                if (long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                {
                    long next = Math.Max(0, n + step);
                    var text = next.ToString(CultureInfo.InvariantCulture).PadLeft(digits.Length, '0');
                    return s.Substring(0, start) + text + s.Substring(end + 1);
                }
            }

            end = s.Length - 1;
            while (end >= 0 && !char.IsLetter(s[end])) end--;
            if (end >= 0 && step > 0)
            {
                int start = end;
                while (start > 0 && char.IsLetter(s[start - 1]) && s[start - 1] < 128) start--;
                var letters = s.Substring(start, end - start + 1);
                // Only a short, single-case run is a counter ("A", "AB"); "Plan" is a word.
                if (IsAsciiLetters(letters) && letters.Length <= 2 && (letters.ToUpperInvariant() == letters || letters.ToLowerInvariant() == letters))
                {
                    bool upper = char.IsUpper(letters[letters.Length - 1]);
                    long n = LettersToNumber(letters) + step;
                    return s.Substring(0, start) + NumberFormat.Letters(n, upper) + s.Substring(end + 1);
                }
            }

            return s + step.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>count values starting at first, each the Next of the one before, skipping any already taken.</summary>
        public static List<string> Series(string first, int count, ICollection<string>? taken = null, int step = 1)
        {
            var result = new List<string>(Math.Max(0, count));
            var used = new HashSet<string>(taken ?? new string[0], StringComparer.OrdinalIgnoreCase);
            var current = first;
            int guard = 0;
            while (result.Count < count && guard++ < count * 50 + 1000)
            {
                if (!used.Contains(current))
                {
                    result.Add(current);
                    used.Add(current);
                }
                current = Next(current, step);
            }
            return result;
        }

        private static bool IsAsciiLetters(string s)
        {
            foreach (var c in s) if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) return false;
            return s.Length > 0;
        }

        private static long LettersToNumber(string letters)
        {
            long n = 0;
            foreach (var c in letters) n = n * 26 + (char.ToUpperInvariant(c) - 'A' + 1);
            return n;
        }
    }
}
