using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace CamelRoots.Core.Ids
{
    /// <summary>
    /// Reads buildingSMART IDS files (1.0, and the 0.9 drafts still in use). Elements are matched
    /// by local name so either namespace works; unknown elements are skipped, not fatal.
    /// </summary>
    public static class IdsReader
    {
        public static IdsDocument Read(Stream input)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
            using var reader = XmlReader.Create(input, settings);
            var root = XDocument.Load(reader).Root ?? throw new InvalidDataException("The file is empty.");
            if (root.Name.LocalName != "ids") throw new InvalidDataException("This is not an IDS file: its root is <" + root.Name.LocalName + ">.");

            var doc = new IdsDocument();
            var info = Child(root, "info");
            if (info != null)
            {
                doc.Title = Text(info, "title");
                doc.Author = Text(info, "author");
                doc.Version = Text(info, "version");
                doc.Description = Text(info, "description");
            }

            var specs = Child(root, "specifications");
            if (specs == null) return doc;
            foreach (var s in specs.Elements().Where(e => e.Name.LocalName == "specification"))
            {
                var spec = new IdsSpecification
                {
                    Name = (string?)s.Attribute("name") ?? "",
                    Description = (string?)s.Attribute("description") ?? "",
                    Instructions = (string?)s.Attribute("instructions") ?? "",
                    IfcVersion = (string?)s.Attribute("ifcVersion") ?? "",
                };
                var app = Child(s, "applicability");
                // IDS 1.0 keeps occurrence on <applicability>; 0.9 drafts kept it on <specification>.
                ReadOccurs(app ?? s, spec);
                if (app?.Attribute("minOccurs") == null && s.Attribute("minOccurs") != null) ReadOccurs(s, spec);
                if (app != null) foreach (var f in app.Elements()) { var facet = Facet(f, false); if (facet != null) spec.Applicability.Add(facet); }
                var req = Child(s, "requirements");
                if (req != null) foreach (var f in req.Elements()) { var facet = Facet(f, true); if (facet != null) spec.Requirements.Add(facet); }
                doc.Specifications.Add(spec);
            }
            return doc;
        }

        public static IdsDocument ReadFile(string path)
        {
            using var fs = File.OpenRead(path);
            return Read(fs);
        }

        private static void ReadOccurs(XElement e, IdsSpecification spec)
        {
            var min = (string?)e.Attribute("minOccurs");
            var max = (string?)e.Attribute("maxOccurs");
            var use = (string?)e.Attribute("use"); // 0.9: required / optional / prohibited
            spec.MinOccurs = int.TryParse(min, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : use == "required" ? 1 : 0;
            if (string.IsNullOrEmpty(max) || max == "unbounded") spec.MaxOccurs = use == "prohibited" ? 0 : (int?)null;
            else spec.MaxOccurs = int.TryParse(max, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ? x : (int?)null;
        }

        private static IdsFacet? Facet(XElement e, bool requirement)
        {
            FacetKind kind;
            switch (e.Name.LocalName)
            {
                case "entity": kind = FacetKind.Entity; break;
                case "attribute": kind = FacetKind.Attribute; break;
                case "property": kind = FacetKind.Property; break;
                case "classification": kind = FacetKind.Classification; break;
                case "material": kind = FacetKind.Material; break;
                case "partOf": kind = FacetKind.PartOf; break;
                default: return null;
            }
            var f = new IdsFacet
            {
                Kind = kind,
                DataType = (string?)e.Attribute("dataType") ?? (string?)e.Attribute("datatype"),
                Relation = (string?)e.Attribute("relation"),
                Instructions = (string?)e.Attribute("instructions"),
            };
            if (requirement)
            {
                var card = (string?)e.Attribute("cardinality") ?? (string?)e.Attribute("use");
                if (card == null && (string?)e.Attribute("minOccurs") == "0") card = "optional";
                f.Cardinality = card switch { "optional" => Cardinality.Optional, "prohibited" => Cardinality.Prohibited, _ => Cardinality.Required };
                if ((string?)e.Attribute("maxOccurs") == "0") f.Cardinality = Cardinality.Prohibited;
            }
            switch (kind)
            {
                case FacetKind.Entity:
                    f.Name = Value(Child(e, "name"));
                    f.PredefinedType = Value(Child(e, "predefinedType"));
                    break;
                case FacetKind.Attribute:
                    f.Name = Value(Child(e, "name"));
                    f.Value = Value(Child(e, "value"));
                    break;
                case FacetKind.Property:
                    f.PropertySet = Value(Child(e, "propertySet"));
                    f.Name = Value(Child(e, "baseName")) ?? Value(Child(e, "name"));
                    f.Value = Value(Child(e, "value"));
                    break;
                case FacetKind.Classification:
                    f.Value = Value(Child(e, "value"));
                    f.System = Value(Child(e, "system"));
                    break;
                case FacetKind.Material:
                    f.Value = Value(Child(e, "value"));
                    break;
                case FacetKind.PartOf:
                    var inner = Child(e, "entity");
                    f.Name = Value(inner != null ? Child(inner, "name") : null) ?? Value(Child(e, "entity"));
                    break;
            }
            return f;
        }

        private static IdsValue? Value(XElement? e)
        {
            if (e == null) return null;
            var simple = Child(e, "simpleValue");
            if (simple != null) return IdsValue.Of(simple.Value.Trim());
            var r = Child(e, "restriction");
            if (r == null) return e.HasElements || e.Value.Trim().Length == 0 ? null : IdsValue.Of(e.Value.Trim());
            var v = new IdsValue();
            foreach (var c in r.Elements())
            {
                var val = (string?)c.Attribute("value") ?? "";
                switch (c.Name.LocalName)
                {
                    case "enumeration": v.Enumeration.Add(val); break;
                    case "pattern": v.Patterns.Add(val); break;
                    case "minInclusive": v.MinInclusive = Num(val); break;
                    case "maxInclusive": v.MaxInclusive = Num(val); break;
                    case "minExclusive": v.MinExclusive = Num(val); break;
                    case "maxExclusive": v.MaxExclusive = Num(val); break;
                    case "length": v.Length = (int?)Num(val); break;
                    case "minLength": v.MinLength = (int?)Num(val); break;
                    case "maxLength": v.MaxLength = (int?)Num(val); break;
                }
            }
            return v;
        }

        private static double? Num(string s) => IdsValue.TryNumber(s, out var d) ? d : (double?)null;

        private static XElement? Child(XElement e, string local) => e.Elements().FirstOrDefault(c => c.Name.LocalName == local);

        private static string Text(XElement e, string local) => Child(e, local)?.Value.Trim() ?? "";
    }
}
