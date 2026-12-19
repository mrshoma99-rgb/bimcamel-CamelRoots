using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Ids
{
    /// <summary>
    /// One model element as IFC would describe it: its class, attributes, property sets,
    /// classifications and materials. The add-in fills it from Revit the way the IFC exporter
    /// maps elements, so a check here predicts the check of the exported IFC.
    /// </summary>
    public sealed class IdsElement
    {
        public long Id { get; set; }
        /// <summary>For people: category, family and type.</summary>
        public string Label { get; set; } = "";
        public string Entity { get; set; } = "";
        public string PredefinedType { get; set; } = "";
        public Dictionary<string, string> Attributes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Property set name → property name → value. Parameters with no set sit under "".</summary>
        public Dictionary<string, Dictionary<string, string>> Properties { get; } = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public List<(string System, string Value)> Classifications { get; } = new List<(string, string)>();
        public List<string> Materials { get; } = new List<string>();
        /// <summary>Entities this element is part of (its host, assembly, group), upper case.</summary>
        public List<string> PartOf { get; } = new List<string>();

        public void Property(string set, string name, string value)
        {
            if (!Properties.TryGetValue(set, out var props)) Properties[set] = props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            props[name] = value;
        }
    }

    public sealed class IdsFailure
    {
        public IdsFailure(IdsElement element, string reason) { Element = element; Reason = reason; }
        public IdsElement Element { get; }
        public string Reason { get; }
    }

    public sealed class IdsSpecResult
    {
        public IdsSpecResult(IdsSpecification spec) { Spec = spec; }
        public IdsSpecification Spec { get; }
        public int Applicable { get; set; }
        public int Passed { get; set; }
        public List<IdsFailure> Failures { get; } = new List<IdsFailure>();
        /// <summary>A problem with the specification as a whole, such as "required, but nothing applies".</summary>
        public string? Problem { get; set; }
        public bool Ok => Problem == null && Failures.Count == 0;
        public string Status => Problem != null || Failures.Count > 0 ? "Fail" : Applicable == 0 ? "Not applicable" : "Pass";
    }

    public static class IdsChecker
    {
        public static List<IdsSpecResult> Check(IdsDocument doc, IReadOnlyList<IdsElement> elements) =>
            doc.Specifications.Select(s => Check(s, elements)).ToList();

        public static IdsSpecResult Check(IdsSpecification spec, IReadOnlyList<IdsElement> elements)
        {
            var r = new IdsSpecResult(spec);
            bool prohibited = spec.MaxOccurs == 0;
            foreach (var e in elements)
            {
                if (!spec.Applicability.All(f => Has(f, e, out _))) continue;
                r.Applicable++;
                if (prohibited) { r.Failures.Add(new IdsFailure(e, "This specification says no element may match it.")); continue; }
                string? why = null;
                foreach (var f in spec.Requirements)
                {
                    bool has = Has(f, e, out var detail);
                    if (f.Cardinality == Cardinality.Required && !has) { why = "Needs " + f.Describe() + (detail.Length > 0 ? ", but it " + detail : "") + "."; break; }
                    if (f.Cardinality == Cardinality.Prohibited && has) { why = "Must not have " + Strip(f.Describe()) + "."; break; }
                    // Optional: if present it must meet the value, so only a wrong value fails.
                    if (f.Cardinality == Cardinality.Optional && !has && detail.StartsWith("is ", StringComparison.Ordinal)) { why = "If it has " + Strip(f.Describe()) + ", the value must match, but it " + detail + "."; break; }
                }
                if (why == null) r.Passed++;
                else r.Failures.Add(new IdsFailure(e, why));
            }
            if (spec.MinOccurs > 0 && r.Applicable < spec.MinOccurs)
                r.Problem = r.Applicable == 0 ? "Required, but no element in the model matches it." : "Needs at least " + spec.MinOccurs + " matching elements; found " + r.Applicable + ".";
            if (spec.MaxOccurs is int max && max > 0 && r.Applicable > max)
                r.Problem = "At most " + max + " elements may match; found " + r.Applicable + ".";
            return r;
        }

        private static string Strip(string d) =>
            d.StartsWith("must not have ", StringComparison.Ordinal) ? d.Substring(14) : d.StartsWith("may have ", StringComparison.Ordinal) ? d.Substring(9) : d;

        /// <summary>
        /// Does the element meet the facet? <paramref name="detail"/> says what was found when it
        /// doesn't: empty when the thing is missing, "is …" when it is there with the wrong value.
        /// </summary>
        public static bool Has(IdsFacet f, IdsElement e, out string detail)
        {
            detail = "";
            switch (f.Kind)
            {
                case FacetKind.Entity:
                    if (f.Name != null && !f.Name.Matches(e.Entity.ToUpperInvariant()) && !f.Name.Matches(e.Entity)) { detail = "is " + (e.Entity.Length > 0 ? e.Entity : "not exported"); return false; }
                    if (f.PredefinedType != null && !f.PredefinedType.Matches(e.PredefinedType)) { detail = "is of type " + (e.PredefinedType.Length > 0 ? e.PredefinedType : "not set"); return false; }
                    return true;

                case FacetKind.Attribute:
                    foreach (var kv in e.Attributes)
                    {
                        if (f.Name != null && !f.Name.Matches(kv.Key)) continue;
                        if (kv.Value.Length == 0) continue; // IDS: an empty value counts as no value
                        if (f.Value == null || f.Value.Matches(kv.Value)) return true;
                        detail = "is " + Quote(kv.Value);
                    }
                    return false;

                case FacetKind.Property:
                    foreach (var set in e.Properties)
                    {
                        if (f.PropertySet != null && !f.PropertySet.Matches(set.Key)) continue;
                        foreach (var p in set.Value)
                        {
                            if (f.Name != null && !f.Name.Matches(p.Key)) continue;
                            if (p.Value.Length == 0) continue;
                            if (f.Value == null || f.Value.Matches(p.Value)) return true;
                            detail = "is " + Quote(p.Value);
                        }
                    }
                    return false;

                case FacetKind.Classification:
                    foreach (var (system, value) in e.Classifications)
                    {
                        if (f.System != null && !f.System.Matches(system)) continue;
                        if (value.Length == 0) continue;
                        if (f.Value == null || f.Value.Matches(value)) return true;
                        detail = "is " + Quote(value);
                    }
                    return false;

                case FacetKind.Material:
                    if (e.Materials.Count == 0) return false;
                    if (f.Value == null || e.Materials.Any(f.Value.Matches)) return true;
                    detail = "is " + string.Join(", ", e.Materials.Select(Quote));
                    return false;

                default:
                    return f.Name == null ? e.PartOf.Count > 0 : e.PartOf.Any(p => f.Name.Matches(p));
            }
        }

        private static string Quote(string s) => "\u201c" + s + "\u201d";
    }
}
