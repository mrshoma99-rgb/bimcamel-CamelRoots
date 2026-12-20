using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CamelRoots.Core.Cad
{
    /// <summary>The kinds of CAD geometry the tracer turns into Revit lines.</summary>
    public enum CadShape { Line, Arc, PolyLine, Ellipse, Hatch }

    /// <summary>
    /// Which Revit line style each CAD layer (or each shape kind) becomes. Saved as text, one "key = style"
    /// line each, so a team can share one mapping across projects.
    /// </summary>
    public sealed class TracingMap
    {
        public const string Skip = "<Skip>";
        private readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string this[string key]
        {
            get => _map.TryGetValue(key, out var v) ? v : Skip;
            set { if (string.IsNullOrEmpty(value) || value == Skip) _map.Remove(key); else _map[key] = value; }
        }

        public IEnumerable<string> Keys => _map.Keys;
        public int Count => _map.Count;

        public string ToText()
        {
            var sb = new StringBuilder("# CamelRoots CAD tracing map: layer or shape = Revit line style\n");
            foreach (var kv in _map.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
            return sb.ToString();
        }

        /// <summary>Read a saved map. Lines without " = " and comments are ignored; a style the project lacks is dropped.</summary>
        public static TracingMap Parse(string text, ICollection<string>? knownStyles = null)
        {
            var m = new TracingMap();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                int i = line.IndexOf(" = ", StringComparison.Ordinal);
                if (i <= 0) continue;
                var key = line.Substring(0, i).Trim();
                var style = line.Substring(i + 3).Trim();
                if (knownStyles != null && !knownStyles.Contains(style)) continue;
                m[key] = style;
            }
            return m;
        }
    }

    public static class CadTracing
    {
        /// <summary>Revit refuses lines shorter than this (feet): about 0.8 mm.</summary>
        public const double ShortCurve = 0.00256;

        public static string Label(CadShape s) => s == CadShape.PolyLine ? "PolyLine" : s.ToString();

        /// <summary>
        /// A polyline as straight segments Revit will accept: repeated and too-close points are merged,
        /// so a dense CAD polyline never fails on a sliver.
        /// </summary>
        public static List<(double X1, double Y1, double X2, double Y2)> Segments(IReadOnlyList<(double X, double Y)> points, double tolerance = ShortCurve)
        {
            var result = new List<(double, double, double, double)>();
            if (points.Count < 2) return result;
            var last = points[0];
            for (int i = 1; i < points.Count; i++)
            {
                var p = points[i];
                double dx = p.X - last.X, dy = p.Y - last.Y;
                bool final = i == points.Count - 1;
                if (Math.Sqrt(dx * dx + dy * dy) < tolerance)
                {
                    // The last point is never dropped: the end of the previous segment moves to it instead.
                    if (final && result.Count > 0)
                    {
                        var prev = result[result.Count - 1];
                        result[result.Count - 1] = (prev.Item1, prev.Item2, p.X, p.Y);
                    }
                    continue;
                }
                result.Add((last.X, last.Y, p.X, p.Y));
                last = p;
            }
            return result;
        }

        /// <summary>The style for a piece of geometry: by its layer, or by its shape when the list is sorted by shape.</summary>
        public static string StyleFor(TracingMap map, string layer, CadShape shape, bool byShape) =>
            byShape ? map[Label(shape)] : map[layer];
    }
}
