using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// Orders strings the way people read them: "A-2" before "A-10", "Level 9" before "Level 10".
    ///
    /// Runs of digits compare by value; everything else compares ordinal-ignore-case. Leading
    /// zeros break ties only, so "A-02" and "A-2" are adjacent and stable. No allocation per call.
    /// </summary>
    public sealed class NaturalComparer : IComparer<string?>
    {
        public static readonly NaturalComparer Instance = new NaturalComparer();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            int i = 0, j = 0;
            int tieBreak = 0;

            while (i < x.Length && j < y.Length)
            {
                char a = x[i], b = y[j];

                if (IsDigit(a) && IsDigit(b))
                {
                    int si = i, sj = j;
                    while (si < x.Length && x[si] == '0') si++;
                    while (sj < y.Length && y[sj] == '0') sj++;

                    int ei = si, ej = sj;
                    while (ei < x.Length && IsDigit(x[ei])) ei++;
                    while (ej < y.Length && IsDigit(y[ej])) ej++;

                    int lenA = ei - si, lenB = ej - sj;
                    if (lenA != lenB) return lenA < lenB ? -1 : 1;

                    for (int k = 0; k < lenA; k++)
                    {
                        char da = x[si + k], db = y[sj + k];
                        if (da != db) return da < db ? -1 : 1;
                    }

                    // Same value: fewer leading zeros first, but only if nothing else differs.
                    if (tieBreak == 0)
                    {
                        int zerosA = si - i, zerosB = sj - j;
                        if (zerosA != zerosB) tieBreak = zerosA < zerosB ? -1 : 1;
                    }

                    i = ei;
                    j = ej;
                    continue;
                }

                if (a != b)
                {
                    char ua = char.ToUpperInvariant(a), ub = char.ToUpperInvariant(b);
                    if (ua != ub) return ua < ub ? -1 : 1;
                    if (tieBreak == 0) tieBreak = a < b ? -1 : 1;
                }

                i++;
                j++;
            }

            int restA = x.Length - i, restB = y.Length - j;
            if (restA != restB) return restA < restB ? -1 : 1;
            return tieBreak;
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';
    }
}
