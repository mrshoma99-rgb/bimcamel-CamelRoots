using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Ids
{
    /// <summary>
    /// A value constraint from an IDS file: a simple value, or an XSD restriction (enumeration,
    /// pattern, numeric bounds, lengths). Null means "any value".
    /// </summary>
    public sealed class IdsValue
    {
        public string? Simple { get; set; }
        public List<string> Enumeration { get; } = new List<string>();
        public List<string> Patterns { get; } = new List<string>();
        public double? MinInclusive { get; set; }
        public double? MaxInclusive { get; set; }
        public double? MinExclusive { get; set; }
        public double? MaxExclusive { get; set; }
        public int? Length { get; set; }
        public int? MinLength { get; set; }
        public int? MaxLength { get; set; }

        public static IdsValue Of(string simple) => new IdsValue { Simple = simple };

        /// <summary>Does a value from the model meet the constraint?</summary>
        public bool Matches(string? value)
        {
            if (value == null) return false;
            if (Simple != null && !Same(Simple, value)) return false;
            if (Enumeration.Count > 0 && !Enumeration.Any(e => Same(e, value))) return false;
            foreach (var p in Patterns)
                if (!Regex.IsMatch(value, "^(?:" + p + ")$", RegexOptions.CultureInvariant)) return false;
            if (MinInclusive != null || MaxInclusive != null || MinExclusive != null || MaxExclusive != null)
            {
                if (!TryNumber(value, out var d)) return false;
                if (MinInclusive != null && d < MinInclusive) return false;
                if (MaxInclusive != null && d > MaxInclusive) return false;
                if (MinExclusive != null && d <= MinExclusive) return false;
                if (MaxExclusive != null && d >= MaxExclusive) return false;
            }
            if (Length != null && value.Length != Length) return false;
            if (MinLength != null && value.Length < MinLength) return false;
            if (MaxLength != null && value.Length > MaxLength) return false;
            return true;
        }

        /// <summary>Text compares exactly; numbers compare as numbers (so 60 meets 60.0); booleans ignore case.</summary>
        private static bool Same(string expected, string actual)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal)) return true;
            if (TryNumber(expected, out var a) && TryNumber(actual, out var b))
                return Math.Abs(a - b) <= 1e-6 * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
            if (IsBool(expected) && IsBool(actual)) return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
            return false;
        }

        private static bool IsBool(string s) => s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("false", StringComparison.OrdinalIgnoreCase);

        internal static bool TryNumber(string s, out double d) =>
            double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);

        public override string ToString()
        {
            if (Simple != null) return Simple;
            var parts = new List<string>();
            if (Enumeration.Count > 0) parts.Add("one of " + string.Join(", ", Enumeration));
            foreach (var p in Patterns) parts.Add("matching " + p);
            if (MinInclusive != null) parts.Add("at least " + MinInclusive.Value.ToString(CultureInfo.InvariantCulture));
            if (MinExclusive != null) parts.Add("more than " + MinExclusive.Value.ToString(CultureInfo.InvariantCulture));
            if (MaxInclusive != null) parts.Add("at most " + MaxInclusive.Value.ToString(CultureInfo.InvariantCulture));
            if (MaxExclusive != null) parts.Add("less than " + MaxExclusive.Value.ToString(CultureInfo.InvariantCulture));
            if (Length != null) parts.Add(Length + " characters");
            if (MinLength != null) parts.Add("at least " + MinLength + " characters");
            if (MaxLength != null) parts.Add("at most " + MaxLength + " characters");
            return string.Join(", ", parts);
        }
    }

    public enum FacetKind { Entity, Attribute, Property, Classification, Material, PartOf }

    /// <summary>Whether a requirement must be met, may be met, or must not be met.</summary>
    public enum Cardinality { Required, Optional, Prohibited }

    /// <summary>One IDS facet. Which fields mean something depends on the kind.</summary>
    public sealed class IdsFacet
    {
        public FacetKind Kind { get; set; }
        public Cardinality Cardinality { get; set; } = Cardinality.Required;
        /// <summary>Entity name, attribute name, property base name, or part-of entity.</summary>
        public IdsValue? Name { get; set; }
        public IdsValue? PredefinedType { get; set; }
        public IdsValue? PropertySet { get; set; }
        public IdsValue? Value { get; set; }
        /// <summary>Classification system.</summary>
        public IdsValue? System { get; set; }
        public string? DataType { get; set; }
        public string? Relation { get; set; }
        public string? Instructions { get; set; }

        public string Describe()
        {
            string V(IdsValue? v) => v == null ? "any" : v.ToString();
            string must = Cardinality == Cardinality.Prohibited ? "must not have " : Cardinality == Cardinality.Optional ? "may have " : "";
            switch (Kind)
            {
                case FacetKind.Entity: return "is " + V(Name) + (PredefinedType != null ? " (" + V(PredefinedType) + ")" : "");
                case FacetKind.Attribute: return must + "attribute " + V(Name) + (Value != null ? " = " + V(Value) : "");
                case FacetKind.Property: return must + (PropertySet != null ? V(PropertySet) + "." : "") + V(Name) + (Value != null ? " = " + V(Value) : "");
                case FacetKind.Classification: return must + "classification " + (System != null ? V(System) + " " : "") + (Value != null ? V(Value) : "");
                case FacetKind.Material: return must + "material " + (Value != null ? V(Value) : "");
                default: return "part of " + V(Name);
            }
        }
    }

    public sealed class IdsSpecification
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Instructions { get; set; } = "";
        public string IfcVersion { get; set; } = "";
        /// <summary>0 when the spec is optional, 1 or more when at least that many elements must apply.</summary>
        public int MinOccurs { get; set; }
        /// <summary>Null for unbounded; 0 means no element may apply (a prohibited specification).</summary>
        public int? MaxOccurs { get; set; }
        public List<IdsFacet> Applicability { get; } = new List<IdsFacet>();
        public List<IdsFacet> Requirements { get; } = new List<IdsFacet>();
    }

    public sealed class IdsDocument
    {
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string Version { get; set; } = "";
        public string Description { get; set; } = "";
        public List<IdsSpecification> Specifications { get; } = new List<IdsSpecification>();
    }
}
