using System;
using System.Collections.Generic;
using System.Globalization;

namespace CamelRoots.Core.Points
{
    public struct Plane3
    {
        public double Nx, Ny, Nz, Ox, Oy, Oz;

        /// <summary>The normal points INTO the kept half-space.</summary>
        public Plane3(double nx, double ny, double nz, double ox, double oy, double oz)
        {
            Nx = nx; Ny = ny; Nz = nz; Ox = ox; Oy = oy; Oz = oz;
        }

        public bool Keeps(double x, double y, double z) =>
            (x - Ox) * Nx + (y - Oy) * Ny + (z - Oz) * Nz >= -1e-9;
    }

    public static class CloudFilter
    {
        public static List<Plane3> Box(double minX, double minY, double maxX, double maxY, double? minZ, double? maxZ)
        {
            if (minX > maxX) { var t = minX; minX = maxX; maxX = t; }
            if (minY > maxY) { var t = minY; minY = maxY; maxY = t; }
            double zLo = 0, zHi = 0;
            bool hasZ = minZ.HasValue && maxZ.HasValue;
            if (hasZ)
            {
                zLo = Math.Min(minZ!.Value, maxZ!.Value);
                zHi = Math.Max(minZ.Value, maxZ.Value);
            }
            var list = new List<Plane3>
            {
                new Plane3(1, 0, 0, minX, minY, zLo),
                new Plane3(-1, 0, 0, maxX, maxY, zLo),
                new Plane3(0, 1, 0, minX, minY, zLo),
                new Plane3(0, -1, 0, maxX, maxY, zLo),
            };
            if (hasZ)
            {
                list.Add(new Plane3(0, 0, 1, minX, minY, zLo));
                list.Add(new Plane3(0, 0, -1, minX, minY, zHi));
            }
            return list;
        }

        public static List<Plane3> Band(double bottom, double top)
        {
            if (bottom > top) { var t = bottom; bottom = top; top = t; }
            return new List<Plane3>
            {
                new Plane3(0, 0, 1, 0, 0, bottom),
                new Plane3(0, 0, -1, 0, 0, top),
            };
        }

        public static List<Plane3> Combine(IEnumerable<Plane3>? box, IEnumerable<Plane3>? band)
        {
            var list = new List<Plane3>();
            if (box != null) list.AddRange(box);
            if (band != null) list.AddRange(band);
            return list;
        }
    }

    public sealed class LevelInfo
    {
        public string Name = "";
        public double Elevation;
        public LevelInfo() { }
        public LevelInfo(string name, double elevation) { Name = name; Elevation = elevation; }
    }

    public sealed class LevelRange
    {
        public LevelRange(IReadOnlyList<LevelInfo> levels)
        {
            var l = new List<LevelInfo>(levels ?? new List<LevelInfo>());
            // stable ascending sort
            var idx = new List<(LevelInfo L, int I)>();
            for (int i = 0; i < l.Count; i++) idx.Add((l[i], i));
            idx.Sort((a, b) => { int c = a.L.Elevation.CompareTo(b.L.Elevation); return c != 0 ? c : a.I.CompareTo(b.I); });
            var sorted = new List<LevelInfo>();
            foreach (var e in idx) sorted.Add(e.L);
            Levels = sorted;
            First = Last = -1;
        }

        public IReadOnlyList<LevelInfo> Levels { get; }
        public int Spaces => Math.Max(0, Levels.Count - 1);
        public int First { get; private set; }
        public int Last { get; private set; }
        public bool IsEmpty => First < 0;

        private int Clamp(int s) => s < 0 ? 0 : s > Spaces - 1 ? Spaces - 1 : s;

        public void Click(int space)
        {
            if (Spaces == 0) return;
            space = Clamp(space);
            if (First == space && Last == space) Clear();
            else { First = Last = space; }
        }

        public void ShiftClick(int space)
        {
            if (Spaces == 0) return;
            if (IsEmpty) { Click(space); return; }
            space = Clamp(space);
            First = Math.Min(First, space);
            Last = Math.Max(Last, space);
        }

        public void Drag(int from, int to)
        {
            if (Spaces == 0) return;
            from = Clamp(from); to = Clamp(to);
            First = Math.Min(from, to);
            Last = Math.Max(from, to);
        }

        public void Clear() { First = Last = -1; }

        public double BottomOffset { get; set; }
        public double TopOffset { get; set; }

        public double? Bottom => IsEmpty ? (double?)null : Levels[First].Elevation + BottomOffset;
        public double? Top => IsEmpty ? (double?)null : Levels[Last + 1].Elevation + TopOffset;

        public bool Selected(int space) => !IsEmpty && space >= First && space <= Last;

        public string ToText()
        {
            var inv = CultureInfo.InvariantCulture;
            return First.ToString(inv) + ";" + Last.ToString(inv) + ";" + BottomOffset.ToString("R", inv) + ";" + TopOffset.ToString("R", inv);
        }

        public static void Apply(LevelRange r, string? text)
        {
            if (r == null || string.IsNullOrWhiteSpace(text)) return;
            var parts = text!.Split(';');
            if (parts.Length < 4) return;
            var inv = CultureInfo.InvariantCulture;
            if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, inv, out int f)) return;
            if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, inv, out int l)) return;
            if (!double.TryParse(parts[2].Trim(), NumberStyles.Float, inv, out double bo)) return;
            if (!double.TryParse(parts[3].Trim(), NumberStyles.Float, inv, out double to)) return;
            if (double.IsNaN(bo) || double.IsInfinity(bo) || double.IsNaN(to) || double.IsInfinity(to)) return;
            r.BottomOffset = bo;
            r.TopOffset = to;
            if (f < 0 || l < 0 || r.Spaces == 0) { r.Clear(); return; }
            r.Drag(f, l);
        }
    }

    public static class LevelColors
    {
        public static int For(int index, int count)
        {
            if (count <= 1) return 0x2060FF;
            if (index <= 0) return 0x2060FF;
            if (index >= count - 1) return 0xFF2020;
            double t = (double)index / (count - 1);
            double h = 225.0 * (1 - t);
            double s = 223.0 / 255.0;
            double hh = h / 60.0;
            int sector = (int)Math.Floor(hh);
            double f = hh - sector;
            double p = 1 - s, q = 1 - s * f, tt = 1 - s * (1 - f);
            double r, g, b;
            switch (sector)
            {
                case 0: r = 1; g = tt; b = p; break;
                case 1: r = q; g = 1; b = p; break;
                case 2: r = p; g = 1; b = tt; break;
                case 3: r = p; g = q; b = 1; break;
                default: r = tt; g = p; b = 1; break;
            }
            return (B(r) << 16) | (B(g) << 8) | B(b);
        }

        private static int B(double v) => (int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);
    }
}
