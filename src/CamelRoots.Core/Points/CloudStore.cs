using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Points
{
    public sealed class CloudBoundary
    {
        public string Name = "";
        public double MinX, MinY, MaxX, MaxY;
        public double? MinZ, MaxZ;
        /// <summary>No points inside when drawn.</summary>
        public bool Empty;
        public List<Plane3> Planes() => CloudFilter.Box(MinX, MinY, MaxX, MaxY, MinZ, MaxZ);
    }

    public enum CloudColorMode { NoOverride = 0, ByLevels = 1, ByScan = 2, Intensity = 3, Normals = 4 }

    public sealed class ViewPreset
    {
        public string Name = "";
        public Dictionary<string, bool> Visible = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public CloudColorMode Color;
        public bool Halftone;
        public int PointSize;
    }

    public sealed class ModelPreset
    {
        public string Name = "";
        /// <summary>LevelRange.ToText().</summary>
        public string Levels = "";
        /// <summary>Boundary name or "".</summary>
        public string Boundary = "";
    }

    public sealed class CloudStore
    {
        private const string Header = "CRCLOUD1";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public List<CloudBoundary> Boundaries { get; } = new List<CloudBoundary>();
        public List<ViewPreset> ViewPresets { get; } = new List<ViewPreset>();
        public List<ModelPreset> ModelPresets { get; } = new List<ModelPreset>();

        private static string D(double v) => v.ToString("R", Inv);
        private static string D(double? v) => v.HasValue ? D(v.Value) : "";

        private static string Esc(string? s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s!.Length + 4);
            foreach (var c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Unesc(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 't' ? '\t' : n == 'n' ? '\n' : n == 'r' ? '\r' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append(Header).Append('\n');
            foreach (var b in Boundaries)
                sb.Append("B\t").Append(Esc(b.Name)).Append('\t').Append(D(b.MinX)).Append('\t').Append(D(b.MinY)).Append('\t')
                  .Append(D(b.MaxX)).Append('\t').Append(D(b.MaxY)).Append('\t').Append(D(b.MinZ)).Append('\t').Append(D(b.MaxZ))
                  .Append('\t').Append(b.Empty ? "1" : "0").Append('\n');
            foreach (var v in ViewPresets)
            {
                sb.Append("V\t").Append(Esc(v.Name)).Append('\t').Append(((int)v.Color).ToString(Inv)).Append('\t')
                  .Append(v.Halftone ? "1" : "0").Append('\t').Append(v.PointSize.ToString(Inv));
                foreach (var kv in v.Visible)
                    sb.Append('\t').Append(Esc(kv.Key)).Append('\t').Append(kv.Value ? "1" : "0");
                sb.Append('\n');
            }
            foreach (var m in ModelPresets)
                sb.Append("M\t").Append(Esc(m.Name)).Append('\t').Append(Esc(m.Levels)).Append('\t').Append(Esc(m.Boundary)).Append('\n');
            return sb.ToString();
        }

        private static double Num(string s) => double.Parse(s, NumberStyles.Float, Inv);
        private static double? NumOpt(string s) => s.Length == 0 ? (double?)null : Num(s);

        public static CloudStore Parse(string? text)
        {
            var store = new CloudStore();
            if (string.IsNullOrEmpty(text)) return store;
            var lines = text!.Split('\n');
            int first = 0;
            while (first < lines.Length && lines[first].Trim().Length == 0) first++;
            if (first >= lines.Length || lines[first].TrimEnd('\r') != Header) return store;
            for (int li = first + 1; li < lines.Length; li++)
            {
                var line = lines[li].TrimEnd('\r');
                if (line.Length == 0) continue;
                var f = line.Split('\t');
                try
                {
                    switch (f[0])
                    {
                        case "B" when f.Length >= 9:
                            store.Boundaries.Add(new CloudBoundary
                            {
                                Name = Unesc(f[1]),
                                MinX = Num(f[2]), MinY = Num(f[3]), MaxX = Num(f[4]), MaxY = Num(f[5]),
                                MinZ = NumOpt(f[6]), MaxZ = NumOpt(f[7]),
                                Empty = f[8] == "1",
                            });
                            break;
                        case "V" when f.Length >= 5:
                            {
                                var v = new ViewPreset
                                {
                                    Name = Unesc(f[1]),
                                    Color = (CloudColorMode)int.Parse(f[2], NumberStyles.Integer, Inv),
                                    Halftone = f[3] == "1",
                                    PointSize = int.Parse(f[4], NumberStyles.Integer, Inv),
                                };
                                for (int i = 5; i + 1 < f.Length; i += 2) v.Visible[Unesc(f[i])] = f[i + 1] == "1";
                                store.ViewPresets.Add(v);
                                break;
                            }
                        case "M" when f.Length >= 4:
                            store.ModelPresets.Add(new ModelPreset { Name = Unesc(f[1]), Levels = Unesc(f[2]), Boundary = Unesc(f[3]) });
                            break;
                    }
                }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return store;
        }

        public static string UniqueName(string wanted, IEnumerable<string> taken)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in taken) if (t != null) set.Add(t);
            if (!set.Contains(wanted)) return wanted;
            for (int n = 2; ; n++)
            {
                var c = wanted + " " + n.ToString(Inv);
                if (!set.Contains(c)) return c;
            }
        }

        public CloudBoundary Duplicate(CloudBoundary b)
        {
            var names = new List<string>();
            foreach (var x in Boundaries) names.Add(x.Name);
            var copy = new CloudBoundary
            {
                Name = UniqueName(b.Name + " copy", names),
                MinX = b.MinX, MinY = b.MinY, MaxX = b.MaxX, MaxY = b.MaxY,
                MinZ = b.MinZ, MaxZ = b.MaxZ, Empty = b.Empty,
            };
            int i = Boundaries.IndexOf(b);
            if (i < 0) Boundaries.Add(copy); else Boundaries.Insert(i + 1, copy);
            return copy;
        }

        public static CloudBoundary FromScopeBox(string name, double minX, double minY, double minZ, double maxX, double maxY, double maxZ, bool useHeight) =>
            new CloudBoundary
            {
                Name = name,
                MinX = Math.Min(minX, maxX), MaxX = Math.Max(minX, maxX),
                MinY = Math.Min(minY, maxY), MaxY = Math.Max(minY, maxY),
                MinZ = useHeight ? Math.Min(minZ, maxZ) : (double?)null,
                MaxZ = useHeight ? Math.Max(minZ, maxZ) : (double?)null,
            };
    }
}
