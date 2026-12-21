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
        /// <summary>The Revit category name ("Doors"), for people and for mapping parameters to categories.</summary>
        public string Category { get; set; } = "";
        /// <summary>Revit parameter name → value as IFC writes it. The instance value wins over the type value.</summary>
        public Dictionary<string, string> Raw { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>The state of a requirement or a whole specification after a check.</summary>
    public enum IdsStatus { NotRun, Pass, Fail, NotMapped, NotApplicable }

    /// <summary>The outcome of one requirement of a specification.</summary>
    public sealed class IdsRequirementResult
    {
        public IdsRequirementResult(IdsFacet facet, int index) { Facet = facet; Index = index; Text = IdsText.Requirement(facet); }
        public IdsFacet Facet { get; }
        /// <summary>0-based position in the specification's requirements.</summary>
        public int Index { get; }
        /// <summary>The requirement as a sentence.</summary>
        public string Text { get; }
        public List<long> PassedIds { get; } = new List<long>();
        public List<long> FailedIds { get; } = new List<long>();
        public int Passed => PassedIds.Count;
        public int Failed => FailedIds.Count;
        public IdsStatus Status { get; set; } = IdsStatus.NotRun;
        /// <summary>"23 passed · 141 failed", "Parameter not mapped" or "No elements".</summary>
        public string Result { get; set; } = "";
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
        /// <summary>Results for each requirement of the specification, in order.</summary>
        public List<IdsRequirementResult> Requirements { get; } = new List<IdsRequirementResult>();
        /// <summary>Ids of applicable elements that pass every requirement that could be judged.</summary>
        public List<long> PassedIds { get; } = new List<long>();
        /// <summary>Ids of applicable elements that fail.</summary>
        public List<long> FailedIds { get; } = new List<long>();
        /// <summary>Ids of every element the specification applies to.</summary>
        public List<long> ApplicableIds { get; } = new List<long>();
        /// <summary>The overall state: NotApplicable, Fail, NotMapped (only unmapped requirements stand in the way) or Pass.</summary>
        public IdsStatus State { get; set; } = IdsStatus.NotRun;
        /// <summary>"N passed · M failed".</summary>
        public string Result => PassedIds.Count + " passed \u00B7 " + FailedIds.Count + " failed";
        public bool Ok => Problem == null && Failures.Count == 0;
        public string Status => Problem != null || Failures.Count > 0 ? "Fail" : Applicable == 0 ? "Not applicable" : "Pass";
    }

    public static class IdsChecker
    {
        public static List<IdsSpecResult> Check(IdsDocument doc, IReadOnlyList<IdsElement> elements) =>
            doc.Specifications.Select(s => Check(s, elements)).ToList();

        /// <summary>
        /// Checks the document after applying the parameter mapping to every element. A property
        /// requirement whose parameter is not mapped, and that no applicable element has, is
        /// reported as NotMapped instead of failing every element.
        /// </summary>
        public static List<IdsSpecResult> Check(IdsDocument doc, IReadOnlyList<IdsElement> elements, IdsMapping? mapping)
        {
            if (mapping != null) foreach (var e in elements) mapping.Apply(e);
            return doc.Specifications.Select((s, i) => CheckCore(s, elements, mapping)).ToList();
        }

        public static IdsSpecResult Check(IdsSpecification spec, IReadOnlyList<IdsElement> elements) => CheckCore(spec, elements, null);

        private static IdsSpecResult CheckCore(IdsSpecification spec, IReadOnlyList<IdsElement> elements, IdsMapping? mapping)
        {
            var r = new IdsSpecResult(spec);
            bool prohibited = spec.MaxOccurs == 0;
            var applicable = elements.Where(e => spec.Applicability.All(f => Has(f, e, out _))).ToList();
            r.Applicable = applicable.Count;
            foreach (var e in applicable) r.ApplicableIds.Add(e.Id);

            var results = new List<IdsRequirementResult>();
            var unmapped = new bool[spec.Requirements.Count];
            for (int i = 0; i < spec.Requirements.Count; i++)
            {
                var f = spec.Requirements[i];
                results.Add(new IdsRequirementResult(f, i));
                if (mapping == null || f.Kind != FacetKind.Property || applicable.Count == 0) continue;
                var set = f.PropertySet?.Simple; var name = f.Name?.Simple;
                if (set == null || name == null) continue;
                var row = mapping.Find(set, name, IdsMapping.EntityOf(spec));
                if (row == null || row.State != MapState.NotMapped) continue;
                var any = new IdsFacet { Kind = FacetKind.Property, PropertySet = f.PropertySet, Name = f.Name };
                if (!applicable.Any(e => Has(any, e, out _))) unmapped[i] = true;
            }

            foreach (var e in applicable)
            {
                if (prohibited)
                {
                    r.Failures.Add(new IdsFailure(e, "This specification says no element may match it."));
                    r.FailedIds.Add(e.Id);
                    continue;
                }
                string? why = null;
                for (int i = 0; i < spec.Requirements.Count; i++)
                {
                    if (unmapped[i]) continue;
                    var f = spec.Requirements[i];
                    string? w = Eval(f, e);
                    if (w == null) results[i].PassedIds.Add(e.Id);
                    else { results[i].FailedIds.Add(e.Id); if (why == null) why = w; }
                }
                if (why == null) { r.Passed++; r.PassedIds.Add(e.Id); }
                else { r.Failures.Add(new IdsFailure(e, why)); r.FailedIds.Add(e.Id); }
            }

            for (int i = 0; i < results.Count; i++)
            {
                var q = results[i];
                if (applicable.Count == 0) { q.Status = IdsStatus.NotApplicable; q.Result = "No elements"; }
                else if (unmapped[i]) { q.Status = IdsStatus.NotMapped; q.Result = "Parameter not mapped"; }
                else { q.Status = q.Failed > 0 ? IdsStatus.Fail : IdsStatus.Pass; q.Result = q.Passed + " passed \u00B7 " + q.Failed + " failed"; }
                r.Requirements.Add(q);
            }

            if (spec.MinOccurs > 0 && r.Applicable < spec.MinOccurs)
                r.Problem = r.Applicable == 0 ? "Required, but no element in the model matches it." : "Needs at least " + spec.MinOccurs + " matching elements; found " + r.Applicable + ".";
            if (spec.MaxOccurs is int max && max > 0 && r.Applicable > max)
                r.Problem = "At most " + max + " elements may match; found " + r.Applicable + ".";

            if (r.Applicable == 0 && spec.MinOccurs == 0 && r.Problem == null) r.State = IdsStatus.NotApplicable;
            else if (r.Problem != null || r.Failures.Count > 0) r.State = IdsStatus.Fail;
            else if (unmapped.Any(u => u)) r.State = IdsStatus.NotMapped;
            else r.State = IdsStatus.Pass;
            return r;
        }

        /// <summary>Null when the element meets the requirement; otherwise why not.</summary>
        private static string? Eval(IdsFacet f, IdsElement e)
        {
            bool has = Has(f, e, out var detail);
            if (f.Cardinality == Cardinality.Required && !has) return "Needs " + f.Describe() + (detail.Length > 0 ? ", but it " + detail : "") + ".";
            if (f.Cardinality == Cardinality.Prohibited && has) return "Must not have " + Strip(f.Describe()) + ".";
            // Optional: if present it must meet the value, so only a wrong value fails.
            if (f.Cardinality == Cardinality.Optional && !has && detail.StartsWith("is ", StringComparison.Ordinal)) return "If it has " + Strip(f.Describe()) + ", the value must match, but it " + detail + ".";
            return null;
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
