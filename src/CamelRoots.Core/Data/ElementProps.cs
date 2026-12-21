using System;
using System.Collections.Generic;
using System.Globalization;

namespace CamelRoots.Core.Data
{
    public enum RefPoint { InternalOrigin, ProjectBasePoint, SurveyPoint }

    public sealed class PropDef
    {
        public string Key { get; }
        public string Group { get; }
        public string Label { get; }
        public bool IsLength { get; }
        public bool IsYesNo { get; }

        public PropDef(string key, string group, string label, bool isLength, bool isYesNo)
        {
            Key = key; Group = group; Label = label; IsLength = isLength; IsYesNo = isYesNo;
        }
    }

    /// <summary>Hidden element properties (coordinates, ids, flags) that Parameter Fill can write into parameters.</summary>
    public static class ElementProps
    {
        private static readonly string[] Axes = { "X", "Y", "Z" };
        private static readonly string[] CoordPrefixes = { "LocationPoint", "LineStart", "LineEnd", "BBoxMin", "BBoxMax", "BBoxCenter" };

        private static string Suffix(RefPoint r) =>
            r == RefPoint.InternalOrigin ? " (Internal Origin)" : r == RefPoint.ProjectBasePoint ? " (Project Base Point)" : " (Survey Point)";

        private static readonly List<PropDef> AllList = Build();
        private static readonly Dictionary<string, PropDef> ByKey = BuildIndex();

        public static IReadOnlyList<PropDef> All => AllList;

        private static List<PropDef> Build()
        {
            var l = new List<PropDef>();
            var points = (RefPoint[])Enum.GetValues(typeof(RefPoint));
            foreach (var r in points)
                foreach (var a in Axes)
                    l.Add(new PropDef("LocationPoint_" + r + "_" + a, "Location Point", "Location " + a + Suffix(r), true, false));
            foreach (var r in points)
            {
                foreach (var a in Axes) l.Add(new PropDef("LineStart_" + r + "_" + a, "Line Ends", "Start " + a + Suffix(r), true, false));
                foreach (var a in Axes) l.Add(new PropDef("LineEnd_" + r + "_" + a, "Line Ends", "End " + a + Suffix(r), true, false));
            }
            foreach (var r in points)
            {
                foreach (var a in Axes) l.Add(new PropDef("BBoxMin_" + r + "_" + a, "Bounding Box", "Min " + a + Suffix(r), true, false));
                foreach (var a in Axes) l.Add(new PropDef("BBoxMax_" + r + "_" + a, "Bounding Box", "Max " + a + Suffix(r), true, false));
                foreach (var a in Axes) l.Add(new PropDef("BBoxCenter_" + r + "_" + a, "Bounding Box", "Center " + a + Suffix(r), true, false));
            }
            l.Add(new PropDef("ElementId", "Identity", "Element ID", false, false));
            l.Add(new PropDef("UniqueId", "Identity", "GUID (Unique ID)", false, false));
            l.Add(new PropDef("FacingFlipped", "Orientation", "Flipped Face Orientation", false, true));
            l.Add(new PropDef("HandFlipped", "Orientation", "Flipped Hand Orientation", false, true));
            l.Add(new PropDef("Mirrored", "Orientation", "Mirrored", false, true));
            l.Add(new PropDef("WallFlipped", "Orientation", "Flipped (walls)", false, true));
            l.Add(new PropDef("Rotation", "Rotation", "Rotation in plan (degrees)", false, false));
            return l;
        }

        private static Dictionary<string, PropDef> BuildIndex()
        {
            var d = new Dictionary<string, PropDef>(StringComparer.Ordinal);
            foreach (var p in AllList) d[p.Key] = p;
            return d;
        }

        public static PropDef? Find(string key)
        {
            if (key == null) return null;
            return ByKey.TryGetValue(key, out var d) ? d : null;
        }

        /// <summary>The reference point and axis of a coordinate key; null for any other key.</summary>
        public static (RefPoint Point, string Axis)? Parse(string key)
        {
            if (Find(key) == null) return null;
            var parts = key.Split('_');
            if (parts.Length != 3 || Array.IndexOf(CoordPrefixes, parts[0]) < 0) return null;
            if (!Enum.TryParse<RefPoint>(parts[1], out var r)) return null;
            return (r, parts[2]);
        }

        public static string DefaultParameterName(PropDef d) => d.Key;

        public static string Format(PropDef def, double? number, string? text, string unit, int decimals, bool yesNoAsText)
        {
            if (text != null) return text;
            if (number == null) return "";
            double v = number.Value;
            if (double.IsNaN(v) || double.IsInfinity(v)) return "";
            if (def.IsYesNo)
            {
                bool yes = Math.Abs(v) > 0.5;
                return yesNoAsText ? (yes ? "Yes" : "No") : (yes ? "1" : "0");
            }
            if (def.IsLength) v /= Divisor(unit);
            return Number(v, decimals);
        }

        private static double Divisor(string unit)
        {
            switch ((unit ?? "").Trim().ToLowerInvariant())
            {
                case "cm": return 10.0;
                case "m": return 1000.0;
                case "ft": return 304.8;
                case "in": return 25.4;
                default: return 1.0;
            }
        }

        private static string Number(double v, int decimals)
        {
            if (decimals < 0) decimals = 0;
            if (decimals > 6) decimals = 6;
            var s = Math.Round(v, decimals, MidpointRounding.AwayFromZero).ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (s.IndexOf('.') >= 0) s = s.TrimEnd('0').TrimEnd('.');
            if (s == "-0" || s.Length == 0) s = "0";
            return s;
        }
    }
}
