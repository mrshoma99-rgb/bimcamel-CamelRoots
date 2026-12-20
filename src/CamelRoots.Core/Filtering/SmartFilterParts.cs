using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Filtering
{
    /// <summary>One row of the results grid: the elements of one type in one category.</summary>
    public sealed class TypeGroup
    {
        public string Category { get; set; } = "";
        public string Family { get; set; } = "";
        public string Type { get; set; } = "";
        public bool InPlace { get; set; }
        /// <summary>The linked model's file name, or empty for the host model.</summary>
        public string Link { get; set; } = "";
        public List<long> Ids { get; } = new List<long>();
        public int Count => Ids.Count;
    }

    public readonly struct ElementKey
    {
        public ElementKey(long id, string category, string family, string type, bool inPlace = false, string link = "")
        { Id = id; Category = category; Family = family; Type = type; InPlace = inPlace; Link = link; }
        public long Id { get; }
        public string Category { get; }
        public string Family { get; }
        public string Type { get; }
        public bool InPlace { get; }
        public string Link { get; }
    }

    public static class TypeGroups
    {
        /// <summary>Group elements by category, family, type and link, sorted naturally as the grid shows them.</summary>
        public static List<TypeGroup> Group(IEnumerable<ElementKey> elements)
        {
            var map = new Dictionary<(string, string, string, string), TypeGroup>();
            foreach (var e in elements)
            {
                var key = (e.Category, e.Family, e.Type, e.Link);
                if (!map.TryGetValue(key, out var g))
                    map[key] = g = new TypeGroup { Category = e.Category, Family = e.Family, Type = e.Type, Link = e.Link, InPlace = e.InPlace };
                g.Ids.Add(e.Id);
            }
            var cmp = Text.NaturalComparer.Instance;
            return map.Values.OrderBy(g => g.Category, cmp).ThenBy(g => g.Family, cmp).ThenBy(g => g.Type, cmp).ThenBy(g => g.Link, cmp).ToList();
        }
    }

    /// <summary>Which comparisons the single Filter condition offers for text and for numbers.</summary>
    public static class FilterOps
    {
        public static readonly Op[] Text = { Op.Equals, Op.NotEquals, Op.Contains, Op.NotContains, Op.BeginsWith, Op.NotBeginsWith, Op.EndsWith, Op.NotEndsWith };
        public static readonly Op[] Number = { Op.Equals, Op.NotEquals, Op.Greater, Op.GreaterOrEqual, Op.Less, Op.LessOrEqual };
        public static Op[] For(bool numeric) => numeric ? Number : Text;
    }

    public enum ParamScope { Both, Instance, Type }

    // ── Levels and reference planes ──

    public enum LevelRefKind { Level, ReferencePlane }

    /// <summary>A level or a horizontal reference plane, by name, at a height in millimetres.</summary>
    public sealed class LevelRef
    {
        public LevelRefKind Kind { get; set; }
        public string Name { get; set; } = "";
        public long Id { get; set; }
        public double ElevationMm { get; set; }
    }

    /// <summary>"Above Level 1", "Below Ref plane 2": one rule of the Levels tab.</summary>
    public sealed class LevelRule
    {
        public LevelRefKind Kind { get; set; }
        public bool Above { get; set; } = true;
        public string Name { get; set; } = "";
        /// <summary>Set by Select when a reference plane has no name to type.</summary>
        public long Id { get; set; }
    }

    public static class LevelRules
    {
        /// <summary>Tolerance for an element sitting exactly on the level: 1 mm.</summary>
        public const double ToleranceMm = 1.0;

        /// <summary>Find the reference a rule names, by id first, then by name (case ignored).</summary>
        public static LevelRef? Resolve(LevelRule rule, IReadOnlyList<LevelRef> refs)
        {
            if (rule.Id != 0)
            {
                var byId = refs.FirstOrDefault(r => r.Id == rule.Id);
                if (byId != null) return byId;
            }
            return refs.FirstOrDefault(r => r.Kind == rule.Kind && string.Equals(r.Name.Trim(), rule.Name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Above means the element's bottom is at or above the reference; below means its top is at
        /// or below it. Rules combine with all (AND) or any (OR); a rule that names nothing known fails.
        /// </summary>
        public static bool Matches(double bottomMm, double topMm, IReadOnlyList<LevelRule> rules, bool all, IReadOnlyList<LevelRef> refs)
        {
            if (rules.Count == 0) return true;
            foreach (var rule in rules)
            {
                var r = Resolve(rule, refs);
                bool ok = r != null && (rule.Above ? bottomMm >= r.ElevationMm - ToleranceMm : topMm <= r.ElevationMm + ToleranceMm);
                if (all && !ok) return false;
                if (!all && ok) return true;
            }
            return all;
        }

        /// <summary>The names of rules that match no level or plane, for a status message.</summary>
        public static List<string> Unknown(IReadOnlyList<LevelRule> rules, IReadOnlyList<LevelRef> refs) =>
            rules.Where(r => Resolve(r, refs) == null).Select(r => r.Name).ToList();
    }

    // ── Contains ──

    public enum ContainerKind { Rooms, Spaces, Mass, Zones, Areas, ScopeBox }

    /// <summary>What Set Parameter Value writes for an element inside more than one container.</summary>
    public enum MultipleContainers { First, JoinAll, Skip }

    public static class ContainValues
    {
        /// <summary>
        /// The value to write per element, from the containers each sits in (in container order).
        /// Elements in no container are left out.
        /// </summary>
        public static Dictionary<long, string> Resolve(IReadOnlyDictionary<long, List<string>> containersOf, MultipleContainers mode, string separator = "; ")
        {
            var result = new Dictionary<long, string>();
            foreach (var kv in containersOf)
            {
                var values = kv.Value.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                if (values.Count == 0) continue;
                if (values.Count == 1) { result[kv.Key] = values[0]; continue; }
                switch (mode)
                {
                    case MultipleContainers.First: result[kv.Key] = values[0]; break;
                    case MultipleContainers.JoinAll: result[kv.Key] = string.Join(separator, values); break;
                }
            }
            return result;
        }

        /// <summary>Invert container → elements into element → container values, keeping container order.</summary>
        public static Dictionary<long, List<string>> ByElement(IEnumerable<KeyValuePair<string, IReadOnlyCollection<long>>> containers)
        {
            var map = new Dictionary<long, List<string>>();
            foreach (var c in containers)
                foreach (var id in c.Value)
                {
                    if (!map.TryGetValue(id, out var list)) map[id] = list = new List<string>();
                    list.Add(c.Key);
                }
            return map;
        }
    }
}

namespace CamelRoots.Core.Filtering
{
    using CamelRoots.Core.Numbering;

    public static class Polygon2
    {
        /// <summary>Even-odd test of a point against closed loops (outer boundary and holes).</summary>
        public static bool Contains(IReadOnlyList<IReadOnlyList<Point2>> loops, Point2 p)
        {
            bool inside = false;
            foreach (var loop in loops)
                for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
                {
                    var a = loop[i]; var b = loop[j];
                    if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                        inside = !inside;
                }
            return inside;
        }
    }
}
