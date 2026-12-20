using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CamelRoots.Core.Text;

namespace CamelRoots.Core.Styles
{
    /// <summary>The kinds of style the Style Merge tool can replace. Each kind is merged only with its own kind.</summary>
    public enum StyleKind
    {
        LineStyles,
        LinePatterns,
        FilledRegions,
        FillPatterns,
        DimensionStyles,
        TextStyles,
        Materials,
        Families
    }

    /// <summary>
    /// One style as shown in the Style Merge grid. A plain data holder with settable properties
    /// so WPF can bind to it, and so the Revit layer can fill it without extra constructors.
    /// </summary>
    public sealed class StyleEntry
    {
        public long Id { get; set; }
        public StyleKind Kind { get; set; }
        public string Name { get; set; } = "";

        /// <summary>Family category or dimension style type. Empty for kinds that have no grouping.</summary>
        public string Group { get; set; } = "";

        /// <summary>Column values in display order, e.g. ("Line Pattern", "Dash"). Order is kept so the grid matches Revit.</summary>
        public List<KeyValuePair<string, string>> Props { get; set; } = new List<KeyValuePair<string, string>>();

        /// <summary>"#RRGGBB", or empty when the style has no colour.</summary>
        public string Color { get; set; } = "";

        public int Instances { get; set; }

        /// <summary>Revit's own style. Revit refuses to delete these, so we never offer to.</summary>
        public bool BuiltIn { get; set; }

        /// <summary>Family type names, used to pair old types with new ones when families are merged.</summary>
        public List<string> Types { get; set; } = new List<string>();

        /// <summary>Looks up a column value by its header; empty when the column is missing.</summary>
        public string Prop(string key)
        {
            foreach (var kv in Props)
                if (string.Equals(kv.Key, key, StringComparison.Ordinal)) return kv.Value ?? "";
            return "";
        }
    }

    /// <summary>The cleaned-up set of replacements to run, plus anything we refused to run and why.</summary>
    public sealed class MergePlan
    {
        public List<(long From, long To)> Pairs { get; set; } = new List<(long From, long To)>();
        public List<string> Errors { get; set; } = new List<string>();
    }

    /// <summary>
    /// Pure logic behind Style Merge. Kept free of Revit types so it can be unit tested;
    /// the add-in only has to feed it entries and apply the resulting pairs.
    /// </summary>
    public static class StyleMerge
    {
        // Copy markers Revit and users add when duplicating: " 2", "2", " (1)", " - copy", " copy 3".
        private static readonly Regex CopyMarker = new Regex(
            // Only one or two trailing digits count as a copy number: "Door 900" and "Door 1200" are sizes, not copies.
            @"(\s*\(\d+\)|\s*-\s*copy(\s*\d+)?|\s+copy(\s*\d+)?|(?<!\d)\s*\d{1,2})\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Flags styles that look like copies of each other so the user can merge them first.
        /// Returns id to group number (1, 2, ... by first appearance); styles with no twin are left out.
        /// Names are ignored for most kinds because duplicates usually differ only in name;
        /// families are matched by name because their content is not comparable here.
        /// </summary>
        public static Dictionary<long, int> Duplicates(IReadOnlyList<StyleEntry> entries)
        {
            int n = entries.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra == rb) return;
                // Keep the earlier index as root so group order follows first appearance.
                if (ra < rb) parent[rb] = ra; else parent[ra] = rb;
            }

            // Non-family kinds: bucket by a signature, no pairwise work needed.
            var buckets = new Dictionary<string, int>();
            for (int i = 0; i < n; i++)
            {
                var e = entries[i];
                if (e.Kind == StyleKind.Families) continue;
                string sig = Signature(e);
                if (buckets.TryGetValue(sig, out int first)) Union(first, i);
                else buckets[sig] = i;
            }

            // Families: a family is a probable copy when one cleaned name contains the other.
            var norm = new string[n];
            for (int i = 0; i < n; i++)
                if (entries[i].Kind == StyleKind.Families) norm[i] = NormaliseName(entries[i].Name);

            for (int i = 0; i < n; i++)
            {
                if (entries[i].Kind != StyleKind.Families || norm[i].Length == 0) continue;
                for (int j = i + 1; j < n; j++)
                {
                    if (entries[j].Kind != StyleKind.Families || norm[j].Length == 0) continue;
                    if (!SameText(entries[i].Group, entries[j].Group)) continue;
                    if (norm[i].IndexOf(norm[j], StringComparison.Ordinal) >= 0
                        || norm[j].IndexOf(norm[i], StringComparison.Ordinal) >= 0)
                        Union(i, j);
                }
            }

            var size = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                size[r] = size.TryGetValue(r, out int c) ? c + 1 : 1;
            }

