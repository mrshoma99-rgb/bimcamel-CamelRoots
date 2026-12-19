using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;
using System.Text;

namespace CamelRoots.Core.Numbering
{
    /// <summary>How the counter part of a number is written.</summary>
    public enum CounterStyle
    {
        /// <summary>1, 2, 3 (zero-padded to <see cref="NumberFormat.Digits"/>).</summary>
        Numeric = 0,
        /// <summary>A, B, ... Z, AA, AB.</summary>
        UpperLetters = 1,
        /// <summary>a, b, ... z, aa, ab.</summary>
        LowerLetters = 2,
    }

    /// <summary>prefix + counter + suffix, with a start, a step and padding.</summary>
    [DataContract(Name = "numberFormat", Namespace = "")]
    public sealed class NumberFormat
    {
        [DataMember(Order = 0)] public string Prefix { get; set; } = string.Empty;
        [DataMember(Order = 1)] public int Start { get; set; } = 1;
        [DataMember(Order = 2)] public int Step { get; set; } = 1;
        [DataMember(Order = 3)] public int Digits { get; set; } = 1;
        [DataMember(Order = 4)] public string Suffix { get; set; } = string.Empty;
        [DataMember(Order = 5)] public CounterStyle Style { get; set; } = CounterStyle.Numeric;

        /// <summary>The value for the i-th element in order (0-based).</summary>
        public string Format(int index)
        {
            long n = (long)Start + (long)index * Step;
            string counter;
            switch (Style)
            {
                case CounterStyle.UpperLetters: counter = Letters(n, upper: true); break;
                case CounterStyle.LowerLetters: counter = Letters(n, upper: false); break;
                default:
                    var digits = Math.Max(1, Math.Min(12, Digits));
                    counter = n < 0
                        ? "-" + (-n).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')
                        : n.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
                    break;
            }
            return (Prefix ?? string.Empty) + counter + (Suffix ?? string.Empty);
        }

        /// <summary>1 = A, 26 = Z, 27 = AA. Values below 1 are written as A.</summary>
        public static string Letters(long n, bool upper)
        {
            if (n < 1) n = 1;
            var sb = new StringBuilder();
            while (n > 0)
            {
                long rem = (n - 1) % 26;
                sb.Insert(0, (char)((upper ? 'A' : 'a') + rem));
                n = (n - 1) / 26;
            }
            return sb.ToString();
        }
    }

