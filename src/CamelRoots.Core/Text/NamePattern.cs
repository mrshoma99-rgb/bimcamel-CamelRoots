using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// Names from patterns with {tokens}: "{level} - {type}", "{number} - {name}". Unknown tokens
    /// are left as typed so a typo is visible in the preview instead of silently vanishing.
    /// {n}, {nn}, {nnn} are the 1-based position, padded.
    /// </summary>
    public static class NamePattern
    {
        public static string Format(string pattern, IReadOnlyDictionary<string, string> tokens, int position = 1)
        {
            var sb = new StringBuilder(pattern.Length + 16);
            for (int i = 0; i < pattern.Length; i++)
            {
                char c = pattern[i];
                if (c == '{')
                {
                    int end = pattern.IndexOf('}', i + 1);
                    if (end > i)
                    {
                        var key = pattern.Substring(i + 1, end - i - 1);
                        if (key.Length > 0 && key.Trim('n').Length == 0 && key.Length <= 4)
                        {
                            sb.Append(position.ToString(new string('0', key.Length), CultureInfo.InvariantCulture));
                            i = end;
                            continue;
                        }
                        foreach (var kv in tokens)
                            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                            {
                                sb.Append(kv.Value);
                                i = end;
                                goto next;
                            }
                    }
                }
                sb.Append(c);
            next:;
            }
            return sb.ToString();
        }

        /// <summary>A name not in <paramref name="taken"/>, adding " (2)", " (3)"… The result is added to taken.</summary>
        public static string Unique(string name, ISet<string> taken)
        {
            if (taken.Add(name)) return name;
            for (int i = 2; ; i++)
            {
                var candidate = name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                if (taken.Add(candidate)) return candidate;
            }
        }

        private static readonly char[] BadFileChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

        /// <summary>A Windows-safe file name: forbidden characters become '-', trailing dots and spaces go.</summary>
        public static string FileName(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (var c in name) sb.Append(c < 32 || Array.IndexOf(BadFileChars, c) >= 0 ? '-' : c);
            var s = sb.ToString().Trim().TrimEnd('.', ' ');
            if (s.Length == 0) s = "Untitled";
            var stem = s.ToUpperInvariant();
            int dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem.Substring(0, dot);
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3])))
                s = "_" + s;
            return s.Length > 180 ? s.Substring(0, 180) : s;
        }
    }
}
