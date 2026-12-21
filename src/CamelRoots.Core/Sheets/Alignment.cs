using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Sheets
{
    /// <summary>An axis-aligned box on a sheet, in sheet units.</summary>
    public readonly struct Box2
    {
        public Box2(double minX, double minY, double maxX, double maxY)
        {
            MinX = Math.Min(minX, maxX); MinY = Math.Min(minY, maxY);
            MaxX = Math.Max(minX, maxX); MaxY = Math.Max(minY, maxY);
        }
        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }
        public double CentreX => (MinX + MaxX) / 2;
        public double CentreY => (MinY + MaxY) / 2;
    }

    /// <summary>Which point of a viewport's box is lined up with the reference.</summary>
    public enum Anchor
    {
        Centre,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
    }

    public static class Alignment
    {
        public static (double X, double Y) Point(Box2 b, Anchor a) => a switch
        {
            Anchor.TopLeft => (b.MinX, b.MaxY),
            Anchor.TopRight => (b.MaxX, b.MaxY),
            Anchor.BottomLeft => (b.MinX, b.MinY),
            Anchor.BottomRight => (b.MaxX, b.MinY),
            _ => (b.CentreX, b.CentreY),
        };

        /// <summary>The move that puts <paramref name="target"/>'s anchor on <paramref name="reference"/>'s.</summary>
        public static (double DX, double DY) Move(Box2 reference, Box2 target, Anchor anchor)
        {
            var r = Point(reference, anchor);
            var t = Point(target, anchor);
            return (r.X - t.X, r.Y - t.Y);
        }

        /// <summary>Moves smaller than this are rounding noise and are not written.</summary>
        public const double Tolerance = 1e-6;

        public static bool IsNoMove((double DX, double DY) m) => Math.Abs(m.DX) < Tolerance && Math.Abs(m.DY) < Tolerance;
        private static readonly HashSet<string> Plans = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Floor Plan", "Ceiling Plan", "Structural Plan", "Area Plan" };

        public static bool IsPlan(string kind) => Plans.Contains(kind);

        /// <summary>
        /// Views that line up like the reference: the same kind (all plan kinds count as one) at
        /// the same scale. Drafting views match whatever their scale. A scale of 0 is unknown and
        /// matches any scale.
        /// </summary>
        public static bool IsSimilar(string refKind, int refScale, string kind, int scale)
        {
            bool sameKind = string.Equals(refKind, kind, StringComparison.OrdinalIgnoreCase) || (IsPlan(refKind) && IsPlan(kind));
            if (!sameKind) return false;
            if (string.Equals(kind, "Drafting", StringComparison.OrdinalIgnoreCase)) return true;
            return refScale == 0 || scale == 0 || refScale == scale;
        }
    }
}