            var result = new Dictionary<long, int>();
            var groupNumber = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (size[r] < 2) continue;
                if (!groupNumber.TryGetValue(r, out int g))
                {
                    g = groupNumber.Count + 1;
                    groupNumber[r] = g;
                }
                result[entries[i].Id] = g;
            }
            return result;
        }

        /// <summary>
        /// Styles the source can be replaced with: same kind (and same category or type for families
        /// and dimension styles, since Revit can't swap across those), sorted the way people read names.
        /// </summary>
        public static List<StyleEntry> Candidates(StyleEntry source, IReadOnlyList<StyleEntry> all)
        {
            bool needGroup = source.Kind == StyleKind.Families || source.Kind == StyleKind.DimensionStyles;
            var list = new List<StyleEntry>();
            foreach (var e in all)
            {
                if (ReferenceEquals(e, source) || e.Id == source.Id) continue;
                if (e.Kind != source.Kind) continue;
                if (needGroup && !SameText(e.Group, source.Group)) continue;
                list.Add(e);
            }
            // List.Sort is unstable; OrderBy keeps equal names in their original order.
            return list.OrderBy(e => e.Name, NaturalComparer.Instance).ToList();
        }

        /// <summary>
        /// Turns the user's picks into something safe to run. Chains are flattened so each old style
        /// goes straight to its final target (otherwise the middle one is deleted before it is used),
        /// and loops are refused because no style would be left to keep.
        /// </summary>
        public static MergePlan Plan(IEnumerable<(long From, long To)> pairs)
        {
            var plan = new MergePlan();

            // Last pick wins when the user changed their mind for the same source.
            var map = new Dictionary<long, long>();
            foreach (var (from, to) in pairs)
            {
                if (from == to) continue;
                map[from] = to;
            }

            // Every source has exactly one target, so each cycle is found by walking until we revisit a node.
            var state = new Dictionary<long, int>(); // 1 = on current walk, 2 = finished
            var cycleNodes = new HashSet<long>();
            foreach (var start in map.Keys.OrderBy(k => k))
            {
                if (state.ContainsKey(start)) continue;
                var path = new List<long>();
                long cur = start;
                while (map.ContainsKey(cur) && !state.ContainsKey(cur))
                {
                    state[cur] = 1;
                    path.Add(cur);
                    cur = map[cur];
                }
                if (map.ContainsKey(cur) && state[cur] == 1)
                {
                    int idx = path.IndexOf(cur);
                    var cycle = path.Skip(idx).OrderBy(x => x).ToList();
                    foreach (var c in cycle) cycleNodes.Add(c);
                    plan.Errors.Add("These styles replace each other: " + string.Join(", ", cycle.Select(c => c.ToString())));
                }
                foreach (var p in path) state[p] = 2;
            }

            foreach (var c in cycleNodes) map.Remove(c);

            // A source pointing into a dropped cycle stays: the cycle member it targets still exists.
            foreach (var from in map.Keys.OrderBy(k => k))
            {
                long to = map[from];
                while (map.TryGetValue(to, out long next)) to = next;
                plan.Pairs.Add((from, to));
            }
            return plan;
        }

        /// <summary>
        /// Pairs an old family type with a new one so instances keep their size/variant:
        /// same name if there is one, otherwise the first new type. Null when the new family has no types.
        /// </summary>
        public static string? MatchType(string oldType, IReadOnlyList<string> newTypes)
        {
            if (newTypes == null || newTypes.Count == 0) return null;
            foreach (var t in newTypes)
                if (string.Equals(t, oldType, StringComparison.OrdinalIgnoreCase)) return t;
            return newTypes[0];
        }

        /// <summary>Only unused, non-built-in styles can go; deleting one still in use would take its instances with it.</summary>
        public static bool CanDelete(StyleEntry e) => !e.BuiltIn && e.Instances == 0;

        private static bool SameText(string? a, string? b) =>
            string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        private static string Signature(StyleEntry e)
        {
            var sb = new StringBuilder();
            sb.Append((int)e.Kind).Append('\u001f');
            sb.Append((e.Group ?? "").Trim().ToLowerInvariant()).Append('\u001f');
            sb.Append((e.Color ?? "").Trim().ToLowerInvariant());
            foreach (var kv in e.Props)
                sb.Append('\u001f').Append((kv.Value ?? "").Trim().ToLowerInvariant());
            return sb.ToString();
        }

        private static string NormaliseName(string? name)
        {
            string s = (name ?? "").Trim().ToLowerInvariant();
            string stripped = CopyMarker.Replace(s, "").Trim();
            // A name that is only a marker ("2") keeps itself rather than becoming empty.
            return stripped.Length == 0 ? s : stripped;
        }
    }
}
