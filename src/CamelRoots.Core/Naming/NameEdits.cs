using System;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Naming
{
    public enum NameCase { Upper, Lower, Proper }

    /// <summary>The small name edits of the family and standards tools: find, replace, prefix and suffix once, case.</summary>
    public static class NameEdits
    {
        public static bool Contains(string name, string find, bool matchCase) =>
            find.Length > 0 && (name ?? "").IndexOf(find, matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Every match of <paramref name="find"/> replaced, honouring the match-case switch.</summary>
        public static string Replace(string name, string find, string with, bool matchCase)
        {
            name ??= "";
            if (find.Length == 0) return name;
            var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var sb = new StringBuilder();
            int at = 0;
            while (true)
            {
                int i = name.IndexOf(find, at, cmp);
                if (i < 0) break;
                sb.Append(name, at, i - at).Append(with);
                at = i + find.Length;
            }
            sb.Append(name, at, name.Length - at);
            return sb.ToString();
        }

        /// <summary>The prefix, added once: a name that already starts with it is left alone.</summary>
        public static string PrefixOnce(string name, string prefix) =>
            prefix.Length == 0 || (name ?? "").StartsWith(prefix, StringComparison.Ordinal) ? name ?? "" : prefix + name;

        public static string SuffixOnce(string name, string suffix) =>
            suffix.Length == 0 || (name ?? "").EndsWith(suffix, StringComparison.Ordinal) ? name ?? "" : name + suffix;

        public static string ToCase(string name, NameCase c)
        {
            name ??= "";
            switch (c)
            {
                case NameCase.Upper: return name.ToUpperInvariant();
                case NameCase.Lower: return name.ToLowerInvariant();
                default:
                    var sb = new StringBuilder(name.Length);
                    bool start = true;
                    foreach (var ch in name)
                    {
                        sb.Append(start ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch));
                        start = !char.IsLetterOrDigit(ch) && ch != '\'';
                    }
                    return sb.ToString();
            }
        }
    }
}
