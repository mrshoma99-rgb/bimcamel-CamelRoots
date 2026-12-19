using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CamelRoots.Core.Sheets;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// Rename (prefix, suffix, find and replace) and Build Name (parameters, custom text and a
    /// counter joined by separators) on one column of staged rows. Every staging grid uses these.
    /// </summary>
    public static class BatchNames
    {
        public static int Rename(IEnumerable<StagedValues> rows, string key, string? prefix, string? suffix, string? find, string? with)
        {
            int changed = 0;
            foreach (var r in rows)
            {
                var v = r[key];
                var next = string.IsNullOrEmpty(find) ? v : Replace(v, find!, with ?? "");
                next = (prefix ?? "") + next + (suffix ?? "");
                if (next == v) continue;
                r[key] = next;
                changed++;
            }
            return changed;
        }

        /// <summary>Case-insensitive replace of every occurrence.</summary>
        public static string Replace(string s, string find, string with)
        {
            int at = 0;
            var sb = new StringBuilder();
            while (true)
            {
                int i = s.IndexOf(find, at, StringComparison.OrdinalIgnoreCase);
                if (i < 0) { sb.Append(s, at, s.Length - at); break; }
                sb.Append(s, at, i - at).Append(with);
                at = i + find.Length;
            }
            return sb.ToString();
        }

        /// <summary>The value a rule builds for the row at a position (0-based). Empty parts are skipped with their separator.</summary>
        public static string Build(StagedValues row, IReadOnlyList<BuildPart> parts, string separator, int position)
        {
            var sb = new StringBuilder();
            bool first = true;
            foreach (var p in parts)
            {
                string v = p.Type switch
                {
                    BuildPart.Kind.Parameter => row[p.Text],
                    BuildPart.Kind.Custom => p.Text,
                    _ => (p.Start + p.Step * position).ToString(new string('0', Math.Max(1, p.Digits)), CultureInfo.InvariantCulture),
                };
                if (v.Length == 0) continue;
                if (!first) sb.Append(p.Separator ?? separator);
                sb.Append(v);
                first = false;
            }
            return sb.ToString();
        }

        public static int BuildAll(IReadOnlyList<StagedValues> rows, string key, IReadOnlyList<BuildPart> parts, string separator)
        {
            int changed = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var v = Build(rows[i], parts, separator, i);
                if (v == rows[i][key]) continue;
                rows[i][key] = v;
                changed++;
            }
            return changed;
        }

        /// <summary>Names used more than once among the rows that stay (case-insensitive).</summary>
        public static HashSet<string> Duplicates(IEnumerable<StagedValues> rows, string key)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var twice = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
            {
                if (r.MarkedForDelete) continue;
                if (!seen.Add(r[key].Trim())) twice.Add(r[key].Trim());
            }
            return twice;
        }
    }
}