    /// <summary>A 2D point in model units (plan coordinates).</summary>
    public readonly struct Point2
    {
        public Point2(double x, double y) { X = x; Y = y; }
        public double X { get; }
        public double Y { get; }
        public override string ToString() => "(" + X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + Y.ToString("0.###", CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>An item to be numbered: an id and where it sits.</summary>
    public readonly struct Placed
    {
        public Placed(long id, Point2 at, string? group = null) { Id = id; At = at; Group = group; }
        public long Id { get; }
        public Point2 At { get; }
        /// <summary>An optional grouping key (level name, for example) numbered as separate runs.</summary>
        public string? Group { get; }
    }

    /// <summary>The orders the renumbering tool offers.</summary>
    public static class Order
    {
        /// <summary>
        /// Along a path: each item is projected onto the nearest point of the polyline and sorted
        /// by distance along it. This is what numbering along a drawn line means; items closer than
        /// <paramref name="maxOffset"/> are kept, the rest returned in <paramref name="offPath"/>.
        /// </summary>
        public static List<Placed> AlongPath(IReadOnlyList<Placed> items, IReadOnlyList<Point2> path, double maxOffset, List<Placed>? offPath = null)
        {
            if (path == null || path.Count < 2) throw new ArgumentException("A path needs at least two points.", nameof(path));

            var keyed = new List<(Placed Item, double Along, double Offset)>(items.Count);
            foreach (var item in items)
            {
                Project(item.At, path, out var along, out var offset);
                if (maxOffset > 0 && offset > maxOffset)
                {
                    offPath?.Add(item);
                    continue;
                }
                keyed.Add((item, along, offset));
            }

            keyed.Sort((a, b) =>
            {
                int c = a.Along.CompareTo(b.Along);
                if (c != 0 && Math.Abs(a.Along - b.Along) > 1e-9) return c;
                c = a.Offset.CompareTo(b.Offset);
                return c != 0 ? c : a.Item.Id.CompareTo(b.Item.Id);
            });

            var result = new List<Placed>(keyed.Count);
            foreach (var k in keyed) result.Add(k.Item);
            return result;
        }

        /// <summary>Distance along the polyline of the closest point to p, and how far p is from it.</summary>
        public static void Project(Point2 p, IReadOnlyList<Point2> path, out double along, out double offset)
        {
            along = 0;
            offset = double.MaxValue;
            double walked = 0;

            for (int i = 0; i + 1 < path.Count; i++)
            {
                var a = path[i];
                var b = path[i + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;
                double len = Math.Sqrt(len2);
                double t = len2 <= 0 ? 0 : ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double cx = a.X + t * dx, cy = a.Y + t * dy;
                double d = Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
                if (d < offset - 1e-12)
                {
                    offset = d;
                    along = walked + t * len;
                }
                walked += len;
            }
        }

        /// <summary>
        /// Reading order: rows from top to bottom, left to right within a row. Items whose Y differs
        /// by less than <paramref name="rowTolerance"/> share a row.
        /// </summary>
        public static List<Placed> Reading(IReadOnlyList<Placed> items, double rowTolerance)
        {
            var sorted = new List<Placed>(items);
            sorted.Sort((a, b) => b.At.Y.CompareTo(a.At.Y));

            var result = new List<Placed>(sorted.Count);
            int i = 0;
            while (i < sorted.Count)
            {
                double rowTop = sorted[i].At.Y;
                int j = i;
                while (j < sorted.Count && rowTop - sorted[j].At.Y <= rowTolerance) j++;
                var row = sorted.GetRange(i, j - i);
                row.Sort((a, b) => { int c = a.At.X.CompareTo(b.At.X); return c != 0 ? c : a.Id.CompareTo(b.Id); });
                result.AddRange(row);
                i = j;
            }
            return result;
        }

        /// <summary>Sorted by one axis then the other. Descending flips the primary axis.</summary>
        public static List<Placed> ByAxis(IReadOnlyList<Placed> items, bool xFirst, bool descending)
        {
            var sorted = new List<Placed>(items);
            sorted.Sort((a, b) =>
            {
                double pa = xFirst ? a.At.X : a.At.Y, pb = xFirst ? b.At.X : b.At.Y;
                int c = descending ? pb.CompareTo(pa) : pa.CompareTo(pb);
                if (c != 0) return c;
                double sa = xFirst ? a.At.Y : a.At.X, sb = xFirst ? b.At.Y : b.At.X;
                c = sa.CompareTo(sb);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            return sorted;
        }
    }

    /// <summary>One element's new number.</summary>
    public sealed class Assignment
    {
        public Assignment(long id, string? oldValue, string newValue, string? group)
        {
            Id = id;
            OldValue = oldValue;
            NewValue = newValue;
            Group = group;
        }

        public long Id { get; }
        public string? OldValue { get; }
        public string NewValue { get; }
        public string? Group { get; }
        public bool Changes => !string.Equals(OldValue ?? string.Empty, NewValue, StringComparison.Ordinal);

        /// <summary>The new value is already used by an element that is not being renumbered.</summary>
        public bool Clashes { get; internal set; }
    }

    /// <summary>Works out new numbers for an ordered list and what they collide with.</summary>
    public static class RenumberPlan
    {
        /// <param name="ordered">The items in numbering order.</param>
        /// <param name="current">Each item's current value.</param>
        /// <param name="format">The numbering format.</param>
        /// <param name="taken">Values held by elements outside the run, which the run must not reuse.</param>
        /// <param name="restartPerGroup">Start again at <see cref="NumberFormat.Start"/> for each group.</param>
        public static List<Assignment> Build(IReadOnlyList<Placed> ordered, IReadOnlyDictionary<long, string?> current, NumberFormat format, ICollection<string>? taken, bool restartPerGroup)
        {
            var result = new List<Assignment>(ordered.Count);
            var counters = new Dictionary<string, int>(StringComparer.Ordinal);
            int index = 0;

            foreach (var item in ordered)
            {
                int i;
                if (restartPerGroup)
                {
                    var g = item.Group ?? string.Empty;
                    counters.TryGetValue(g, out i);
                    counters[g] = i + 1;
                }
                else
                {
                    i = index++;
                }

                current.TryGetValue(item.Id, out var old);
                var prefix = format.Prefix;
                var value = format.Format(i);
                if (prefix != null && prefix.IndexOf("{group}", StringComparison.OrdinalIgnoreCase) >= 0)
                    value = ReplaceGroup(value, item.Group);
                result.Add(new Assignment(item.Id, old, value, item.Group));
            }

            if (taken != null && taken.Count > 0)
            {
                var set = taken as HashSet<string> ?? new HashSet<string>(taken, StringComparer.Ordinal);
                foreach (var a in result) a.Clashes = set.Contains(a.NewValue);
            }

            return result;
        }

        private static string ReplaceGroup(string value, string? group)
        {
            int at = value.IndexOf("{group}", StringComparison.OrdinalIgnoreCase);
            return at < 0 ? value : value.Substring(0, at) + (group ?? string.Empty) + value.Substring(at + 7);
        }
    }
}
