using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Ids
{
    /// <summary>One Revit parameter as the IDS check sees it.</summary>
    public readonly struct RevitValue
    {
        public RevitValue(string name, string value, string group = "", bool onType = false)
        {
            Name = name; Value = value; Group = group; OnType = onType;
        }
        public string Name { get; }
        public string Value { get; }
        /// <summary>The parameter's group label in Revit ("Identity Data", "Dimensions").</summary>
        public string Group { get; }
        public bool OnType { get; }
    }

    /// <summary>
    /// Puts Revit parameters where an IDS expects them, the way Revit's IFC exporter writes them:
    /// the standard common properties into Pset_[Class]Common, and every parameter under its
    /// Revit group name, which is how the exporter's "Revit property sets" option names sets.
    /// A parameter named "Pset_X.Prop" or set in a user property set file of the same form goes
    /// into Pset_X.
    /// </summary>
    public static class IfcProperties
    {
        private static readonly Dictionary<string, string> Classes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["IFCWALL"] = "Wall", ["IFCSLAB"] = "Slab", ["IFCROOF"] = "Roof", ["IFCCOVERING"] = "Covering", ["IFCDOOR"] = "Door",
            ["IFCWINDOW"] = "Window", ["IFCSTAIR"] = "Stair", ["IFCRAILING"] = "Railing", ["IFCRAMP"] = "Ramp", ["IFCCOLUMN"] = "Column",
            ["IFCBEAM"] = "Beam", ["IFCFOOTING"] = "Footing", ["IFCPLATE"] = "Plate", ["IFCMEMBER"] = "Member", ["IFCSPACE"] = "Space",
            ["IFCBUILDINGELEMENTPROXY"] = "BuildingElementProxy", ["IFCCURTAINWALL"] = "CurtainWall", ["IFCPILE"] = "Pile",
        };

        /// <summary>The standard common properties the exporter fills from parameters of the same name.</summary>
        private static readonly HashSet<string> Common = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Reference", "Status", "AcousticRating", "FireRating", "Combustible", "SurfaceSpreadOfFlame", "ThermalTransmittance",
            "IsExternal", "LoadBearing", "ExtendToStructure", "Compartmentation", "HandicapAccessible", "FireExit", "SecurityRating",
            "SelfClosing", "SmokeStop", "Infiltration", "GlazingAreaFraction", "HasSillExternal", "HasSillInternal", "NumberOfRiser",
            "NumberOfTreads", "PitchAngle", "Slope", "IsLandmarked", "PubliclyAccessible", "GrossPlannedArea", "NetPlannedArea",
            "OccupancyType", "Category", "Description",
        };

        /// <summary>The common set's name for an IFC class, or null when the class has none here.</summary>
        public static string? CommonSet(string entity) =>
            Classes.TryGetValue(entity, out var c) ? "Pset_" + c + "Common" : null;

        public static void Fill(IdsElement e, IEnumerable<RevitValue> parameters)
        {
            var common = CommonSet(e.Entity);
            foreach (var p in parameters)
            {
                if (p.Value.Length == 0) continue;
                if (!e.Raw.ContainsKey(p.Name)) e.Raw[p.Name] = p.Value;
                int dot = p.Name.IndexOf('.');
                if (dot > 0 && p.Name.StartsWith("Pset_", StringComparison.OrdinalIgnoreCase))
                {
                    e.Property(p.Name.Substring(0, dot), p.Name.Substring(dot + 1), p.Value);
                    continue;
                }
                e.Property(p.Group, p.Name, p.Value);
                if (common != null && Common.Contains(p.Name)) e.Property(common, Canonical(p.Name), Bool(p.Value));
            }
        }

        private static string Canonical(string name)
        {
            foreach (var c in Common) if (string.Equals(c, name, StringComparison.OrdinalIgnoreCase)) return c;
            return name;
        }

        /// <summary>Revit shows Yes/No; IFC writes TRUE/FALSE.</summary>
        public static string Bool(string v) =>
            v.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "TRUE" : v.Equals("No", StringComparison.OrdinalIgnoreCase) ? "FALSE" : v;

        /// <summary>The exporter's ClassificationCode text, "[System]Code:Description", as system and code.</summary>
        public static (string System, string Code)? ClassificationCode(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var v = raw!.Trim();
            string system = "";
            if (v.StartsWith("[", StringComparison.Ordinal))
            {
                int close = v.IndexOf(']');
                if (close > 0) { system = v.Substring(1, close - 1).Trim(); v = v.Substring(close + 1).Trim(); }
            }
            int colon = v.IndexOf(':');
            if (colon > 0) v = v.Substring(0, colon).Trim();
            return v.Length == 0 ? null : (system, v);
        }
    }
}
