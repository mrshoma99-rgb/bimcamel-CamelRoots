using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// The query behind every search box: whitespace-separated terms, all of which must appear
    /// (case-insensitive) somewhere in the candidate text. A term prefixed with '-' must not appear.
    /// A quoted phrase is one term.
    ///
    /// Parsed once per keystroke and then matched against thousands of rows, so matching does no
    /// allocation.
    /// </summary>
    public sealed class SearchQuery
    {
        private readonly string[] _include;
        private readonly string[] _exclude;

        public static readonly SearchQuery Empty = new SearchQuery(new string[0], new string[0]);

        private SearchQuery(string[] include, string[] exclude)
        {
            _include = include;
            _exclude = exclude;
        }

        public bool IsEmpty => _include.Length == 0 && _exclude.Length == 0;

        public static SearchQuery Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Empty;

            var include = new List<string>();
            var exclude = new List<string>();
            var s = text!;
            int i = 0;

            while (i < s.Length)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i >= s.Length) break;

                bool negate = false;
                if (s[i] == '-' && i + 1 < s.Length && !char.IsWhiteSpace(s[i + 1]))
                {
                    negate = true;
                    i++;
                }

                string term;
                if (s[i] == '"')
                {
                    int close = s.IndexOf('"', i + 1);
                    if (close < 0) close = s.Length;
                    term = s.Substring(i + 1, close - i - 1);
                    i = Math.Min(s.Length, close + 1);
                }
                else
                {
                    int start = i;
                    while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
                    term = s.Substring(start, i - start);
                }

                if (term.Length == 0) continue;
                (negate ? exclude : include).Add(term);
            }

            return new SearchQuery(include.ToArray(), exclude.ToArray());
        }

        /// <summary>True when every included term is found and no excluded term is.</summary>
        public bool Matches(string? text)
        {
            if (IsEmpty) return true;
            var t = text ?? string.Empty;

            for (int k = 0; k < _include.Length; k++)
                if (t.IndexOf(_include[k], StringComparison.OrdinalIgnoreCase) < 0) return false;

            for (int k = 0; k < _exclude.Length; k++)
                if (t.IndexOf(_exclude[k], StringComparison.OrdinalIgnoreCase) >= 0) return false;

            return true;
        }

        /// <summary>Matches when the terms are spread over several fields of one row.</summary>
        public bool Matches(IReadOnlyList<string?> fields)
        {
            if (IsEmpty) return true;

            for (int k = 0; k < _include.Length; k++)
            {
                bool found = false;
                for (int f = 0; f < fields.Count && !found; f++)
                    found = (fields[f] ?? string.Empty).IndexOf(_include[k], StringComparison.OrdinalIgnoreCase) >= 0;
                if (!found) return false;
            }

            for (int k = 0; k < _exclude.Length; k++)
                for (int f = 0; f < fields.Count; f++)
                    if ((fields[f] ?? string.Empty).IndexOf(_exclude[k], StringComparison.OrdinalIgnoreCase) >= 0) return false;

            return true;
        }
    }
}
