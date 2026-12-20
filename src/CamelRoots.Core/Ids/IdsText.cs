using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CamelRoots.Core.Ids
{
    /// <summary>Plain-English sentences for IDS specifications and requirements, used as table columns.</summary>
    public static class IdsText
    {
        private static readonly Dictionary<string, string> Known = BuildKnown();

        private static Dictionary<string, string> BuildKnown()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in new[]
            {
                "Wall", "WallStandardCase", "Slab", "Roof", "Covering", "Door", "Window", "Stair", "StairFlight", "Railing", "Ramp",
                "Column", "Beam", "Footing", "Plate", "Member", "Space", "BuildingElementProxy", "CurtainWall", "Pile", "Furniture",
                "FurnishingElement", "FlowTerminal", "FlowSegment", "FlowFitting", "DuctSegment", "PipeSegment", "CableCarrierSegment",
                "LightFixture", "SanitaryTerminal", "BuildingStorey", "Building", "Site", "Project", "Zone", "Group", "ElementAssembly",
                "Opening", "OpeningElement", "DistributionElement", "EnergyConversionDevice", "FlowController", "Chimney",
                "ShadingDevice", "TransportElement", "VirtualElement", "Annotation", "Grid", "SystemFurnitureElement",
                "GeographicElement", "CivilElement", "MechanicalFastener", "DiscreteAccessory", "ReinforcingBar", "Tendon",
                "BuildingElementPart",
            }) d[n] = "Ifc" + n;
            return d;
        }

        /// <summary>"IFCDOOR" becomes "IfcDoor". Unknown classes get "Ifc" and a capital letter.</summary>
        public static string EntityName(string upper)
        {
            if (upper == null) return "";
            var s = upper.Trim();
            if (s.Length == 0) return "";
            if (s.StartsWith("ifc", StringComparison.OrdinalIgnoreCase)) s = s.Substring(3);
            if (s.Length == 0) return "Ifc";
            if (Known.TryGetValue(s, out var known)) return known;
            bool mixed = s.Any(char.IsLower) && s.Any(char.IsUpper);
            if (mixed) return "Ifc" + char.ToUpperInvariant(s[0]) + s.Substring(1);
            return "Ifc" + char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
        }

        private static string N(double d) => d.ToString(CultureInfo.InvariantCulture);
        private static string Q(string s) => "\"" + s + "\"";

        private static string OrList(IEnumerable<string> items)
        {
            var l = items.ToList();
            if (l.Count <= 1) return string.Join("", l);
            return string.Join(", ", l.Take(l.Count - 1)) + " or " + l[l.Count - 1];
        }

        /// <summary>A value as shown in sentences: "x"; "a", "b" or "c"; or match the pattern "p".</summary>
        public static string Value(IdsValue? v)
        {
            if (v == null) return "any value";
            var parts = new List<string>();
            if (v.Simple != null) parts.Add(Q(v.Simple));
            if (v.Enumeration.Count > 0) parts.Add(OrList(v.Enumeration.Select(Q)));
            foreach (var p in v.Patterns) parts.Add("match the pattern " + Q(p));
            if (parts.Count == 0) return Constraint(v, false);
            return string.Join(" and ", parts);
        }

        private static bool IsSimpleOnly(IdsValue v) =>
            v.Simple != null && v.Enumeration.Count == 0 && v.Patterns.Count == 0;

        /// <summary>The constraint as a verb phrase. must: "be …/match …"; otherwise "is …/matches …".</summary>
        private static string Constraint(IdsValue v, bool must)
        {
            string be = must ? "be" : "is", match = must ? "match" : "matches";
            var parts = new List<string>();
            if (v.Simple != null) parts.Add(be + " " + Q(v.Simple));
            if (v.Enumeration.Count == 1) parts.Add(be + " " + Q(v.Enumeration[0]));
            else if (v.Enumeration.Count > 1) parts.Add(be + " one of " + OrList(v.Enumeration.Select(Q)));
            foreach (var p in v.Patterns) parts.Add(match + " the pattern " + Q(p));
            if (v.MinInclusive != null && v.MaxInclusive != null) parts.Add(be + " between " + N(v.MinInclusive.Value) + " and " + N(v.MaxInclusive.Value));
            else
            {
                if (v.MinInclusive != null) parts.Add(be + " at least " + N(v.MinInclusive.Value));
                if (v.MaxInclusive != null) parts.Add(be + " at most " + N(v.MaxInclusive.Value));
            }
            if (v.MinExclusive != null) parts.Add(be + " more than " + N(v.MinExclusive.Value));
            if (v.MaxExclusive != null) parts.Add(be + " less than " + N(v.MaxExclusive.Value));
            if (v.Length != null) parts.Add(be + " " + v.Length + " characters long");
            if (v.MinLength != null) parts.Add(be + " at least " + v.MinLength + " characters long");
            if (v.MaxLength != null) parts.Add(be + " at most " + v.MaxLength + " characters long");
            if (parts.Count == 0) return "have any value";
            return string.Join(" and ", parts);
        }

        private static bool IsBoolType(string? t) =>
            t != null && (t.Equals("IFCBOOLEAN", StringComparison.OrdinalIgnoreCase) || t.Equals("IFCLOGICAL", StringComparison.OrdinalIgnoreCase));

        private static string NameText(IdsValue? n) => n == null ? "any" : n.Simple != null && n.Enumeration.Count == 0 && n.Patterns.Count == 0 ? Q(n.Simple) : Value(n);
        private static string PlainName(IdsValue? n) => n == null ? "any" : IsSimpleOnly(n) ? n.Simple! : Value(n);

        private static string EntityValue(IdsValue? n)
        {
            if (n == null) return "any element";
            var items = new List<string>();
            if (n.Simple != null) items.Add(EntityName(n.Simple));
            items.AddRange(n.Enumeration.Select(EntityName));
            if (items.Count > 0 && n.Patterns.Count == 0) return OrList(items);
            return Value(n);
        }

        /// <summary>The whole specification's applicability as one sentence.</summary>
        public static string Applicability(IdsSpecification s)
        {
            var clauses = s.Applicability.Select(Clause).ToList();
            string where = clauses.Count == 0 ? "" : " where " + string.Join(" and ", clauses);
            if (s.MinOccurs >= 1)
                return "At least " + s.MinOccurs + (s.MinOccurs == 1 ? " element" : " elements") + " must exist" + where;
            if (s.MaxOccurs == 0) return "No element may exist" + where;
            return "Elements" + where;
        }

        private static string Clause(IdsFacet f)
        {
            switch (f.Kind)
            {
                case FacetKind.Entity:
                    return "Entity is " + EntityValue(f.Name) + (f.PredefinedType != null ? " with predefined type " + PlainName(f.PredefinedType) : "");
                case FacetKind.Property:
                    return "the " + NameText(f.Name) + " property" + (f.PropertySet != null ? " in " + PlainName(f.PropertySet) : "") +
                        (f.Value != null ? " " + Constraint(f.Value, false) : " has a value");
                case FacetKind.Attribute:
                    return "the " + PlainName(f.Name) + " attribute " + (f.Value != null ? Constraint(f.Value, false) : "has a value");
                case FacetKind.Classification:
                    return "it is classified" + (f.System != null ? " in " + Value(f.System) : "") + (f.Value != null ? " as " + CodeNoun(f.Value) : "");
                case FacetKind.Material:
                    return f.Value != null ? "its material " + Constraint(f.Value, false) : "it has a material";
                default:
                    return "it is part of " + (f.Name == null ? "another element" : EntityValue(f.Name));
            }
        }

        private static string CodeNoun(IdsValue v) =>
            v.Patterns.Count > 0 && v.Simple == null && v.Enumeration.Count == 0 ? "matching " + string.Join(" and ", v.Patterns.Select(Q)) : Value(v);

        /// <summary>One requirement as a sentence ending with a full stop.</summary>
        public static string Requirement(IdsFacet f)
        {
            switch (f.Kind)
            {
                case FacetKind.Property: return Subject("The " + NameText(f.Name) + " property", f, true);
                case FacetKind.Attribute: return Subject("The " + PlainName(f.Name) + " attribute", f, false);
                case FacetKind.Material: return Material(f);
                case FacetKind.Classification: return Classification(f);
                case FacetKind.Entity:
                    return "The entity " + Verb(f) + " " + EntityValue(f.Name) + (f.PredefinedType != null ? " with predefined type " + PlainName(f.PredefinedType) : "") + ".";
                default:
                    return "The element " + Verb(f) + " part of " + (f.Name == null ? "another element" : EntityValue(f.Name)) + ".";
            }
        }

        private static string Verb(IdsFacet f) =>
            f.Cardinality == Cardinality.Prohibited ? "must not be" : f.Cardinality == Cardinality.Optional ? "may be" : "must be";

        private static string Subject(string subject, IdsFacet f, bool isProperty)
        {
            var v = f.Value;
            switch (f.Cardinality)
            {
                case Cardinality.Prohibited:
                    return subject + " must not " + (v == null ? "have a value" : Constraint(v, true)) + ".";
                case Cardinality.Optional:
                    return v == null
                        ? subject + " may have any value."
                        : "If the " + subject.Substring(4) + " has a value, it must " + Constraint(v, true) + ".";
                default:
                    if (v == null) return subject + (IsBoolType(f.DataType) ? " must be set to True or False." : " must contain a value.");
                    return subject + " must " + Constraint(v, true) + ".";
            }
        }

        private static string Material(IdsFacet f)
        {
            var v = f.Value;
            switch (f.Cardinality)
            {
                case Cardinality.Prohibited:
                    return v == null ? "The element must not have a material." : "The material must not " + Constraint(v, true) + ".";
                case Cardinality.Optional:
                    return v == null ? "The material may have any value." : "If the element has a material, it must " + Constraint(v, true) + ".";
                default:
                    return v == null ? "The material must contain a value." : "The material must " + Constraint(v, true) + ".";
            }
        }

        private static string Classification(IdsFacet f)
        {
            string sys = f.System != null ? " in " + Value(f.System) : "";
            string code = f.Value != null ? " with a code that " + Constraint(f.Value, false).Replace(" the pattern ", " ") : "";
            string lead = f.Cardinality == Cardinality.Prohibited ? "The element must not" : f.Cardinality == Cardinality.Optional ? "The element may" : "The element must";
            if (f.System == null && f.Value == null) return lead + " have a classification.";
            return lead + " be classified" + sys + code + ".";
        }
    }
}
