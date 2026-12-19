using System;
using System.Collections.Generic;
using System.Text;

namespace CamelRoots.Core.Text
{
    /// <summary>One piece of a name pattern: a {token} or literal text between tokens.</summary>
    public readonly struct PatternPart : IEquatable<PatternPart>
    {
        public PatternPart(bool isToken, string text) { IsToken = isToken; Text = text ?? ""; }
        public bool IsToken { get; }
        /// <summary>The token's name without braces, or the literal text.</summary>
        public string Text { get; }
        public static PatternPart Token(string name) => new PatternPart(true, name);
        public static PatternPart Literal(string text) => new PatternPart(false, text);
        public bool Equals(PatternPart o) => IsToken == o.IsToken && Text == o.Text;
        public override bool Equals(object? obj) => obj is PatternPart p && Equals(p);
        public override int GetHashCode() => (IsToken ? 1 : 0) ^ Text.GetHashCode();
        public override string ToString() => IsToken ? "{" + Text + "}" : Text;
    }

    /// <summary>
    /// Splits a pattern such as "{level} - {type}" into token and text parts for the token
    /// builder, and joins them back. Split then Join gives the same pattern back, so a pattern
    /// saved as text (in an export setup) loads into chips and saves unchanged.
    /// </summary>
    public static class PatternParts
    {
        public static List<PatternPart> Split(string pattern)
        {
            var parts = new List<PatternPart>();
            if (string.IsNullOrEmpty(pattern)) return parts;
            var text = new StringBuilder();
            for (int i = 0; i < pattern.Length; i++)
            {
                if (pattern[i] == '{')
                {
                    int end = pattern.IndexOf('}', i + 1);
                    int nextOpen = pattern.IndexOf('{', i + 1);
                    if (end > i + 1 && (nextOpen < 0 || nextOpen > end))
                    {
                        if (text.Length > 0) { parts.Add(PatternPart.Literal(text.ToString())); text.Clear(); }
                        parts.Add(PatternPart.Token(pattern.Substring(i + 1, end - i - 1)));
                        i = end;
                        continue;
                    }
                }
                text.Append(pattern[i]);
            }
            if (text.Length > 0) parts.Add(PatternPart.Literal(text.ToString()));
            return parts;
        }

        /// <summary>Joins parts back into a pattern. Empty literals are dropped.</summary>
        public static string Join(IEnumerable<PatternPart> parts)
        {
            var sb = new StringBuilder();
            foreach (var p in parts) if (p.IsToken || p.Text.Length > 0) sb.Append(p.ToString());
            return sb.ToString();
        }

        /// <summary>
        /// Moves the part at <paramref name="from"/> so it lands before the part that was at
        /// <paramref name="to"/> (to == Count puts it last). Indexes are clamped.
        /// </summary>
        public static void Move<T>(IList<T> list, int from, int to)
        {
            if (from < 0 || from >= list.Count) return;
            to = Math.Max(0, Math.Min(list.Count, to));
            if (to == from || to == from + 1) return;
            var item = list[from];
            list.RemoveAt(from);
            if (to > from) to--;
            list.Insert(to, item);
        }

        /// <summary>
        /// The separator to put before a newly added token: " - " when the pattern already ends
        /// in a token, nothing when it is empty or already ends in text.
        /// </summary>
        public static string SeparatorBefore(IReadOnlyList<PatternPart> parts, string separator = " - ") =>
            parts.Count > 0 && parts[parts.Count - 1].IsToken ? separator : "";
    }
}
