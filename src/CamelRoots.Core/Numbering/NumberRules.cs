using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Numbering
{
    /// <summary>An axis-aligned rectangle in plan coordinates. Min and max are normalised.</summary>
    public readonly struct Rect2
    {
        public Rect2(double minX, double minY, double maxX, double maxY)
        {
            MinX = Math.Min(minX, maxX);
            MaxX = Math.Max(minX, maxX);
            MinY = Math.Min(minY, maxY);
            MaxY = Math.Max(minY, maxY);
        }

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        /// <summary>True when the point is inside the rectangle or on its edge.</summary>
        public bool Contains(Point2 p) => p.X >= MinX && p.X <= MaxX && p.Y >= MinY && p.Y <= MaxY;
    }

    /// <summary>An item known by its bounding box in plan: an id, the box and an optional group.</summary>
    public readonly struct Boxed
    {
        public Boxed(long id, Rect2 box, string? group = null) { Id = id; Box = box; Group = group; }
        public long Id { get; }
        public Rect2 Box { get; }
        public string? Group { get; }
    }

    /// <summary>Orders by what a drawn line passes through rather than by where items sit.</summary>
    public static class LineOrder
    {
        /// <summary>
        /// Items whose box is touched by the polyline, ordered by the distance along the path of the
        /// first point where the path touches the box (ties by id). Items not touched are left out.
        /// </summary>
        public static List<long> Crossing(IReadOnlyList<Boxed> items, IReadOnlyList<Point2> path)
        {
            var result = new List<long>();
            if (items == null || path == null || path.Count == 0) return result;

            var hits = new List<(long Id, double Along)>();
            foreach (var item in items)
            {
                if (FirstTouch(item.Box, path, out var along)) hits.Add((item.Id, along));
            }

            hits.Sort((a, b) =>
            {
                if (Math.Abs(a.Along - b.Along) > 1e-9) return a.Along.CompareTo(b.Along);
                return a.Id.CompareTo(b.Id);
            });
            foreach (var h in hits) result.Add(h.Id);
            return result;
        }

        /// <summary>
        /// For each vertex of the path in order, the items whose box contains that vertex. An item
        /// appears once, at the first vertex that hits it; items at the same vertex are ordered by id.
        /// </summary>
        public static List<long> Vertex(IReadOnlyList<Boxed> items, IReadOnlyList<Point2> path)
        {
            var result = new List<long>();
            if (items == null || path == null) return result;

            var seen = new HashSet<long>();
            foreach (var p in path)
            {
                var here = new List<long>();
                foreach (var item in items)
                {
                    if (!seen.Contains(item.Id) && item.Box.Contains(p)) here.Add(item.Id);
                }
                here.Sort();
                foreach (var id in here)
                {
                    if (seen.Add(id)) result.Add(id);
                }
            }
            return result;
        }

        private static bool FirstTouch(Rect2 box, IReadOnlyList<Point2> path, out double along)
        {
            along = 0;
            if (path.Count == 1)
            {
                return box.Contains(path[0]);
            }

            double walked = 0;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                var a = path[i];
                var b = path[i + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);

                if (Clip(box, a, dx, dy, out var tEnter))
                {
                    along = walked + tEnter * len;
                    return true;
                }
                walked += len;
            }
            return false;
        }

        /// <summary>Liang-Barsky: the first parameter t in [0,1] at which the segment touches the box.</summary>
        private static bool Clip(Rect2 box, Point2 a, double dx, double dy, out double tEnter)
        {
            double t0 = 0, t1 = 1;
            tEnter = 0;
            if (!Slab(-dx, a.X - box.MinX, ref t0, ref t1)) return false;
            if (!Slab(dx, box.MaxX - a.X, ref t0, ref t1)) return false;
            if (!Slab(-dy, a.Y - box.MinY, ref t0, ref t1)) return false;
            if (!Slab(dy, box.MaxY - a.Y, ref t0, ref t1)) return false;
            tEnter = t0;
            return true;
        }

        private static bool Slab(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0) return q >= 0;
            double r = q / p;
            if (p < 0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }
    }

    /// <summary>What one field of a number rule is made of.</summary>
    public enum RulePartKind
    {
        /// <summary>The value of a parameter on the element.</summary>
        Parameter = 0,
        /// <summary>A fixed piece of text.</summary>
        Custom = 1,
        /// <summary>The running counter.</summary>
        Counter = 2,
    }

    /// <summary>One field of a <see cref="NumberRule"/>.</summary>
    public sealed class RulePart
    {
        public RulePartKind Kind { get; set; } = RulePartKind.Parameter;

        /// <summary>The parameter name (Parameter) or the literal text (Custom). Unused for Counter.</summary>
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>Builds a value from fields, like "L01-D-003": parameters, custom text and a counter.</summary>
    public sealed class NumberRule
    {
        public List<RulePart> Parts { get; set; } = new List<RulePart>();
        public string Separator { get; set; } = "-";
        public int CounterStart { get; set; } = 1;
        public int CounterStep { get; set; } = 1;
        public int CounterDigits { get; set; } = 1;

        /// <summary>Parameter names; when any of their values changes from one element to the next the counter restarts.</summary>
        public List<string> ResetOn { get; set; } = new List<string>();

        /// <summary>One value per id in order. Parameter values come from <paramref name="valueOf"/>(id, name).</summary>
        public static List<string> Compose(NumberRule rule, IReadOnlyList<long> ordered, Func<long, string, string?> valueOf)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (ordered == null) throw new ArgumentNullException(nameof(ordered));
            if (valueOf == null) throw new ArgumentNullException(nameof(valueOf));

            var result = new List<string>(ordered.Count);
            var resets = rule.ResetOn ?? new List<string>();
            string[]? previous = null;
            long counter = rule.CounterStart;

            for (int i = 0; i < ordered.Count; i++)
            {
                long id = ordered[i];

                var current = new string[resets.Count];
                for (int r = 0; r < resets.Count; r++) current[r] = valueOf(id, resets[r]) ?? string.Empty;

                if (i == 0) counter = rule.CounterStart;
                else if (Differs(previous!, current)) counter = rule.CounterStart;
                else counter += rule.CounterStep;
                previous = current;

                var pieces = new List<string>();
                foreach (var part in rule.Parts ?? new List<RulePart>())
                {
                    string piece;
                    switch (part.Kind)
                    {
                        case RulePartKind.Parameter: piece = valueOf(id, part.Text ?? string.Empty) ?? string.Empty; break;
                        case RulePartKind.Custom: piece = part.Text ?? string.Empty; break;
                        default: piece = FormatCounter(counter, rule.CounterDigits); break;
                    }
                    if (piece.Length > 0) pieces.Add(piece);
                }
                result.Add(string.Join(rule.Separator ?? string.Empty, pieces));
            }
            return result;
        }

        /// <summary>A short text for a dropdown, like "Level - Custom(D) - Counter(001)".</summary>
        public string Describe()
        {
            var pieces = new List<string>();
            foreach (var part in Parts)
            {
                switch (part.Kind)
                {
                    case RulePartKind.Parameter: pieces.Add(part.Text); break;
                    case RulePartKind.Custom: pieces.Add("Custom(" + part.Text + ")"); break;
                    default: pieces.Add("Counter(" + FormatCounter(CounterStart, CounterDigits) + ")"); break;
                }
            }
            return string.Join(" - ", pieces);
        }

        /// <summary>
        /// Line-based text: "numberrule=1", then sep=, start=, step=, digits=, one reset= per
        /// reset parameter and one part=Kind:Text per part. Backslash, CR and LF are escaped as \\, \r, \n.
        /// </summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("numberrule=1\n");
            sb.Append("sep=").Append(Escape(Separator)).Append('\n');
            sb.Append("start=").Append(CounterStart.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("step=").Append(CounterStep.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("digits=").Append(CounterDigits.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var r in ResetOn) sb.Append("reset=").Append(Escape(r)).Append('\n');
            foreach (var p in Parts) sb.Append("part=").Append(p.Kind.ToString()).Append(':').Append(Escape(p.Text)).Append('\n');
            return sb.ToString();
        }

        /// <summary>Reads <see cref="ToText"/> output. Returns null for anything that is not a rule.</summary>
        public static NumberRule? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var rule = new NumberRule();
            bool header = false;

            foreach (var raw in text!.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) return null;
                string key = line.Substring(0, eq);
                string value = line.Substring(eq + 1);

                switch (key)
                {
                    case "numberrule":
                        if (value != "1") return null;
                        header = true;
                        break;
                    case "sep": rule.Separator = Unescape(value); break;
                    case "start": if (!TryInt(value, out var s)) return null; rule.CounterStart = s; break;
                    case "step": if (!TryInt(value, out var st)) return null; rule.CounterStep = st; break;
                    case "digits": if (!TryInt(value, out var d)) return null; rule.CounterDigits = d; break;
                    case "reset": rule.ResetOn.Add(Unescape(value)); break;
                    case "part":
                        int colon = value.IndexOf(':');
                        if (colon <= 0) return null;
                        if (!Enum.TryParse<RulePartKind>(value.Substring(0, colon), out var kind) || !Enum.IsDefined(typeof(RulePartKind), kind)) return null;
                        rule.Parts.Add(new RulePart { Kind = kind, Text = Unescape(value.Substring(colon + 1)) });
                        break;
                    default: return null;
                }
            }
            return header ? rule : null;
        }

        private static bool Differs(string[] a, string[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string FormatCounter(long n, int digits)
        {
            digits = Math.Max(1, Math.Min(12, digits));
            return n < 0
                ? "-" + (-n).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')
                : n.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
        }

        private static bool TryInt(string s, out int v) =>
            int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v);

        private static string Escape(string? s) =>
            (s ?? string.Empty).Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");

        private static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n == 'r' ? '\r' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
